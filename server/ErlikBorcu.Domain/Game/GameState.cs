using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Domain.Accounts;
using ErlikBorcu.Domain.Game.Expeditions;
using ErlikBorcu.Domain.Game.Rules;

namespace ErlikBorcu.Domain.Game;

/// <summary>Bir kuyruğun /sync sonucu.</summary>
public sealed record QueueSync(int QueueIndex, long MinutesProcessed);

/// <summary>/sync'te işlenen süre, kuyruk kuyruk.</summary>
public sealed record SyncOutcome(bool Started, IReadOnlyList<QueueSync> Queues);

/// <summary>Sıradan sefer başlatmanın sonucu (Core: ExpeditionStartError).</summary>
public sealed record StartOutcome(ExpeditionStartError Error, OrdinaryExpedition? Expedition)
{
    public bool Accepted => Error == ExpeditionStartError.None;
}

/// <summary>
/// Bir hesabın oyun durumu (yükleme ve kaydetme Infrastructure'da). Zamanı işleyen ve sefer başlatan yer burasıdır;
/// her ikisi de Core'u çağırır. Yeni eklenen satırlar <see cref="Added"/>'dadır.
/// </summary>
public sealed class GameState
{
    /// <summary>İlk kuşağın mirasçısının adı oyuncu ad verene kadar.</summary>
    public const string DefaultHeirName = "Er";

    private readonly List<object> _added = new();

    public GameState(Account account, Generation? generation, Karalik? karalik, AccountResources? resources,
        IEnumerable<DailyBudget> queues, IEnumerable<OrdinaryExpedition> expeditions, IEnumerable<Hero> heroes)
    {
        Account = account;
        Generation = generation;
        Karalik = karalik;
        Resources = resources;
        Queues = queues.OrderBy(q => q.QueueIndex).ToList();
        Expeditions = expeditions.ToList();
        Heroes = heroes.ToList();
    }

    public Account Account { get; }

    public Generation? Generation { get; private set; }

    public Karalik? Karalik { get; private set; }

    public AccountResources? Resources { get; private set; }

    public List<DailyBudget> Queues { get; }

    public List<OrdinaryExpedition> Expeditions { get; }

    /// <summary>Açık kuşağın kahramanları.</summary>
    public List<Hero> Heroes { get; }

    public IReadOnlyList<object> Added => _added;

    public bool IsStarted => Generation != null;

    /// <summary>Göm ya da erit kararı bekleyen ölüler varsa yeni derin sefer kilitlidir (Core: PendingDeathDecision).</summary>
    public IReadOnlyList<Hero> PendingDeaths => Heroes.Where(h => h.AwaitsDeathDecision).ToList();

    public bool HasPendingDeathDecision => Heroes.Any(h => h.AwaitsDeathDecision);

    public BlackeningTier? Tier => Karalik?.Tier;

    /// <summary>Kuyu Kandili şu an açık mı.</summary>
    public bool WellLampAt(DateTimeOffset at) => Resources?.HasWellLamp(at) ?? false;

    public OrdinaryExpedition? ExpeditionIn(int queueIndex) => Expeditions.SingleOrDefault(e => e.QueueIndex == queueIndex);

    /// <summary>
    /// Geçen süreyi işler: her kuyruk Core'un <see cref="ExpeditionQueue.Visit"/>'iyle son işlenen andan sunucunun
    /// şimdiki zamanına kadar ilerler (çevrimdışı sınır, günlük bütçe, 04:00 TR gün dönümü, sefer süresi Core'da).
    /// /sync oyuncunun dönüşüdür, çevrimdışı sınır buradan yeniden başlar. İlk sync'te ilk kuşak ve ilk kuyruk açılır.
    /// </summary>
    public SyncOutcome Sync(ContentPack pack, DateTimeOffset now)
    {
        var started = EnsureStarted(now);
        var nowSeconds = now.ToUnixTimeSeconds();
        var results = new List<QueueSync>();
        foreach (var budget in Queues)
        {
            if (nowSeconds / 60 < budget.LastTickMinute)
            {
                // Sunucu saati geri gitti (Core zamanın geri gitmesine izin vermez): bu kuyrukta işlenecek süre yok.
                results.Add(new QueueSync(budget.QueueIndex, 0));
                continue;
            }

            var record = ExpeditionIn(budget.QueueIndex);
            var before = record == null ? null : CoreState.State(pack, Account.Kol, Generation!.Number, record);
            // Kandil hakkı, çevrimdışı pencerenin başladığı anda (son dönüş) açık mıydı.
            var lamp = WellLampAt(DateTimeOffset.FromUnixTimeSeconds(budget.LastVisitMinute * 60));
            var queue = CoreState.Queue(budget, before).Visit(nowSeconds, lamp);
            CoreState.Write(budget, queue);
            if (record != null)
            {
                CoreState.Write(record, queue.Expedition!);
            }

            results.Add(new QueueSync(budget.QueueIndex, (queue.Expedition?.MinutesElapsed ?? 0) - (before?.MinutesElapsed ?? 0)));
        }

        Account.MarkSynced(now);
        return new SyncOutcome(started, results);
    }

