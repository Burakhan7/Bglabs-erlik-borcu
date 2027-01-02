using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Lodge;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Trust;
using ErlikBorcu.Domain.Accounts;
using ErlikBorcu.Domain.Game.Expeditions;
using ErlikBorcu.Domain.Game.Rules;
using CoreHeroId = ErlikBorcu.Core.Content.HeroId;

namespace ErlikBorcu.Domain.Game;

/// <summary>Bir kuyruğun /sync sonucu.</summary>
public sealed record QueueSync(int QueueIndex, long MinutesProcessed);

/// <summary>/sync'te işlenen süre, kuyruk kuyruk.</summary>
public sealed record SyncOutcome(bool Started, IReadOnlyList<QueueSync> Queues);

/// <summary>Bir oyun eyleminin reddedilme sebebi. Yuva kurallarından gelenler Core'un <see cref="ExpeditionStartError"/>'üdür.</summary>
public enum GameActionError
{
    None = 0,
    NotStarted,
    UnknownHero,
    UnknownLayer,
    UnknownQueue,
    InvalidTeam,
    InvalidDuration,
    QueueBusy,
    DeepSlotOccupied,
    PendingDeathDecision,
    HeroOnDeepExpedition,
    HeroOnOrdinaryExpedition,
    HeroAwaitingDeathDecision,
    NothingToCollect,
    NotFinished,
    NotFallen,

    // ---- Envanter (F2-05) ----
    UnknownItem,
    WrongSlot,
    ItemEquipped,
    NotEquipped,
    CannotReroll,
    NotEnoughEmbers,

    // ---- Boss oturumu (F2-06) ----
    HeroInBossBattle,
    BossSessionOpen,
    BossSessionNotOpen,
    BossSessionExpired,
    DepthNotFull,
    FloorLocked,
    BossAlreadyDefeated,
    BossNotAvailable,

    // ---- Kapı (F2-08) ----
    UnknownDoorHero,
    DoorHeroNotWaiting,
    LodgeFull,

    // ---- Giriş (F3-04) ----
    IntroInProgress,
    IntroStepMismatch,
    IntroDone,
    TutorialAlreadyStarted,

    // ---- Yol Tütsüsü (F3-05) ----
    NoIncense,
    BudgetExhausted,
    NoRunningExpedition,
    IncenseClosed,
}

public enum CollectKind
{
    Ordinary = 0,
    Deep = 1,

    /// <summary>Girişin öğretici seferi (F3-04).</summary>
    Tutorial = 2,
}

public enum DeathDecision
{
    /// <summary>Göm: −3 Karalık, mezarlığa taş.</summary>
    Bury = 0,

    /// <summary>Erit: +4 Karalık.</summary>
    Melt = 1,
}

/// <summary>Başlatma sonucu; reddedildiyse sebep ve (varsa) çakışan kahraman.</summary>
public sealed record StartOutcome(GameActionError Error, Guid? ConflictingHero = null)
{
    public bool Accepted => Error == GameActionError.None;
}

/// <summary>Dönen kahramanın yeni durumu (yaralı ya da sağlam).</summary>
public sealed record HeroReturn(Guid HeroId, HeroStatus Status);

/// <summary>Toplanan dönüş: ganimet (yeni eşyalar, opak kimlikli), kor, dönenler ve ölen.</summary>
public sealed record CollectOutcome(GameActionError Error, CollectKind Kind, int? QueueIndex, bool Defeated, long Embers,
    IReadOnlyList<InventoryItem> Items, IReadOnlyList<HeroReturn> Returned, Guid? Fallen)
{
    public bool Accepted => Error == GameActionError.None;

    internal static CollectOutcome Rejected(GameActionError error, CollectKind kind, int? queue) =>
        new(error, kind, queue, false, 0, Array.Empty<InventoryItem>(), Array.Empty<HeroReturn>(), null);
}

/// <summary>Bir hesabın saklanan oyun satırları (Infrastructure yükler).</summary>
public sealed class GameRecords
{
    public Generation? Generation { get; init; }

    public Karalik? Karalik { get; init; }

    public GenerationStats? Stats { get; init; }

    public AccountResources? Resources { get; init; }

    public IEnumerable<DailyBudget> Queues { get; init; } = Array.Empty<DailyBudget>();

    public IEnumerable<OrdinaryExpedition> Expeditions { get; init; } = Array.Empty<OrdinaryExpedition>();

    public DeepExpedition? Deep { get; init; }

    /// <summary>Açık kuşağın kahramanları.</summary>
    public IEnumerable<Hero> Heroes { get; init; } = Array.Empty<Hero>();

