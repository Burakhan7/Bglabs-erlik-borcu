using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Lodge;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Domain.Game.Rules;

namespace ErlikBorcu.Domain.Game;

/// <summary>
/// Kapı eyleminin sonucu. <see cref="Hero"/>: konağa alınan kahraman (kabul ve değiştir); <see cref="Departed"/>: yerine
/// alınan, kadrodan ayrılan kahraman; <see cref="ConflictingHero"/>: çıkarılamayan kahraman (seferde, boss oturumunda ya
/// da karar bekliyor).
/// </summary>
public sealed record DoorOutcome(GameActionError Error, DoorHero? DoorHero = null, Hero? Hero = null, Guid? Departed = null,
    Guid? ConflictingHero = null)
{
    public bool Accepted => Error == GameActionError.None;
}

/// <summary>
/// Kapı, kadro alt sınırı ve günlük sayaçlar (F2-08). Kaynak tembel hesaptır, zamanlanmış iş değil: her süre işlemede
/// (<see cref="Sync"/>) son işlenen oyun gününden bugüne kadar işlenir, her toplamada (<see cref="Collect"/>) dönüş
/// sayılır. İkisi de aynı isteğin hesap kilidi altında çalışır; aynı gün ve aynı dönüş ikinci kez işlenmez.
/// <list type="bullet">
/// <item>Günlük kahraman: gün = Core'un <see cref="GameDay"/>'i (04:00 TR), seed <c>kol.Door(gün)</c>. Kapıda en fazla
/// bir günlük kahraman bekler; yeni gün bekleyeni yeni günün kahramanıyla değiştirir, kaçırılan günler birikmez.</item>
/// <item>Alt sınır kahramanı: kadro (yaralılar dahil; ölen, gömülen, eritilen ve ayrılan hariç) ve kapıda bekleyen alt
/// sınır kahramanları temel sayının (<see cref="ExpeditionCapacity.BaseRoster"/>) altındaysa her dönüşte bir tane; seed
/// <c>kol.Door(gün).Roster(dönüş_no)</c>.</item>
/// </list>
/// </summary>
public sealed partial class GameState
{
    /// <summary>Yer tutucu: yapılmış Konak Odası (odalar Yer'de yapılır; yapı F2-08'de yok).</summary>
    public const int LodgeRooms = 0;

    private readonly List<DoorHero> _doorHistory = new();

    public LodgeState? Lodge { get; private set; }

    /// <summary>Hesabın en son günlük sayaç satırı (bugünkü değilse bugün henüz işlenmedi).</summary>
    public DailyCounters? Counters { get; private set; }

    /// <summary>Kapıda bekleyen kahramanlar, geliş sırasıyla.</summary>
    public List<DoorHero> Door { get; private set; } = new();

    /// <summary>Kadro: yaşayan ve yaralı kahramanlar.</summary>
    public int RosterCount => Heroes.Count(h => h.InRoster);

    /// <summary>Temel sayı: bütün açık sıradan kuyruklar ve derin yuva aynı anda tam takımla (Core).</summary>
    public int BaseRoster => ExpeditionCapacity.BaseRoster(Math.Max(1, Queues.Count));

    /// <summary>Konaktaki kahraman yuvası (Core); kadro bunu dolduruyorsa kapıdaki kahraman ancak birinin yerine alınır.</summary>
    public int LodgeSlots => LodgeCapacity.Slots(Math.Max(1, Queues.Count), LodgeRooms);

    /// <summary>Bugünün günlük sayaçları (henüz yoksa boş satır açar).</summary>
    public DailyCounters CountersOn(GameDay day)
    {
        if (Counters is { } counters && counters.GameDay == day.Number)
        {
            return counters;
        }

        Counters = new DailyCounters(Account.Id, day.Number);
        _added.Add(Counters);
        return Counters;
    }

