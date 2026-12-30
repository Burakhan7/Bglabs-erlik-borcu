using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.BalanceSim;

/// <summary>
/// Gizli sonun taş koşulu (kanon, Kurgu İncili › Gizli sona uzaklık). Core'da henüz yok (gizli son F5-05'te);
/// simülatör yalnızca sayar.
/// </summary>
public static class HiddenEnding
{
    /// <summary>Dokuz ad: sekiz Karakız katı ve Ilgın Kız. Her ad bir gömülü ölümün taşını tüketir.</summary>
    public const int Names = 9;

    /// <summary>Bitirilen her Karakız hikâyesi bir adı taşsız yazar, gereken ölümü bir azaltır.</summary>
    public static int BuriedDeathsRequired(int maidenStories) => Math.Max(0, Names - maidenStories);

    /// <summary>Bir ölüm için beklenen derin sefer: 1000 / binde 60 ≈ 16,7 (Core'daki DeepRules'tan).</summary>
    public static long DeepExpeditionsFor(int deaths) =>
        (deaths * 1000L + DeepRules.DeathChancePermille - 1) / DeepRules.DeathChancePermille;
}

public sealed class SimulationOptions
{
    public PlayerProfile Profile { get; init; } = PlayerProfile.FiveADay;

    public int Days { get; init; } = 30;

    public ulong Seed { get; init; } = 1;

    public bool Incense { get; init; } = true;

    public int MaidenStories { get; init; }

    /// <summary>Monte Carlo için: gizli sona ulaşılınca dur (<see cref="Days"/> üst sınırdır).</summary>
    public bool StopWhenReached { get; init; }
}

/// <summary>Bir oyun gününün satırı.</summary>
public sealed class DayRow
{
    public int Day { get; init; }

    public int Returns { get; set; }

    /// <summary>O gün başlatılan derin sefer.</summary>
    public int DeepStarted { get; set; }

    /// <summary>Derin sefer yuvası boşken boşta kahraman olmadığı için başlatılamayan dönüşler.</summary>
    public int DeepBlocked { get; set; }

    public int Deaths { get; set; }

    public int Buried { get; set; }

    /// <summary>Kuyruğun o gün harcadığı yol bütçesi (gerçek zaman + tütsü), dakika: seferin o gün ilerlediği dakika.</summary>
    public long OrdinaryMinutes { get; set; }

    public long LootTime { get; set; }

    public long EmbersTime { get; set; }

    public long LootIncense { get; set; }

    public long EmbersIncense { get; set; }

    public long LootDeep { get; set; }

    public long EmbersDeep { get; set; }

    public int IncenseUsed { get; set; }

    public long IncenseMinutes { get; set; }

    /// <summary>Çevrimdışı sınır (12 saat) yüzünden geçmeyen sefer dakikası.</summary>
    public long OfflineWastedMinutes { get; set; }

    /// <summary>
    /// Kullanılmayan bütçenin geri kalanı: sıradan sefer bitmiş, oyuncunun dönüp yenisini başlatmasını bekliyor.
    /// Kullanılmayan bütçe = günlük bütçe − sıradan dakika = çevrimdışı sınır kaybı + bu.
    /// </summary>
    public long WaitingMinutes { get; set; }

    public BlackeningTier Tier { get; set; }

    public long TotalLoot => LootTime + LootIncense + LootDeep;

    public long TotalEmbers => EmbersTime + EmbersIncense + EmbersDeep;
}

public sealed class SimulationResult
{
    public SimulationResult(SimulationOptions options, IReadOnlyList<DayRow> days, int required, int buried, int? reachedDay)
    {
        Options = options;
        Days = days;
        RequiredDeaths = required;
        BuriedDeaths = buried;
        ReachedDay = reachedDay;
    }

    public SimulationOptions Options { get; }

    public IReadOnlyList<DayRow> Days { get; }

    /// <summary>9 − hikâye.</summary>
    public int RequiredDeaths { get; }

    public int BuriedDeaths { get; }

    /// <summary>Gömülü ölümün gerekene ulaştığı gün (1'den sayılır; 0 = hikâyeler yetti); ulaşılmadıysa null.</summary>
    public int? ReachedDay { get; }

    public int RemainingDeaths => Math.Max(0, RequiredDeaths - BuriedDeaths);