    /// <summary>Açık kuşağın eşyaları.</summary>
    public IEnumerable<InventoryItem> Items { get; init; } = Array.Empty<InventoryItem>();

    public IEnumerable<StoryChoice> StoryChoices { get; init; } = Array.Empty<StoryChoice>();

    /// <summary>Kapanmış kuşaklar (Karalık durumunu baştan kurmak için).</summary>
    public IEnumerable<Generation> PastGenerations { get; init; } = Array.Empty<Generation>();

    /// <summary>Bütün kuşakların Karalık günlüğü.</summary>
    public IEnumerable<KaralikLogEntry> KaralikLog { get; init; } = Array.Empty<KaralikLogEntry>();

    /// <summary>Açık kuşağın kat ilerlemeleri (bütün inişler; Domain yalnızca şu anki inişe bakar).</summary>
    public IEnumerable<FloorProgress> Floors { get; init; } = Array.Empty<FloorProgress>();

    /// <summary>Hesabın en son boss oturumu (açıksa açık oturum odur; hesapta en fazla bir açık oturum vardır).</summary>
    public BossSession? BossSession { get; init; }

    /// <summary>Hesabın kapı ve gün durumu (F2-08).</summary>
    public LodgeState? Lodge { get; init; }

    /// <summary>Hesabın en son günlük sayaç satırı (F2-08).</summary>
    public DailyCounters? Counters { get; init; }

    /// <summary>Açık kuşağın kapı kahramanları (bekleyenler ve karara bağlananlar).</summary>
    public IEnumerable<DoorHero> Door { get; init; } = Array.Empty<DoorHero>();

    /// <summary>Hesabın mezarlığı (bütün kuşaklar; mezarlık hesaba bağlıdır).</summary>
    public IEnumerable<GraveyardEntry> Graveyard { get; init; } = Array.Empty<GraveyardEntry>();

    /// <summary>Mezarlıktaki taşların kahramanlarının adı ve sınıfı.</summary>
    public IEnumerable<GraveName> GraveNames { get; init; } = Array.Empty<GraveName>();

    /// <summary>Defterin sayfaları (hesabın bütün kuşakları; defter kola aittir, F3-04).</summary>
    public IEnumerable<LedgerPage> LedgerPages { get; init; } = Array.Empty<LedgerPage>();

    /// <summary>Defterin Paid sütunu (hesabın bütün kuşakları).</summary>
    public IEnumerable<LedgerPaidRow> LedgerPaid { get; init; } = Array.Empty<LedgerPaidRow>();

    /// <summary>Açılmış yüzleşmeler (hesabın bütün kuşakları; yeniden okunabilir, F3-08).</summary>
    public IEnumerable<Confrontation> Confrontations { get; init; } = Array.Empty<Confrontation>();
}

/// <summary>
/// Bir hesabın oyun durumu (yükleme ve kaydetme Infrastructure'da). Zamanı işleyen, sefer başlatan, dönüşü toplayan ve
/// ölüm kararını veren yer burasıdır; kuralların hepsi Core'dadır (<see cref="ExpeditionBoard"/>, <see cref="Blackening"/>,
/// <see cref="HeroTrust"/>, <see cref="YsoldeTrust"/>, <see cref="EmberGain"/>) ve korunan alanlara yalnızca
/// <c>Domain.Game.Rules</c> yazar. Her eylem önce geçen süreyi işler. Yeni satırlar <see cref="Added"/>'da, silinenler
/// <see cref="Removed"/>'dadır.
/// </summary>
public sealed partial class GameState
{
    /// <summary>Bir seferdeki en fazla kahraman (Core: <see cref="ExpeditionCapacity.MaxTeamSize"/>).</summary>
    public const int MaxTeamSize = ExpeditionCapacity.MaxTeamSize;

    /// <summary>Yer tutucu: sıradan sefer süresi sınırları (dakika; üst sınır bir günlük bütçe).</summary>
    public const int MinOrdinaryMinutes = 30;

    public const int MaxOrdinaryMinutes = ExpeditionQueue.DailyBudgetMinutes;

    private readonly List<object> _added = new();
    private readonly List<object> _removed = new();
    private readonly List<Generation> _pastGenerations;
    private readonly List<KaralikLogEntry> _karalikLog;
    private readonly List<GraveyardEntry> _graveyard;
    private readonly Dictionary<Guid, GraveName> _graveNames;