    public DoorOutcome AcceptDoorHero(ContentPack pack, Guid doorHeroId, DateTimeOffset now)
    {
        if (DoorHeroFor(pack, doorHeroId, now, out var door) is { } error)
        {
            return new DoorOutcome(error);
        }

        if (door!.Kind == DoorHeroKind.Intro)
        {
            return AcceptIntroHero(door, now);
        }

        if (IntroBlocks() is { } intro)
        {
            return new DoorOutcome(intro, door);
        }

        if (RosterCount >= LodgeSlots)
        {
            return new DoorOutcome(GameActionError.LodgeFull, door);
        }

        return new DoorOutcome(GameActionError.None, door, Admit(door, null, now));
    }

    /// <summary>
    /// Kadrodan birini çıkarıp yerine kapıdakini alır. Seferdeki (sıradan ya da derin, toplanana kadar), boss oturumundaki
    /// ve göm/erit kararı bekleyen kahraman çıkarılamaz. Çıkan kahraman ölmez: Karalık olayı yok, gömme ya da eritme sayılmaz;
    /// kuşandıkları envantere döner.
    /// </summary>
    public DoorOutcome ReplaceWithDoorHero(ContentPack pack, Guid doorHeroId, Guid heroId, DateTimeOffset now)
    {
        if (DoorHeroFor(pack, doorHeroId, now, out var door) is { } error)
        {
            return new DoorOutcome(error);
        }

        if (IntroBlocks() is { } intro)
        {
            return new DoorOutcome(intro, door);
        }

        var hero = Heroes.SingleOrDefault(h => h.Id == heroId);
        if (hero == null || hero.IsGone)
        {
            return new DoorOutcome(GameActionError.UnknownHero, door);
        }

        if (hero.AwaitsDeathDecision)
        {
            return new DoorOutcome(GameActionError.HeroAwaitingDeathDecision, door, ConflictingHero: hero.Id);
        }

        if (Busy(hero.Id) is { } busy)
        {
            return new DoorOutcome(busy, door, ConflictingHero: hero.Id);
        }

        foreach (var item in Items.Where(i => i.EquippedHeroId == hero.Id))
        {
            item.Equip(null);
        }

        HeroRules.Depart(hero);
        return new DoorOutcome(GameActionError.None, door, Admit(door!, hero.Id, now), hero.Id);
    }

    public DoorOutcome DeclineDoorHero(ContentPack pack, Guid doorHeroId, DateTimeOffset now)
    {
        if (DoorHeroFor(pack, doorHeroId, now, out var door) is { } error)
        {
            return new DoorOutcome(error);
        }

        if (IntroBlocks() is { } intro)
        {
            return new DoorOutcome(intro, door);
        }

        door!.Decline(now);
        Door.Remove(door);
        return new DoorOutcome(GameActionError.None, door);
    }

    /// <summary>
    /// Son işlenen oyun gününden bugüne kadar işler. Bugün işlendiyse (ya da sunucu saati geri gittiyse) bir şey yapmaz.
    /// Kaçırılan günler birikmez: bekleyen günlük kahraman yerini bugünkününe bırakır.
    /// </summary>
    private void ProcessDays(ContentPack pack, DateTimeOffset now)
    {
        var today = GameDay.FromUtcSeconds(now.ToUnixTimeSeconds());
        if (Generation!.IntroStep != IntroStep.Done)
        {
            // Giriş sürerken kapıyı yalnızca girişin kahramanı çalar. Gün işlenmiş sayılmaz: bugünün kahramanı giriş
            // bitince gelir.
            return;
        }

        var lodge = LodgeOf();
        if (lodge.LastProcessedGameDay is { } last && last >= today.Number)
        {
            return;
        }

        foreach (var waiting in Door.Where(d => d.Kind == DoorHeroKind.Daily).ToList())
        {
            waiting.Supersede(now);
            Door.Remove(waiting);
        }

        if (Arrive(pack, DoorHeroKind.Daily, today, null, Account.Kol.Door(today.SeedValue).CreateRandom(), now))
        {
            CountersOn(today).RecordDailyHero();
        }

        lodge.Processed(today.Number);
    }