    /// <summary>
    /// Sıradan kuyrukta sefer başlatır (F2-04 uç noktası bunu kullanacak). Yuva kuralları Core'un
    /// <see cref="ExpeditionBoard.StartOrdinary"/>'sindedir: kuyruk dolu, kahraman başka seferde ya da karar bekliyor.
    /// </summary>
    public StartOutcome StartOrdinary(ContentPack pack, int queueIndex, string layerId, IReadOnlyList<(Hero Hero, IReadOnlyList<InventoryItem> Equipment)> team,
        int durationMinutes, int startDepth, DateTimeOffset now)
    {
        var generation = Generation ?? throw new InvalidOperationException("Önce /sync: kuşak açılmadı.");
        var budget = Queues.SingleOrDefault(q => q.QueueIndex == queueIndex) ?? throw new ArgumentOutOfRangeException(nameof(queueIndex));
        if (team.Any(m => m.Hero.GenerationId != generation.Id || m.Hero.IsGone))
        {
            throw new ArgumentException("Takımdaki kahramanlar bu kuşağın kadrosunda olmalı.", nameof(team));
        }

        var members = team.Select(m => new MemberSnapshot(m.Hero.Id, m.Hero.ContentId, m.Hero.Class, m.Hero.Status == HeroStatus.Wounded,
            m.Hero.Trust, m.Equipment.Select(ItemSnapshot.From).ToArray())).ToArray();
        var number = generation.ExpeditionsStarted;
        var draft = new OrdinaryExpedition(Account.Id, queueIndex, generation.Id, number, generation.DescentNumber, layerId, durationMinutes, 0,
            false, startDepth, ErlikBorcu.Core.Numerics.Fixed.One.Raw, members, now);
        var plan = CoreState.Plan(pack, Account.Kol, generation.Number, draft);

        var board = Board(pack);
        var lamp = WellLampAt(now);
        var result = board.StartOrdinary(Queues.IndexOf(budget), plan, now.ToUnixTimeSeconds(), lamp);
        if (!result.Accepted)
        {
            return new StartOutcome(result.Error, null);
        }

        generation.NextExpeditionNumber();
        var expedition = new OrdinaryExpedition(Account.Id, queueIndex, generation.Id, number, generation.DescentNumber, layerId, durationMinutes,
            plan.EffectiveMinutes, plan.EndsInDefeat, startDepth, plan.EmberMultiplier.Raw, members, now);
        CoreState.Write(budget, result.Board.Queues[Queues.IndexOf(budget)]);
        Expeditions.Add(expedition);
        _added.Add(expedition);
        return new StartOutcome(ExpeditionStartError.None, expedition);
    }

    private ExpeditionBoard Board(ContentPack pack)
    {
        var generation = Generation!;
        var queues = Queues.Select(b =>
        {
            var record = ExpeditionIn(b.QueueIndex);
            return CoreState.Queue(b, record == null ? null : CoreState.State(pack, Account.Kol, generation.Number, record));
        });
        // Bekleyen ölüler (derin sefer F2-04'te saklanacak): Core yalnızca kimliklerine bakar.
        var anyLayer = pack.Layers[0];
        var pending = PendingDeaths.Select(h => new FallenHero(
            new ExpeditionMember(new ErlikBorcu.Core.Content.HeroId(h.ContentId), h.Class, Array.Empty<ErlikBorcu.Core.Items.ItemInstance>(), false), anyLayer));
        return new ExpeditionBoard(queues, DeepSlot.Empty, ErlikBorcu.Core.Items.Inventory.Empty, pending);
    }

    private bool EnsureStarted(DateTimeOffset now)
    {
        if (Generation != null)
        {
            return false;
        }

        var start = LineageRules.StartFirst(Account.Id, DefaultHeirName, now);
        Generation = start.Generation;
        Karalik = start.Karalik;
        _added.Add(start.Generation);
        _added.Add(start.Karalik);
        _added.Add(start.Stats);

        if (Resources == null)
        {
            Resources = new AccountResources(Account.Id);
            _added.Add(Resources);
        }

        if (Queues.Count == 0)
        {
            // İlk sıradan kuyruk; ikincisi Borç Defteri ilerlemesiyle açılır (kanon).
            var minute = now.ToUnixTimeSeconds() / 60;
            var queue = new DailyBudget(Account.Id, 0, GameDay.FromUtcSeconds(now.ToUnixTimeSeconds()).Number, minute);
            Queues.Add(queue);
            _added.Add(queue);
        }

        return true;
    }
}