    public GameState(Account account, GameRecords records)
    {
        Account = account;
        Generation = records.Generation;
        Karalik = records.Karalik;
        Stats = records.Stats;
        Resources = records.Resources;
        Queues = records.Queues.OrderBy(q => q.QueueIndex).ToList();
        Expeditions = records.Expeditions.ToList();
        Deep = records.Deep;
        Heroes = records.Heroes.ToList();
        Items = records.Items.ToList();
        StoryChoices = records.StoryChoices.ToList();
        _pastGenerations = records.PastGenerations.ToList();
        _karalikLog = records.KaralikLog.ToList();
        _graveyard = records.Graveyard.ToList();
        _graveNames = records.GraveNames.ToDictionary(n => n.HeroId);
        Floors.AddRange(records.Floors);
        Boss = records.BossSession is { IsOpen: true } open ? open : null;
        _lastClosed = records.BossSession is { IsOpen: false } closed ? closed : null;
        LoadDoor(records);
        LoadLedger(records);
        _confrontations.AddRange(records.Confrontations);
    }

    public Account Account { get; }

    public Generation? Generation { get; private set; }

    public Karalik? Karalik { get; private set; }

    public GenerationStats? Stats { get; private set; }

    public AccountResources? Resources { get; private set; }

    public List<DailyBudget> Queues { get; }

    public List<OrdinaryExpedition> Expeditions { get; }

    public DeepExpedition? Deep { get; private set; }

    public List<Hero> Heroes { get; }

    public List<InventoryItem> Items { get; }

    public List<StoryChoice> StoryChoices { get; }

    public IReadOnlyList<object> Added => _added;

    /// <summary>
    /// Mezarlık (F3-02): gömülme sırasıyla (an, sonra taş kimliği). Adı bilinmeyen taş (kahraman satırı yok) gösterilmez.
    /// </summary>
    public IReadOnlyList<GraveStone> Graveyard =>
        _graveyard.OrderBy(g => g.BuriedAt.UtcTicks / 10).ThenBy(g => g.Id)
            .Where(g => _graveNames.ContainsKey(g.HeroId))
            .Select(g => new GraveStone(g.HeroId, _graveNames[g.HeroId].Name, _graveNames[g.HeroId].Class, GenerationNumber(g.GenerationId),
                g.DeathLayer, g.BuriedAt))
            .ToList();

    /// <summary>Kuşağın numarası (kolun kuşakları içinde); bilinmeyen kuşakta 0.</summary>
    public int GenerationNumber(Guid generationId) =>
        Generation?.Id == generationId ? Generation.Number : _pastGenerations.SingleOrDefault(g => g.Id == generationId)?.Number ?? 0;

    public IReadOnlyList<object> Removed => _removed;

    public bool IsStarted => Generation != null;

    /// <summary>Bu istekteki son süre işleme (eylemler de önce süreyi işler).</summary>
    public SyncOutcome? LastSync { get; private set; }

    /// <summary>Göm ya da erit kararı bekleyen ölüler varsa yeni derin sefer kilitlidir (Core: PendingDeathDecision).</summary>
    public IReadOnlyList<Hero> PendingDeaths => Heroes.Where(h => h.AwaitsDeathDecision).ToList();

    public bool HasPendingDeathDecision => Heroes.Any(h => h.AwaitsDeathDecision);

    public BlackeningTier? Tier => Karalik?.Tier;

    /// <summary>
    /// Açık kuşağın o günkü replik yaprağı: H(gen, BARK, gün_no) (F3-03). boss_seed gibi istemciye bilerek gider; istemci replik
    /// seçimini bununla yapar (Core: <c>BarkEngine</c>). Kök ve kuşak seed'i gitmez.
    /// </summary>
    public BarkSeed BarkSeedOf(GameDay day) => Account.Kol.Gen((ulong)Generation!.Number).Bark(day.SeedValue);

    /// <summary>Kuyu Kandili şu an açık mı.</summary>
    public bool WellLampAt(DateTimeOffset at) => Resources?.HasWellLamp(at) ?? false;

    public OrdinaryExpedition? ExpeditionIn(int queueIndex) => Expeditions.SingleOrDefault(e => e.QueueIndex == queueIndex);

    /// <summary>Kat 3'te kurban reddedildi ve Kat 6'ya henüz ulaşılmadı (Kat 6 seçimi verilmedi).</summary>
    public bool Floor3RefusalActive =>
        StoryChoices.Any(c => c.Choice == StoryChoiceId.Floor3 && c.Outcome == StoryOutcomes.Floor3Refusal) &&
        StoryChoices.All(c => c.Choice != StoryChoiceId.Floor6);