    /// <summary>
    /// Ata Yurdu dönüşü (toplanan sefer): dönüş sayılır; kadro temel sayının altındaysa kapıya bir kahraman gelir.
    /// Girişten sonraki ilk dönüşte (F3-04) temel kadronun kalanı birden gelir: kadro ve kapıda bekleyenler temel sayıya
    /// varana kadar, aynı yapraktan sırayla (seed <c>kol.Door(gün).Roster(dönüş_no)</c>, tek RNG akışı).
    /// </summary>
    private void ReturnToYard(ContentPack pack, DateTimeOffset now)
    {
        var number = LodgeOf().NextReturn();
        var catchUp = Generation!.IntroReturnsAtDone is { } done && number == done + 1;
        var day = GameDay.FromUtcSeconds(now.ToUnixTimeSeconds());
        var rng = Account.Kol.Door(day.SeedValue).Roster(unchecked((ulong)number)).CreateRandom();
        var order = 0;
        do
        {
            var waiting = Door.Count(d => d.Kind == DoorHeroKind.Floor);
            if (!ExpeditionCapacity.FloorHeroDue(RosterCount, waiting, Math.Max(1, Queues.Count)) ||
                !Arrive(pack, DoorHeroKind.Floor, day, number, rng, now, order++))
            {
                return;
            }
        }
        while (catchUp);
    }

    /// <summary>Kapıya bir şablon kahraman gelir; içerikte şablon satırı yoksa kimse gelmez (false).</summary>
    private bool Arrive(ContentPack pack, DoorHeroKind kind, GameDay day, long? returnNumber, XorShift128Plus rng, DateTimeOffset now,
        int returnOrder = 0)
    {
        if (!TemplateHeroes.Available(pack))
        {
            return false;
        }

        var hero = TemplateHeroes.Generate(pack, rng);
        var door = new DoorHero(Account.Id, Generation!.Id, kind, day.Number, returnNumber, LodgeOf().NextDoorHero(), hero, now, returnOrder);
        Door.Add(door);
        _doorHistory.Add(door);
        _added.Add(door);
        return true;
    }

    private Hero Admit(DoorHero door, Guid? replaced, DateTimeOffset now)
    {
        var hero = new Hero(Guid.NewGuid(), Account.Id, Generation!.Id, door.ContentId, door.Name, door.Class, door.Kind == DoorHeroKind.Intro, now);
        Heroes.Add(hero);
        _added.Add(hero);
        door.Accept(hero.Id, replaced, now);
        Door.Remove(door);
        return hero;
    }

    /// <summary>Önce süreyi işler (gün dönmüş olabilir), sonra kapıdaki kahramanı bulur.</summary>
    private GameActionError? DoorHeroFor(ContentPack pack, Guid doorHeroId, DateTimeOffset now, out DoorHero? door)
    {
        door = null;
        if (!IsStarted)
        {
            return GameActionError.NotStarted;
        }

        Sync(pack, now);
        door = _doorHistory.SingleOrDefault(d => d.Id == doorHeroId);
        if (door == null)
        {
            return GameActionError.UnknownDoorHero;
        }

        return door.IsWaiting ? null : GameActionError.DoorHeroNotWaiting;
    }

    private LodgeState LodgeOf()
    {
        if (Lodge == null)
        {
            Lodge = new LodgeState(Account.Id);
            _added.Add(Lodge);
        }

        return Lodge;
    }

    private void LoadDoor(GameRecords records)
    {
        Lodge = records.Lodge;
        Counters = records.Counters;
        _doorHistory.AddRange(records.Door.OrderBy(d => d.Number));
        Door = _doorHistory.Where(d => d.IsWaiting).ToList();
    }
}
