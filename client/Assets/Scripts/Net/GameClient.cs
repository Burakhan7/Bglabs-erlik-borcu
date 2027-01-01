using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Core.Content;
using Newtonsoft.Json.Linq;

namespace ErlikBorcu.Client.Net
{
    /// <summary>Geliştirici panelinin gösterdiği son çağrı.</summary>
    public sealed class CallRecord
    {
        public CallRecord(string path, ApiOutcome outcome, int status, string body, string message, Guid requestId, int attempts)
        {
            Path = path;
            Outcome = outcome;
            Status = status;
            Body = body;
            Message = message;
            RequestId = requestId;
            Attempts = attempts;
        }

        public string Path { get; }

        public ApiOutcome Outcome { get; }

        public int Status { get; }

        public string Body { get; }

        public string Message { get; }

        public Guid RequestId { get; }

        public int Attempts { get; }
    }

    /// <summary>Ağ hatasıyla sonuçsuz kalan eylem; aynı gövde ve aynı istek kimliğiyle yeniden gönderilebilir.</summary>
    public sealed class PendingAction
    {
        public PendingAction(string path, string body, Guid requestId)
        {
            Path = path;
            Body = body;
            RequestId = requestId;
        }

        public string Path { get; }

        public string Body { get; }

        public Guid RequestId { get; }
    }

    /// <summary>Yerelde oynanan boss savaşının sonucu: submit yanıtı ve yerel oyun.</summary>
    public sealed class BossRun
    {
        public ApiResponse<SyncResponse> Start { get; set; }

        public BossPlay Play { get; set; }

        public ApiResponse<SyncResponse> Submit { get; set; }

        /// <summary>Kurulum hatası (içerik farkı, stat uyuşmazlığı): kayıt gönderilmedi.</summary>
        public string SetupError { get; set; }

        /// <summary>Sunucunun kararı (won, lost, rejected, abandoned); gönderilmediyse null.</summary>
        public string Status => Submit?.Value?.BossResult?.Status;
    }

    /// <summary>
    /// İstemcinin oyun durumu ve eylemleri. Sunucu karar verir, istemci niyet gönderir: hiçbir sonucu kendisi yazmaz, yalnızca
    /// sunucunun yanıtını (oyun özeti) tutar ve gösterir.
    /// <list type="bullet">
    /// <item>Açılış: önce önbellek (salt okunur), sonra /sync.</item>
    /// <item>Ağ yok: son durum salt okunur gösterilir, eylemler kapalıdır (<see cref="CanAct"/>).</item>
    /// <item>Eylem: son state_version ve niyet başına bir istek kimliğiyle gider; yanıt gelmezse aynı gövde aynı kimlikle yeniden
    /// denenir (sunucu ikinci isteğe ilk yanıtı verir).</item>
    /// <item>409 stale_state_version: önce /sync, sonra kullanıcıya bildirilir; eylem körlemesine tekrarlanmaz.</item>
    /// </list>
    /// </summary>
    public sealed class GameClient
    {
        /// <summary>Yanıtsız kalan eylemin toplam gönderim sayısı ve aralar.</summary>
        public static readonly TimeSpan[] RetryDelays = { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3) };

        private readonly ApiClient _api;
        private readonly GameCache _cache;
        private readonly ServerClock _clock;
        private readonly IDelay _delay;
        private readonly object _gate = new object();

        /// <param name="reports">Dönüş raporlarının cihazdaki yeri (F3-05); null ise raporlar yalnızca bellekte (testler).</param>
        public GameClient(ApiClient api, GameCache cache, ServerClock clock, IDelay delay, ReportStore reports = null)
        {
            _api = api ?? throw new ArgumentNullException(nameof(api));
            _cache = cache ?? throw new ArgumentNullException(nameof(cache));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _delay = delay ?? throw new ArgumentNullException(nameof(delay));
            Reports = new ReturnReports(reports, () => Auth.AccountId);
            _api.Auth.SessionReset += message => Tell(message);
            _api.Auth.AccountLost += message => Tell(message);
        }

        /// <summary>Durum, çevrimiçilik ya da son çağrı değişti.</summary>
        public event Action Changed;