    /// <summary>Yeni seferin kor çarpanı (Core: <see cref="EmberGain.Multiplier"/>).</summary>
    public ErlikBorcu.Core.Numerics.Fixed EmberMultiplier =>
        EmberGain.Multiplier(Generation?.AnvilHeatLayers ?? 0, Floor3RefusalActive);

    /// <summary>
    /// Geçen süreyi işler: her kuyruk Core'un <see cref="ExpeditionQueue.Visit"/>'iyle son işlenen andan sunucunun
    /// şimdiki zamanına kadar ilerler (çevrimdışı sınır, günlük bütçe, 04:00 TR gün dönümü, sefer süresi Core'da).
    /// Derin sefer gerçek zamanla yürür, işlenecek bir şeyi yoktur. Oyun açılmadıysa <paramref name="heir"/> ile ilk
    /// kuşak açılır: <paramref name="intro"/> verilirse o sürümün girişiyle (boş kadro, adım death; F3-04), verilmezse girişsiz
    /// (giriş bitmiş sayılır, temel kadro içerikten; F3-04'ten önceki hesaplar gibi).
    /// </summary>
    public SyncOutcome Sync(ContentPack pack, DateTimeOffset now, HeirName? heir = null, IntroVariant? intro = null)
    {
        var started = false;
        if (Generation == null)
        {
            Open(pack, heir ?? throw new InvalidOperationException("İlk kuşağı açmak için mirasçının adı gerekli."), intro, now);
            started = true;
        }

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

        ExpireBossSession(now);
        ProcessDays(pack, now);
        Account.MarkSynced(now);
        LastSync = new SyncOutcome(started || (LastSync?.Started ?? false), results);
        return LastSync;
    }

    /// <summary>Derin seferin şu anki durumu (önizleme: geçen dakika, öldürme, ganimet). Ölüm zarı yalnızca toplamada görünür.</summary>
    public (DeepSlot Slot, ExpeditionState? State) DeepAt(ContentPack pack, DateTimeOffset now)
    {
        var slot = CoreState.Deep(pack, Account.Kol, Generation?.Number ?? 0, Deep);
        if (!slot.IsOccupied)
        {
            return (slot, null);
        }

        var seconds = Math.Max(now.ToUnixTimeSeconds(), slot.StartMinute * 60);
        return (slot, slot.State(seconds));
    }

    /// <summary>
    /// Sıradan kuyrukta sefer başlatır. Yuva kuralları Core'un <see cref="ExpeditionBoard.StartOrdinary"/>'sindedir:
    /// kuyruk dolu, kahraman başka seferde ya da karar bekliyor. Kuşam, kahramanların şu an kuşandığı eşyalardır.
    /// Kuyruğun bugünkü yol bütçesi bittiyse (Core: <see cref="ExpeditionQueue.BudgetRemaining"/>) sefer başlamaz
    /// (<see cref="GameActionError.BudgetExhausted"/>, F3-05); Core kuyruğu gün dönümüne kadar bekletirdi.
    /// </summary>
    public StartOutcome StartOrdinary(ContentPack pack, int queueIndex, IReadOnlyList<Guid> heroIds, string layerId, int durationMinutes,
        DateTimeOffset now)
    {
        if (!IsStarted)
        {
            return new StartOutcome(GameActionError.NotStarted);
        }

        if (IntroBlocks() is { } intro)
        {
            return new StartOutcome(intro);
        }

        Sync(pack, now);
        var generation = Generation!;
        var budget = Queues.SingleOrDefault(q => q.QueueIndex == queueIndex);
        if (budget == null)
        {
            return new StartOutcome(GameActionError.UnknownQueue);
        }

        if (!LayerExists(pack, layerId))
        {
            return new StartOutcome(GameActionError.UnknownLayer);
        }

        if (durationMinutes < MinOrdinaryMinutes || durationMinutes > MaxOrdinaryMinutes)
        {
            return new StartOutcome(GameActionError.InvalidDuration);
        }

        if (CoreState.Queue(budget, null).BudgetRemaining(now.ToUnixTimeSeconds()) <= 0)
        {
            return new StartOutcome(GameActionError.BudgetExhausted);
        }

        var team = Team(heroIds, out var teamError);
        if (team == null)
        {
            return new StartOutcome(teamError);
        }

        if (team.FirstOrDefault(h => InBossBattle(h.Id)) is { } fighting)
        {
            return new StartOutcome(GameActionError.HeroInBossBattle, fighting.Id);
        }

        var members = team.Select(h => Snapshot(h, h.Trust)).ToArray();
        var multiplier = EmberMultiplier;
        var number = generation.ExpeditionsStarted;
        var startDepth = StartDepthOf(layerId);
        var draft = new OrdinaryExpedition(Account.Id, queueIndex, generation.Id, number, generation.DescentNumber, layerId, durationMinutes, 0,
            false, startDepth, multiplier.Raw, members, now);
        var plan = CoreState.Plan(pack, Account.Kol, generation.Number, draft);

        var index = Queues.IndexOf(budget);
        var result = Board(pack).StartOrdinary(index, plan, now.ToUnixTimeSeconds(), WellLampAt(now));
        if (!result.Accepted)
        {
            return Rejected(result);
        }

        generation.NextExpeditionNumber();
        var expedition = new OrdinaryExpedition(Account.Id, queueIndex, generation.Id, number, generation.DescentNumber, layerId, durationMinutes,
            plan.EffectiveMinutes, plan.EndsInDefeat, startDepth, multiplier.Raw, members, now);
        CoreState.Write(budget, result.Board.Queues[index]);
        Expeditions.Add(expedition);
        _added.Add(expedition);
        return new StartOutcome(GameActionError.None);
    }