    /// <summary>Gizli sona kalan derin sefer tahmini (kalan ölüm × 1000 / 60).</summary>
    public long RemainingDeepEstimate => HiddenEnding.DeepExpeditionsFor(RemainingDeaths);

    /// <summary>Ulaşıldıysa o gün; değilse bu koşudaki günlük derin sefer ortalamasıyla tahmin.</summary>
    public int? EstimatedDay
    {
        get
        {
            if (ReachedDay.HasValue)
            {
                return ReachedDay;
            }

            var deep = Days.Sum(d => (long)d.DeepStarted);
            if (deep == 0)
            {
                return null;
            }

            return (int)(Days.Count + (RemainingDeepEstimate * Days.Count + deep - 1) / deep);
        }
    }
}

/// <summary>
/// Bir oyuncuyu gün gün simüle eder. Kurallar (kuyruk, bütçe, çevrimdışı sınır, tütsü, derin sefer, ölüm zarı,
/// Karalık) Core'dandır; burada yalnızca oyuncunun ne zaman döndüğü ve döndüğünde ne yaptığı vardır.
/// </summary>
public sealed class Simulator
{
    /// <summary>Simülasyonun ilk günü: 2027-01-04 04:00 TR (01:00 UTC) gün dönümü.</summary>
    public static readonly GameDay FirstDay = GameDay.FromUtcSeconds(1_798_938_000);

    private readonly ContentPack _pack;
    private readonly SimulationOptions _options;
    private readonly DescentSeed _descent;
    private readonly Layer _ordinaryLayer;
    private readonly Layer _deepLayer;
    private readonly int _required;

    private ExpeditionBoard _board;
    private Blackening _blackening = Blackening.FirstGeneration();
    private readonly SortedDictionary<string, ExpeditionMember> _roster = new(StringComparer.Ordinal);
    private ExpeditionMember[] _ordinaryTeam;
    private ulong _ordinaryCount;
    private ulong _deepCount;
    private int _buried;
    private int? _reachedDay;
    private int _incenseLeft;
    private DayRow _row = new();

    private Simulator(ContentPack pack, SimulationOptions options)
    {
        _pack = pack;
        _options = options;
        _descent = new GenSeed(SeedHash.H(options.Seed, SeedTag.Gen, 0)).Descent(0);
        _ordinaryLayer = pack.Layers.Single(l => l.Order == Player.OrdinaryLayerOrder);
        _deepLayer = pack.Layers.Single(l => l.Order == Player.DeepLayerOrder);
        _required = HiddenEnding.BuriedDeathsRequired(options.MaidenStories);
        if (_required == 0)
        {
            _reachedDay = 0;
        }

        foreach (var hero in pack.Heroes.OrderBy(h => h.Id.Value, StringComparer.Ordinal))
        {
            _roster.Add(hero.Id.Value, new ExpeditionMember(hero.Id, hero.Class, Array.Empty<ItemInstance>(), false));
        }

        _ordinaryTeam = _roster.Values.Take(Player.OrdinaryTeamSize).ToArray();
        var start = FirstDay.StartUtcSeconds;
        _board = new ExpeditionBoard(Enumerable.Range(0, Player.OrdinaryQueues).Select(_ => ExpeditionQueue.Create(start)), DeepSlot.Empty);
    }

    public static SimulationResult Run(ContentPack pack, SimulationOptions options)
    {
        if (options.Days < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "--days en az 1.");
        }