        /// <summary>Kullanıcıya söylenecek ileti (oturum sıfırlandı, durum güncellendi…).</summary>
        public event Action<string> Notice;

        public AuthSession Auth => _api.Auth;

        public ServerClock Clock => _clock;

        public GameCache Cache => _cache;

        /// <summary>Dönüş raporları (F3-05): toplama yanıtı gelince eklenir; ekran görülmemiş olanı gösterir.</summary>
        public ReturnReports Reports { get; }

        /// <summary>Son bilinen oyun özeti (sunucudan ya da önbellekten); hiç yoksa null.</summary>
        public SyncResponse State { get; private set; }

        public JToken StateJson { get; private set; }

        /// <summary>Gösterilen durum önbellekten mi (bu açılışta sunucudan henüz alınmadı).</summary>
        public bool FromCache { get; private set; }

        /// <summary>Son istek sunucuya ulaşamadı.</summary>
        public bool Offline { get; private set; }

        /// <summary>Eylemler açık mı: hesap var, durum bu açılışta sunucudan alındı ve sunucuya ulaşılıyor.</summary>
        public bool CanAct => Auth.HasAccount && State != null && !FromCache && !Offline;

        public CallRecord LastCall { get; private set; }

        public string LastNotice { get; private set; }

        public PendingAction Pending { get; private set; }

        /// <summary>Açılış: önbellekteki son durumu (varsa) salt okunur yükler. Ardından <see cref="SyncAsync"/> çağrılır.</summary>
        public bool LoadCache()
        {
            var account = Auth.AccountId;
            if (account == null)
            {
                return false;
            }

            var cached = _cache.Load(account.Value);
            if (cached == null)
            {
                return false;
            }

            lock (_gate)
            {
                State = cached.State;
                StateJson = cached.Json;
                FromCache = true;
            }

            Changed?.Invoke();
            return true;
        }

        /// <summary>Misafir hesap açar ve ilk /sync'i mirasçının adıyla yapar.</summary>
        public async Task<ApiResponse<SyncResponse>> CreateGuestAsync(string heirName, bool replace, CancellationToken cancellationToken)
        {
            var (http, result) = await Auth.RegisterGuestAsync(replace, cancellationToken);
            if (!result.Ok)
            {
                var failed = new ApiResponse<SyncResponse>
                {
                    Path = "/auth/guest", Outcome = http == null || http.Reached ? ApiOutcome.Rejected : ApiOutcome.NetworkError,
                    Status = http?.Status ?? 0, Body = http?.Body, Message = result.Message,
                };
                Record(failed);
                return failed;
            }

            lock (_gate)
            {
                State = null;
                StateJson = null;
                FromCache = false;
                Pending = null;
            }

            _cache.Clear();
            Reports.Reset();
            return await SyncAsync(heirName, cancellationToken);
        }

        /// <summary>
        /// /sync. Son bilinen sürümü gönderir (önbellekteki dahil; ilk seferde 0). Sürüm tutmazsa (409) sunucunun verdiği sürümle bir
        /// kez daha sorar: sync bir eylem değildir, durumu yalnızca okur ve çevrimdışı süreyi işler. Mirasçı adı yalnızca oyunu açan ilk
        /// sync'te okunur.
        /// </summary>
        public async Task<ApiResponse<SyncResponse>> SyncAsync(string heirName, CancellationToken cancellationToken)
        {
            var response = await PostSyncAsync(State?.StateVersion ?? 0, heirName, cancellationToken);
            if (response.Status == 409 && response.Error?.StateVersion is long current)
            {
                response = await PostSyncAsync(current, heirName, cancellationToken);
            }

            Finish(response);
            return response;
        }