    /// <summary>
    /// Derin seferi elle başlatır (tek yuva; Core: <see cref="ExpeditionBoard.StartDeep"/>). Takımla gider, sıradan seferdeki
    /// takım sınırıyla (<see cref="MaxTeamSize"/>). Ölüm zarı takım büyüklüğünden bağımsız tektir (Core: descent → deep →
    /// DEATH); ölen VICTIM yaprağından seçilir. Risk ekranında Erlik takıma gerçeği ya da yalanı söyler, sefer başına bir kez:
    /// gerçek her üyenin güvenini artırır, yalan azaltır ve takım büyüklüğünden bağımsız bir kez +2 Karalık yazar (Core:
    /// <see cref="BlackeningOccurrence.LieToHero"/>). Plan söylenenden sonraki güvenle kurulur. Reddedilirse hiçbiri yazılmaz.
    /// </summary>
    public StartOutcome StartDeep(ContentPack pack, IReadOnlyList<Guid> heroIds, string layerId, DeepTelling telling, DateTimeOffset now)
    {
        if (!IsStarted)
        {
            return new StartOutcome(GameActionError.NotStarted);
        }

        if (IntroBlocks() is { } intro)
        {
            return new StartOutcome(intro);
        }

        Sync(pack, now);
        var generation = Generation!;
        if (!LayerExists(pack, layerId))
        {
            return new StartOutcome(GameActionError.UnknownLayer);
        }

        var team = Team(heroIds, out var teamError);
        if (team == null)
        {
            return new StartOutcome(teamError);
        }

        if (team.FirstOrDefault(h => InBossBattle(h.Id)) is { } fighting)
        {
            return new StartOutcome(GameActionError.HeroInBossBattle, fighting.Id);
        }

        var told = telling == DeepTelling.Lie ? HeroTrustEvent.ToldLie : HeroTrustEvent.ToldTruth;
        var trusts = team.Select(h => new HeroTrust(h.Trust).Apply(told)).ToArray();
        var members = team.Select((h, i) => Snapshot(h, trusts[i].Value)).ToArray();
        var multiplier = EmberMultiplier;
        var draft = new DeepExpedition(Account.Id, generation.Id, generation.DeepExpeditionsStarted, generation.DescentNumber, layerId,
            StartDepthOf(layerId), multiplier.Raw, members, telling, now.ToUnixTimeSeconds() / 60, now);
        var plan = CoreState.DeepPlan(pack, Account.Kol, generation.Number, draft);

        var result = Board(pack).StartDeep(plan, now.ToUnixTimeSeconds());
        if (!result.Accepted)
        {
            return Rejected(result);
        }

        generation.NextDeepNumber();
        for (var i = 0; i < team.Count; i++)
        {
            HeroRules.RecordTrust(team[i], trusts[i]);
        }

        if (telling == DeepTelling.Lie)
        {
            // Sefer başına bir yalan: konu takımın içerik kimliğine göre ilk kahramanı (giriş sırasından bağımsız).
            var subject = team.Select(h => h.ContentId).Order(StringComparer.Ordinal).First();
            RecordBlackening(BlackeningOccurrence.LieToHero(new CoreHeroId(subject)), now);
            StoryRules.RecordLie(Stats!);
        }

        Deep = draft;
        _added.Add(draft);
        return new StartOutcome(GameActionError.None);
    }