        if (options.MaidenStories < 0 || options.MaidenStories > HiddenEnding.Names)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "--maiden-stories 0-9.");
        }

        return new Simulator(pack, options).Run();
    }

    private SimulationResult Run()
    {
        var rows = new List<DayRow>();
        for (var d = 0; d < _options.Days; d++)
        {
            if (_options.StopWhenReached && _reachedDay.HasValue)
            {
                break;
            }

            var day = new GameDay(FirstDay.Number + d);
            _row = new DayRow { Day = d + 1 };
            _incenseLeft = _options.Incense ? Player.IncensePerDay : 0;
            var rng = Player.DayRandom(_options.Seed, d);

            // Kanon: kapıya her gün bir şablon kahraman gelir. Simülatör hepsini kabul eder (konak sınırı yok).
            var template = new HeroId("hero_" + (Player.TemplateHeroIdBase + d).ToString(System.Globalization.CultureInfo.InvariantCulture));
            _roster.Add(template.Value, new ExpeditionMember(template, (HeroClass)rng.NextInt(4), Array.Empty<ItemInstance>(), false));

            foreach (var offset in Player.Returns(_options.Profile, rng))
            {
                var now = day.StartUtcSeconds + offset * 60L;
                Tick(now);
                Return(now);
            }

            Tick(day.EndUtcSeconds);
            var unused = (long)ExpeditionQueue.DailyBudgetMinutes * _board.Queues.Count - _row.OrdinaryMinutes;
            _row.WaitingMinutes = Math.Max(0, unused - _row.OfflineWastedMinutes);
            _row.Tier = _blackening.Tier;
            rows.Add(_row);
        }

        return new SimulationResult(_options, rows, _required, _buried, _reachedDay);
    }

    /// <summary>
    /// Oyuncu yokken geçen zamanı işler (dönüş değil, çevrimdışı sınır baştan başlamaz). Aynı aralık Kuyu Kandili'nin
    /// 24 saatlik sınırıyla da işlenir; aradaki fark çevrimdışı sınır yüzünden boşa geçen dakikadır (aralıklar 24 saatten
    /// kısa olduğu için 24 saatlik sınır hiç bağlamaz).
    /// </summary>
    private void Tick(long now)
    {
        for (var i = 0; i < _board.Queues.Count; i++)
        {
            var queue = _board.Queues[i];
            var capped = queue.Advance(now, false);
            if (queue.Expedition != null)
            {
                var uncapped = queue.Advance(now, true);
                _row.OfflineWastedMinutes += uncapped.Expedition!.MinutesElapsed - capped.Expedition!.MinutesElapsed;
                Count(queue.Expedition, capped.Expedition, incense: false);
            }

            _board = _board.WithQueue(i, capped);
        }
    }

    /// <summary>Oyuncu döner: topla, göm, derin sefer başlat, sıradan kuyruğu doldur, tütsüyü kalan bütçeye harca.</summary>
    private void Return(long now)
    {
        _row.Returns++;
        for (var i = 0; i < _board.Queues.Count; i++)
        {
            _board = _board.WithQueue(i, _board.Queues[i].Visit(now, false));
            CollectOrdinary(i, now);
        }

        if (_board.Deep.IsFinished(now))
        {
            _board = _board.CollectDeep(now, out var deep);
            _row.LootDeep += deep.Expedition.Loot.Count;
            _row.EmbersDeep += deep.Expedition.Embers;
            foreach (var back in deep.ReturningTeam)
            {
                _roster[back.Hero.Value] = back;
            }

            if (deep.Died)
            {
                _row.Deaths++;
            }
        }

        BuryPendingDeaths();
        StartDeep(now);
        for (var i = 0; i < _board.Queues.Count; i++)
        {
            StartOrdinary(i, now);
            SpendIncense(i, now);
        }
    }

    /// <summary>
    /// Simülatörün kararı: her ölü gömülür (gizli son yolu). Kararın oyun tarafı F2-04'tedir; burada yalnızca
    /// Core'un parçaları birleştirilir: bekleyen ölü listeden çıkar, Karalık'a <c>BuryFallenHero</c> işlenir.
    /// </summary>
    private void BuryPendingDeaths()
    {
        if (!_board.HasPendingDeathDecision)
        {
            return;
        }

        foreach (var fallen in _board.PendingDeaths)
        {
            _blackening = _blackening.Apply(BlackeningOccurrence.BuryFallenHero(fallen.Id), out _);
            _roster.Remove(fallen.Id.Value);
            _buried++;
            _row.Buried++;
            if (!_reachedDay.HasValue && _buried >= _required)
            {
                _reachedDay = _row.Day;
            }
        }

        _board = new ExpeditionBoard(_board.Queues, _board.Deep, _board.Inventory, Array.Empty<FallenHero>());
    }

    /// <summary>Derin yuva boşsa, sıradan takımda olmayan ve boşta olan ilk kahramanla (kimlik sırasıyla) başlatır.</summary>
    private void StartDeep(long now)
    {
        if (_board.Deep.IsOccupied)
        {
            return;
        }

        var ordinary = new HashSet<string>(_ordinaryTeam.Select(m => m.Hero.Value), StringComparer.Ordinal);
        var hero = _roster.Values.FirstOrDefault(m => !ordinary.Contains(m.Hero.Value) && _board.WhereIs(m.Hero) == ExpeditionStartError.None);
        if (hero == null)
        {
            _row.DeepBlocked++;
            return;
        }

        var plan = new DeepExpeditionPlan(_pack, _deepLayer, new[] { hero }, Depth.Zero, _descent.Deep(_deepCount), EmberMultiplier);
        var result = _board.StartDeep(plan, now);
        if (!result.Accepted)
        {
            throw new InvalidOperationException($"Derin sefer reddedildi: {result.Error}");
        }

        _board = result.Board;
        _deepCount++;
        _row.DeepStarted++;
    }

    /// <summary>
    /// Kor çarpanı: sunucuyla aynı Core fonksiyonu (EmberGain). Simülatör Yeniden İniş ve Kat 3 seçimini
    /// oynamaz: örs ısısı 0, ret cezası yok.
    /// </summary>
    private static Fixed EmberMultiplier => EmberGain.Multiplier(anvilHeatLayers: 0, floor3RefusalActive: false);

    private void StartOrdinary(int index, long now)
    {
        if (_board.Queues[index].Expedition != null)
        {
            return;
        }

        var plan = new ExpeditionPlan(_pack, _ordinaryLayer, _ordinaryTeam, Player.OrdinaryDurationMinutes, Depth.Zero,
            _descent.Sefer(_ordinaryCount), EmberMultiplier);
        var result = _board.StartOrdinary(index, plan, now, false);
        if (!result.Accepted)
        {
            throw new InvalidOperationException($"Sıradan sefer reddedildi: {result.Error}");
        }

        _board = result.Board;
        _ordinaryCount++;
    }

    private void CollectOrdinary(int index, long now)
    {
        var expedition = _board.Queues[index].Expedition;
        if (expedition == null || !expedition.IsFinished)
        {
            return;
        }

        _board = _board.CollectOrdinary(index, now, false, out var finished);
        _ordinaryTeam = finished.ReturningTeam().ToArray();
        foreach (var back in _ordinaryTeam)
        {
            _roster[back.Hero.Value] = back;
        }
    }

    /// <summary>
    /// Tütsü açıksa günün kalan tütsüsünü kuyruğun kalan bütçesine harcar. Kısmi tütsüyü Core yalnızca kalan kadar
    /// tamamlar; tütsü seferi bitirirse oyuncu toplar, yenisini başlatır ve devam eder.
    /// </summary>
    private void SpendIncense(int index, long now)
    {
        while (_incenseLeft > 0)
        {
            var before = _board.Queues[index].Expedition;
            var result = _board.Queues[index].UseIncense(now, false);
            if (!result.Consumed)
            {
                return;
            }

            _incenseLeft--;
            _row.IncenseUsed++;
            _row.IncenseMinutes += result.MinutesCompleted;
            Count(before!, result.Queue.Expedition!, incense: true);
            _board = _board.WithQueue(index, result.Queue);
            if (result.Queue.Expedition!.IsFinished)
            {
                CollectOrdinary(index, now);
                StartOrdinary(index, now);
            }
        }
    }

    private void Count(ExpeditionState before, ExpeditionState after, bool incense)
    {
        if (!ReferenceEquals(before.Plan, after.Plan))
        {
            throw new InvalidOperationException("Sayım iki ayrı sefer arasında yapılamaz.");
        }

        // Kuyruğun bütçesi yalnızca seferin ilerlediği dakikayı sayar; aralıklar gün dönümünde bölündüğü için bu toplam
        // o günün bütçe kullanımıdır.
        _row.OrdinaryMinutes += after.MinutesElapsed - before.MinutesElapsed;
        var loot = after.Loot.Count - before.Loot.Count;
        var embers = after.Embers - before.Embers;
        if (incense)
        {
            _row.LootIncense += loot;
            _row.EmbersIncense += embers;
        }
        else
        {
            _row.LootTime += loot;
            _row.EmbersTime += embers;
        }
    }
}