        /// <summary>
        /// Oyun eylemi. Gövdeye son state_version ve yeni bir istek kimliği yazılır; yanıt gelmezse aynı gövde aynı kimlikle
        /// <see cref="RetryDelays"/> aralarıyla yeniden gider. 409 stale_state_version'da /sync yapılır ve eylem tekrarlanmaz.
        /// </summary>
        public async Task<ApiResponse<SyncResponse>> ActAsync(string path, ActionRequest request, CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (!CanAct)
            {
                var disabled = new ApiResponse<SyncResponse>
                {
                    Path = path, Outcome = ApiOutcome.ActionsDisabled,
                    Message = !Auth.HasAccount ? "Hesap yok." : State == null || FromCache ? "Durum henüz sunucudan alınmadı; önce sync." : "Çevrimdışı: eylemler kapalı.",
                };
                Record(disabled);
                return disabled;
            }

            request.StateVersion = State.StateVersion;
            request.RequestId = Guid.NewGuid();
            var pending = new PendingAction(path, ErlikJson.Serialize(request), request.RequestId);
            lock (_gate)
            {
                Pending = pending;
            }

            return await SendPendingAsync(pending, cancellationToken);
        }

        /// <summary>Ağ hatasıyla kalan eylemi aynı gövde ve aynı istek kimliğiyle yeniden gönderir.</summary>
        public Task<ApiResponse<SyncResponse>> RetryPendingAsync(CancellationToken cancellationToken)
        {
            var pending = Pending;
            if (pending == null)
            {
                return Task.FromResult(new ApiResponse<SyncResponse> { Outcome = ApiOutcome.ActionsDisabled, Message = "Bekleyen eylem yok." });
            }

            return SendPendingAsync(pending, cancellationToken);
        }

        public Task<ApiResponse<SyncResponse>> StartOrdinaryAsync(int queue, IEnumerable<Guid> heroes, string layer, int minutes, CancellationToken ct) =>
            ActAsync("/expeditions/ordinary/start",
                new OrdinaryStartRequest { QueueIndex = queue, HeroIds = heroes.ToList(), Layer = layer, DurationMinutes = minutes }, ct);

        public Task<ApiResponse<SyncResponse>> StartDeepAsync(IEnumerable<Guid> heroes, string layer, bool truth, CancellationToken ct) =>
            ActAsync("/expeditions/deep/start",
                new DeepStartRequest { HeroIds = heroes.ToList(), Layer = layer, Telling = truth ? Values.Truth : Values.Lie }, ct);

        public Task<ApiResponse<SyncResponse>> CollectOrdinaryAsync(int queue, CancellationToken ct) =>
            ActAsync("/expeditions/collect", new CollectRequest { Kind = Values.Ordinary, QueueIndex = queue }, ct);

        /// <summary>Yol Tütsüsü (F3-05): kuyruktaki süren sıradan sefere eldeki bir tütsü. Satın alma yok.</summary>
        public Task<ApiResponse<SyncResponse>> UseIncenseAsync(int queue, CancellationToken ct) =>
            ActAsync("/expeditions/incense", new IncenseRequest { QueueIndex = queue }, ct);

        public Task<ApiResponse<SyncResponse>> CollectDeepAsync(CancellationToken ct) =>
            ActAsync("/expeditions/collect", new CollectRequest { Kind = Values.DeepKind }, ct);

        public Task<ApiResponse<SyncResponse>> DecideDeathAsync(Guid hero, bool bury, CancellationToken ct) =>
            ActAsync("/expeditions/death-decision", new DeathDecisionRequest { HeroId = hero, Decision = bury ? Values.Bury : Values.Melt }, ct);

        public Task<ApiResponse<SyncResponse>> EquipAsync(Guid item, Guid hero, string slot, CancellationToken ct) =>
            ActAsync("/inventory/equip", new EquipRequest { ItemId = item, HeroId = hero, Slot = slot }, ct);

        public Task<ApiResponse<SyncResponse>> UnequipAsync(Guid item, CancellationToken ct) =>
            ActAsync("/inventory/unequip", new ItemRequest { ItemId = item }, ct);

        public Task<ApiResponse<SyncResponse>> MeltAsync(Guid item, CancellationToken ct) => ActAsync("/inventory/melt", new ItemRequest { ItemId = item }, ct);

        public Task<ApiResponse<SyncResponse>> RerollAsync(Guid item, CancellationToken ct) =>
            ActAsync("/inventory/reroll", new ItemRequest { ItemId = item }, ct);

        public Task<ApiResponse<SyncResponse>> AcceptDoorAsync(Guid doorHero, CancellationToken ct) =>
            ActAsync("/door/accept", new DoorRequest { DoorHeroId = doorHero }, ct);