    /// <summary>
    /// Bitmiş seferin dönüşünü toplar (Core: <see cref="ExpeditionBoard.CollectOrdinary"/> ya da
    /// <see cref="ExpeditionBoard.CollectDeep"/>). Ganimet envantere yeni eşyalar olarak girer; her birine RNG'den
    /// bağımsız, rastgele bir kimlik verilir. Kor kuşağa yazılır. Dönenler yenilgide yaralı, değilse sağlamdır; kuşamları
    /// Core'un döndürdüğü haliyle (kahraman izi) güncellenir. Derin seferde ölen kahraman kararı bekler, kuşamı envantere döner.
    /// </summary>
    public CollectOutcome Collect(ContentPack pack, CollectKind kind, int? queueIndex, DateTimeOffset now)
    {
        if (!IsStarted)
        {
            return CollectOutcome.Rejected(GameActionError.NotStarted, kind, queueIndex);
        }

        if (IntroBlocks() is { } intro)
        {
            return CollectOutcome.Rejected(intro, kind, queueIndex);
        }

        Sync(pack, now);
        var generation = Generation!;
        var nowSeconds = now.ToUnixTimeSeconds();
        var board = Board(pack);
        if (kind == CollectKind.Ordinary)
        {
            var budget = Queues.SingleOrDefault(q => q.QueueIndex == queueIndex);
            if (budget == null)
            {
                return CollectOutcome.Rejected(GameActionError.UnknownQueue, kind, queueIndex);
            }

            var record = ExpeditionIn(budget.QueueIndex);
            if (record == null || !record.IsFinished)
            {
                return CollectOutcome.Rejected(record == null ? GameActionError.NothingToCollect : GameActionError.NotFinished, kind, queueIndex);
            }

            var index = Queues.IndexOf(budget);
            var collected = board.CollectOrdinary(index, nowSeconds, WellLampAt(now), out var finished);
            CoreState.Write(budget, collected.Queues[index]);
            var items = AddLoot(finished.Loot, now);
            GainEmbers(generation, finished.Embers, EmberSource.Expedition);
            CreditDepth(record.LayerId, record.StartDepth, finished.Depth.BasisPoints);
            var returned = Return(record.Team, finished.ReturningTeam());
            Expeditions.Remove(record);
            _removed.Add(record);
            ReturnToYard(pack, now);
            return new CollectOutcome(GameActionError.None, kind, queueIndex, finished.IsDefeated, finished.Embers, items, returned, null);
        }

        var deep = Deep;
        if (deep == null || !board.Deep.IsFinished(nowSeconds))
        {
            return CollectOutcome.Rejected(deep == null ? GameActionError.NothingToCollect : GameActionError.NotFinished, kind, null);
        }

        board.CollectDeep(nowSeconds, out var result);
        var loot = AddLoot(result.Expedition.Loot, now);
        GainEmbers(generation, result.Expedition.Embers, EmberSource.DeepExpedition);
        CreditDepth(deep.LayerId, deep.StartDepth, result.Expedition.Depth.BasisPoints);
        var back = Return(deep.Team, result.ReturningTeam);
        Guid? fallen = null;
        if (result.Fallen != null)
        {
            var hero = HeroFor(deep.Team, result.Fallen.Hero);
            HeroRules.Fall(hero, deep.LayerId);
            foreach (var item in result.FallenEquipment)
            {
                var stored = Items.Single(i => i.InstanceId == item.Id.Value);
                stored.Apply(item);
                stored.Equip(null);
            }

            fallen = hero.Id;
            back.Add(new HeroReturn(hero.Id, hero.Status));
        }

        Deep = null;
        _removed.Add(deep);
        ReturnToYard(pack, now);
        return new CollectOutcome(GameActionError.None, kind, null, result.Expedition.IsDefeated, result.Expedition.Embers, loot, back, fallen);
    }