        public Task<ApiResponse<SyncResponse>> ReplaceWithDoorAsync(Guid doorHero, Guid hero, CancellationToken ct) =>
            ActAsync("/door/replace", new DoorReplaceRequest { DoorHeroId = doorHero, HeroId = hero }, ct);

        public Task<ApiResponse<SyncResponse>> DeclineDoorAsync(Guid doorHero, CancellationToken ct) =>
            ActAsync("/door/decline", new DoorRequest { DoorHeroId = doorHero }, ct);

        /// <summary>
        /// Girişin niyeti (F3-04, <c>/intro/advance</c>): <see cref="IntroIntents"/>. Adımı sunucu tutar; yanlış adımdaki niyet
        /// 409 <c>intro_step_mismatch</c>.
        /// </summary>
        public Task<ApiResponse<SyncResponse>> AdvanceIntroAsync(string intent, CancellationToken ct) =>
            ActAsync("/intro/advance", new IntroRequest { Intent = intent }, ct);

        public Task<ApiResponse<SyncResponse>> StartBossAsync(IEnumerable<Guid> heroes, string layer, CancellationToken ct) =>
            ActAsync("/boss/start", new BossStartRequest { HeroIds = heroes.ToList(), Layer = layer }, ct);

        public Task<ApiResponse<SyncResponse>> SubmitBossAsync(Guid session, BossPlay play, CancellationToken ct) =>
            ActAsync("/boss/submit", new BossSubmitRequest { SessionId = session, Log = play.Log.ToList(), Outcome = play.Outcome, Hash = play.Hash }, ct);

        public Task<ApiResponse<SyncResponse>> AbandonBossAsync(Guid session, CancellationToken ct) =>
            ActAsync("/boss/abandon", new BossAbandonRequest { SessionId = session }, ct);

        /// <summary>
        /// Boss savaşı: açık oturum yoksa açar (<paramref name="heroes"/>, <paramref name="layer"/>), boss_seed ve dondurulan takımla
        /// savaşı Core'un otomatik oyuncusuyla yerelde oynatır, girdi kaydını gönderir. Sonucu sunucu verir (won, lost ya da rejected).
        /// </summary>
        public async Task<BossRun> PlayBossAsync(ContentPack pack, IEnumerable<Guid> heroes, string layer, CancellationToken ct)
        {
            var run = new BossRun();
            var session = State?.BossSession;
            if (session == null)
            {
                run.Start = await StartBossAsync(heroes, layer, ct);
                if (!run.Start.Ok)
                {
                    return run;
                }

                session = run.Start.Value.BossSession;
            }

            try
            {
                run.Play = BossRunner.Play(pack, session);
            }
            catch (BossSetupException e)
            {
                run.SetupError = e.Message;
                Tell("Boss savaşı kurulamadı, kayıt gönderilmedi: " + e.Message);
                return run;
            }

            run.Submit = await SubmitBossAsync(session.Id, run.Play, ct);
            if (run.Status == Values.Rejected)
            {
                Tell("Sunucu savaşı reddetti (" + run.Submit.Value.BossResult.Error + "); ödül yok.");
            }

            return run;
        }

        /// <summary>Seferde, derin yuvada ya da açık boss oturumunda olmayan, yaşayan ya da yaralı kahramanlar (en fazla 4, sağlamlar önce).</summary>
        public static List<Guid> IdleTeam(SyncResponse state, int max = 4)
        {
            var busy = new HashSet<Guid>();
            foreach (var queue in state.Queues ?? new List<QueueView>())
            {
                foreach (var id in queue.Expedition?.Team ?? new List<Guid>())
                {
                    busy.Add(id);
                }
            }

            foreach (var id in state.Deep?.Team ?? new List<Guid>())
            {
                busy.Add(id);
            }

            foreach (var member in state.BossSession?.Team ?? new List<CombatantView>())
            {
                busy.Add(member.Hero);
            }

            return (state.Heroes ?? new List<HeroView>())
                .Where(h => !busy.Contains(h.Id) && (h.Status == Values.Alive || h.Status == Values.Wounded))
                .OrderBy(h => h.Status == Values.Alive ? 0 : 1)
                .Take(max).Select(h => h.Id).ToList();
        }