    /// <summary>
    /// Ölen kahraman için göm ya da erit kararı (Kurgu İncili › Derin sefer kuralları). Karalık Core'dan:
    /// göm −3, erit +4. Göm mezarlığa taş ekler (<see cref="MemoryStone.BonusPermille"/>); Ak Kam geldiyse güveni de
    /// Core'dan güncellenir. Karar verilince kilit kalkar.
    /// </summary>
    public StartOutcome DecideDeath(ContentPack pack, Guid heroId, DeathDecision decision, DateTimeOffset now)
    {
        if (!IsStarted)
        {
            return new StartOutcome(GameActionError.NotStarted);
        }

        if (IntroBlocks() is { } intro)
        {
            return new StartOutcome(intro);
        }

        Sync(pack, now);
        var generation = Generation!;
        var hero = Heroes.SingleOrDefault(h => h.Id == heroId);
        if (hero == null)
        {
            return new StartOutcome(GameActionError.UnknownHero);
        }

        if (!hero.AwaitsDeathDecision)
        {
            return new StartOutcome(GameActionError.NotFallen);
        }

        var subject = new CoreHeroId(hero.ContentId);
        var ysolde = CoreState.Ysolde(generation);
        if (decision == DeathDecision.Bury)
        {
            RecordBlackening(BlackeningOccurrence.BuryFallenHero(subject), now);
            var layer = CoreState.Layer(pack, hero.FallenLayerId!);
            var stone = GraveyardRules.Bury(hero, Stats!, layer.Order, MemoryStone.BonusPermille, now);
            _added.Add(stone);
            _graveyard.Add(stone);
            _graveNames[hero.Id] = new GraveName(hero.Id, hero.Name, hero.Class);
            ysolde = ysolde.Apply(YsoldeTrustEvent.HeroBuried, out _);
        }
        else
        {
            RecordBlackening(BlackeningOccurrence.MeltFallenHero(subject), now);
            HeroRules.Melt(hero, Stats!);
            // Kahramanı eritmek de eritmedir: Paid'e satır yazar (sayfa yazmaz; son söz sayfası F4-04).
            WriteLedger(LedgerPaidSource.HeroMelt, null, LedgerSubject.Of(hero), now);
            ysolde = ysolde.Apply(YsoldeTrustEvent.HeroMelted, out _);
        }

        ResourceRules.RecordYsoldeTrust(generation, ysolde);
        return new StartOutcome(GameActionError.None);
    }

    /// <summary>Karalık olayını Core'da uygular (soyun bütün günlüğünden kurulan durum üstüne) ve kaydeder.</summary>
    private void RecordBlackening(BlackeningOccurrence occurrence, DateTimeOffset now)
    {
        var generation = Generation!;
        var state = BlackeningHistory.Replay(_pastGenerations.Append(generation), _karalikLog, Karalik!).Apply(occurrence, out _);
        foreach (var entry in KaralikRules.Record(Karalik!, generation, state, now))
        {
            _karalikLog.Add(entry);
            _added.Add(entry);
        }
    }

    /// <summary>Kat paketteyse true. Biçimi bozuk kimlik (Core: LayerId kat_…) de bilinmeyen kattır.</summary>
    private static bool LayerExists(ContentPack pack, string id)
    {
        try
        {
            return pack.TryGetLayer(new LayerId(id), out _);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static void GainEmbers(Generation generation, long embers, EmberSource source)
    {
        if (embers > 0)
        {
            ResourceRules.GainEmbers(generation, embers, source);
        }
    }

    private List<InventoryItem> AddLoot(IEnumerable<ItemInstance> loot, DateTimeOffset now)
    {
        var items = new List<InventoryItem>();
        foreach (var item in loot)
        {
            // Opak kimlik: CSPRNG'li v4 UUID, oyunun seed akışından bağımsız. İstemci eşyaya bununla başvurur.
            var stored = new InventoryItem(Guid.NewGuid(), Account.Id, Generation!.Id, item, now);
            items.Add(stored);
            Items.Add(stored);
            _added.Add(stored);
        }

        return items;
    }

    private List<HeroReturn> Return(IReadOnlyList<MemberSnapshot> team, IEnumerable<ExpeditionMember> returning)
    {
        var result = new List<HeroReturn>();
        foreach (var member in returning)
        {
            var hero = HeroFor(team, member.Hero);
            foreach (var item in member.Equipment)
            {
                Items.SingleOrDefault(i => i.InstanceId == item.Id.Value)?.Apply(item);
            }

            if (member.IsInjured)
            {
                HeroRules.Wound(hero);
            }
            else if (hero.Status == HeroStatus.Wounded)
            {
                HeroRules.Recover(hero);
            }

            result.Add(new HeroReturn(hero.Id, hero.Status));
        }

        return result;
    }

    private Hero HeroFor(IReadOnlyList<MemberSnapshot> team, CoreHeroId contentId)
    {
        var id = team.Single(m => m.ContentId == contentId.Value).HeroId;
        return Heroes.Single(h => h.Id == id);
    }

    /// <summary>Takım: 1-<see cref="MaxTeamSize"/> farklı kahraman, hepsi kadroda. Core kahramanı içerik kimliğiyle tanır.</summary>
    private List<Hero>? Team(IReadOnlyList<Guid> heroIds, out GameActionError error)
    {
        error = GameActionError.InvalidTeam;
        if (heroIds.Count == 0 || heroIds.Count > MaxTeamSize || heroIds.Distinct().Count() != heroIds.Count)
        {
            return null;
        }

        var team = new List<Hero>();
        foreach (var id in heroIds)
        {
            var hero = Heroes.SingleOrDefault(h => h.Id == id);
            if (hero == null || hero.IsGone)
            {
                error = GameActionError.UnknownHero;
                return null;
            }

            team.Add(hero);
        }

        if (team.Select(h => h.ContentId).Distinct().Count() != team.Count)
        {
            return null;
        }

        error = GameActionError.None;
        return team;
    }

    private MemberSnapshot Snapshot(Hero hero, int trust) =>
        new(hero.Id, hero.ContentId, hero.Class, hero.Status == HeroStatus.Wounded, trust,
            Items.Where(i => i.EquippedHeroId == hero.Id).Select(ItemSnapshot.From).ToArray());

    private ExpeditionBoard Board(ContentPack pack)
    {
        var generation = Generation!;
        var queues = Queues.Select(b =>
        {
            var record = ExpeditionIn(b.QueueIndex);
            return CoreState.Queue(b, record == null ? null : CoreState.State(pack, Account.Kol, generation.Number, record));
        });
        var pending = PendingDeaths.Select(h => new FallenHero(
            new ExpeditionMember(new CoreHeroId(h.ContentId), h.Class, Array.Empty<ItemInstance>(), false, new HeroTrust(h.Trust)),
            CoreState.Layer(pack, h.FallenLayerId!)));
        return new ExpeditionBoard(queues, CoreState.Deep(pack, Account.Kol, generation.Number, Deep), Inventory.Empty, pending);
    }

    private StartOutcome Rejected(ExpeditionStartResult result)
    {
        var error = result.Error switch
        {
            ExpeditionStartError.DeepSlotOccupied => GameActionError.DeepSlotOccupied,
            ExpeditionStartError.HeroOnDeepExpedition => GameActionError.HeroOnDeepExpedition,
            ExpeditionStartError.HeroOnOrdinaryExpedition => GameActionError.HeroOnOrdinaryExpedition,
            ExpeditionStartError.QueueBusy => GameActionError.QueueBusy,
            ExpeditionStartError.PendingDeathDecision => GameActionError.PendingDeathDecision,
            ExpeditionStartError.HeroAwaitingDeathDecision => GameActionError.HeroAwaitingDeathDecision,
            _ => throw new InvalidOperationException($"Bilinmeyen başlatma hatası: {result.Error}"),
        };
        var hero = result.ConflictingHero is { } id ? Heroes.FirstOrDefault(h => h.ContentId == id.Value)?.Id : null;
        return new StartOutcome(error, hero);
    }

    /// <summary>
    /// İlk kuşak: mirasçı, Karalık satırı, kaynaklar ve ilk sıradan kuyruk. Girişle açılırsa (F3-04) kadro boştur: ilk
    /// hikâyeli kahraman girişte kapıdan gelir, temel kadronun kalanı girişten sonraki ilk dönüşte alt sınır kuralıyla.
    /// Girişsiz açılışta temel kadro içerik paketindeki kahramanlardır (F3-04'ten önceki hesaplar böyle açıldı).
    /// </summary>
    private void Open(ContentPack pack, HeirName heir, IntroVariant? intro, DateTimeOffset now)
    {
        var start = LineageRules.StartFirst(Account.Id, heir.Value, now);
        if (intro is { } variant)
        {
            IntroRules.Begin(start.Generation, variant);
        }
        else
        {
            IntroRules.Skip(start.Generation);
        }

        Generation = start.Generation;
        Karalik = start.Karalik;
        Stats = start.Stats;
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

        if (intro != null)
        {
            return;
        }

        // Kadro kimlik sırasıyla doğar; depo da bu sırayla okur (GameStore), yanıt sırası her okumada aynı.
        foreach (var h in pack.Heroes.OrderBy(h => h.Id.Value, StringComparer.Ordinal))
        {
            var hero = new Hero(Guid.NewGuid(), Account.Id, start.Generation.Id, h.Id.Value, TemplateHeroes.RosterName(pack, h), h.Class,
                h.Kind == HeroKind.Story, now);
            Heroes.Add(hero);
            _added.Add(hero);
        }
    }
}

/// <summary>Hikâye seçimlerinin sonuç kimlikleri (story_choices.outcome). Seçim ekranları F4'te yazar.</summary>
public static class StoryOutcomes
{
    /// <summary>Kat 3'te kurbanı reddetmek: Kat 6'ya kadar kor %15 düşer.</summary>
    public const string Floor3Refusal = "ret";

    public const string Floor3Sacrifice = "kurban";
}