        /// <summary>Önbelleği siler (geliştirici paneli); gösterilen durum kalır ama yeniden açılışta önbellek olmaz.</summary>
        public void ClearCache() => _cache.Clear();

        private async Task<ApiResponse<SyncResponse>> SendPendingAsync(PendingAction pending, CancellationToken cancellationToken)
        {
            ApiResponse<SyncResponse> response = null;
            for (var attempt = 0; attempt <= RetryDelays.Length; attempt++)
            {
                if (attempt > 0)
                {
                    await _delay.Wait(RetryDelays[attempt - 1], cancellationToken);
                }

                response = await _api.PostAsync<SyncResponse>(pending.Path, pending.Body, cancellationToken);
                response.RequestId = pending.RequestId;
                response.Attempts = attempt + 1;
                if (!Transient(response))
                {
                    break;
                }
            }

            if (response.Outcome != ApiOutcome.NetworkError)
            {
                lock (_gate)
                {
                    if (Pending == pending)
                    {
                        Pending = null;
                    }
                }
            }

            if (response.Outcome == ApiOutcome.Rejected && response.Status == 409 && response.ErrorCode == Values.StaleStateVersion)
            {
                // Başka bir cihaz ya da eski bir ekran durumu değiştirmiş: önce güncel durumu al, sonra kullanıcıya söyle.
                Record(response);
                var sync = await SyncAsync(null, cancellationToken);
                response.Outcome = ApiOutcome.StaleStateSynced;
                response.Message = sync.Ok
                    ? "Durum başka bir yerde değişmişti; güncellendi. Eylem gönderilmedi, yeniden seç."
                    : "Durum başka bir yerde değişmişti; güncellenemedi (" + sync.Message + ").";
                Tell(response.Message);
                Record(response);
                return response;
            }

            Finish(response);
            return response;
        }

        private static bool Transient<T>(ApiResponse<T> response)
            where T : class =>
            response.Outcome == ApiOutcome.NetworkError || response.Status == 502 || response.Status == 503 || response.Status == 504;

        private Task<ApiResponse<SyncResponse>> PostSyncAsync(long version, string heirName, CancellationToken cancellationToken) =>
            _api.PostAsync<SyncResponse>("/sync", ErlikJson.Serialize(new SyncRequest { StateVersion = version, HeirName = heirName }), cancellationToken);

        private void Finish(ApiResponse<SyncResponse> response)
        {
            ReturnReport report = null;
            lock (_gate)
            {
                if (response.Ok)
                {
                    report = response.Value?.Collected != null ? ReturnReport.From(State, response.Value, response.RequestId) : null;
                    State = response.Value;
                    StateJson = response.Json;
                    FromCache = false;
                    Offline = false;
                    _clock.Observe(response.Value.ServerTime);
                }
                else if (response.Outcome == ApiOutcome.NetworkError)
                {
                    Offline = true;
                }
                else if (response.Status != 0)
                {
                    // Sunucu yanıt verdi (ret de olsa): çevrimiçiyiz.
                    Offline = false;
                }
            }

            if (response.Ok && Auth.AccountId is Guid account)
            {
                try
                {
                    _cache.Save(account, response.Json, response.Value.StateVersion);
                }
                catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
                {
                    Tell("Önbellek yazılamadı: " + e.Message);
                }
            }

            if (report != null)
            {
                Reports.Add(report);
            }

            if (response.Outcome == ApiOutcome.NetworkError)
            {
                Tell(Pending != null
                    ? "Sunucuya ulaşılamadı; eylemin sonucu belli değil. Aynı istekle yeniden denenebilir."
                    : "Sunucuya ulaşılamadı; son bilinen durum salt okunur gösteriliyor.");
            }

            Record(response);
        }

        private void Record<T>(ApiResponse<T> response)
            where T : class
        {
            LastCall = new CallRecord(response.Path, response.Outcome, response.Status, response.Body, response.Message, response.RequestId, response.Attempts);
            Changed?.Invoke();
        }

        private void Tell(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            LastNotice = message;
            Notice?.Invoke(message);
            Changed?.Invoke();
        }
    }
}
