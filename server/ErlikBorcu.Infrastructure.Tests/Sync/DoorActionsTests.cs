using ContentPack = ErlikBorcu.Core.Content.ContentPack;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Core.Lodge;
using ErlikBorcu.Domain.Accounts;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;
using ErlikBorcu.Domain.Seeds;

namespace ErlikBorcu.Infrastructure.Tests.Sync;

/// <summary>
/// Kapı, kadro alt sınırı ve günlük sayaçlar (F2-08; veritabanısız, sahte saat). İçerik sunucunun paketidir (content.json):
/// determinizm paketinde şablon satırı yoktur. Uç noktalar, satır kilidi ve eşzamanlı sync Api.Tests › DoorApiTests'te.
/// </summary>
public class DoorActionsTests
{
    /// <summary>Sunucunun ve istemcinin içerik paketi (şablon kahraman satırıyla).</summary>
    public static readonly ContentPack Pack = ContentPack.Load(File.ReadAllText(Path.Combine(RepoRoot(), "client", "Assets", "Resources", "Content", "content.json")));

    private static readonly GameDay Day = new(30_000);

    /// <summary>Gün dönümü: 01:00 UTC (04:00 TR).</summary>
    private static readonly DateTimeOffset Rollover = DateTimeOffset.FromUnixTimeSeconds(Day.StartUtcSeconds);

    private static readonly DateTimeOffset T0 = Rollover.AddMinutes(10);

    private static string Layer => Pack.Layers.OrderBy(l => l.Order).First().Id.Value;

    private static GameState NewGame(DateTimeOffset at, ulong kol = 77, Guid? account = null)
    {
        var state = new GameState(new Account(account ?? Guid.NewGuid(), at, RootSeeds.KolFromStored(kol)), new GameRecords());
        state.Sync(Pack, at, SyncScenario.Heir);
        return state;
    }

    private static IEnumerable<DoorHero> Daily(GameState s) => s.Door.Where(d => d.Kind == DoorHeroKind.Daily);

    private static IEnumerable<DoorHero> Floor(GameState s) => s.Door.Where(d => d.Kind == DoorHeroKind.Floor);

    /// <summary>Kısa bir sıradan sefer ve dönüşü (Ata Yurdu dönüşü); dönüş anı.</summary>
    private static DateTimeOffset Return(GameState s, DateTimeOffset at, Guid? hero = null)
    {
        var team = new[] { hero ?? s.Heroes.First(h => h.InRoster).Id };
        var started = s.StartOrdinary(Pack, 0, team, Layer, GameState.MinOrdinaryMinutes, at);
        Assert.True(started.Accepted, started.Error.ToString());
        var back = at.AddMinutes(GameState.MinOrdinaryMinutes);
        Assert.True(s.Collect(Pack, CollectKind.Ordinary, 0, back).Accepted);
        return back;
    }

    /// <summary>Kadroyu alt sınır kahramanlarını kabul ederek temel sayıya getirir; son dönüş anı.</summary>
    private static DateTimeOffset FillToBase(GameState s, DateTimeOffset at)
    {
        while (s.RosterCount < s.BaseRoster)
        {
            at = Return(s, at);
            var floor = Assert.Single(Floor(s));
            Assert.True(s.AcceptDoorHero(Pack, floor.Id, at).Accepted);
        }

        return at;
    }

    // ---- Günlük şablon kahraman ----

    [Fact]
    public void FirstSync_BringsTodaysHero_FromTheDoorSeed()
    {
        var s = NewGame(T0, kol: 5);
        var hero = Assert.Single(s.Door);
        Assert.Equal(DoorHeroKind.Daily, hero.Kind);
        Assert.Equal(Day.Number, hero.GameDay);

        var expected = TemplateHeroes.Generate(Pack, RootSeeds.KolFromStored(5).Door(Day.SeedValue).CreateRandom());
        Assert.Equal((expected.Name, expected.Profession, expected.Wish, expected.Class), (hero.Name, hero.Profession, hero.Wish, hero.Class));
        Assert.Equal(1, s.CountersOn(Day).DailyHero);
        Assert.DoesNotContain(s.Heroes, h => h.Name == hero.Name && h.ContentId.StartsWith(hero.TemplateId + "_", StringComparison.Ordinal));
    }

    [Fact]
    public void DayBoundary_0059StaysOnYesterday_0100BringsANewHero()
    {
        var s = NewGame(Rollover.AddMinutes(-1), kol: 9); // 00:59 UTC = 03:59 TR: dünün kahramanı
        var yesterday = Assert.Single(s.Door);
        Assert.Equal(Day.Number - 1, yesterday.GameDay);

        s.Sync(Pack, Rollover.AddSeconds(-1));
        Assert.Same(yesterday, Assert.Single(s.Door));

        s.Sync(Pack, Rollover); // 01:00 UTC = 04:00 TR
        var today = Assert.Single(s.Door);
        Assert.Equal(Day.Number, today.GameDay);
        Assert.NotEqual(yesterday.Id, today.Id);
        Assert.Equal(DoorHeroStatus.Superseded, yesterday.Status);
        Assert.Equal(Day.Number, s.Lodge!.LastProcessedGameDay);
    }

    [Fact]
    public void TwoSyncsOnTheSameDay_GiveOneHero()
    {
        var s = NewGame(T0);
        var hero = Assert.Single(s.Door);
        s.Sync(Pack, T0.AddHours(5));
        s.Sync(Pack, Rollover.AddDays(1).AddSeconds(-1));
        Assert.Same(hero, Assert.Single(s.Door));
        Assert.Single(s.Added.OfType<DoorHero>());
        Assert.Equal(1, s.CountersOn(Day).DailyHero);
    }

    [Fact]
    public void ThreeDayGap_LeavesOneHeroAtTheDoor_TodaysHero()
    {
        var s = NewGame(T0);
        var first = Assert.Single(s.Door);
        s.Sync(Pack, T0.AddDays(3));
        var hero = Assert.Single(s.Door);
        Assert.Equal(Day.Number + 3, hero.GameDay);
        Assert.Equal(DoorHeroStatus.Superseded, first.Status);
        // Kaçırılan günler işlenmez: yalnızca ilk gün ve bugün.
        Assert.Equal(new[] { Day.Number, Day.Number + 3 }, s.Added.OfType<DoorHero>().Select(d => d.GameDay).ToArray());
    }

    [Fact]
    public void SameDay_GivesTheSameHero_OnAReinstall()
    {
        // Yeniden kurulum: aynı hesap (aynı kol_seed) başka bir durumdan aynı günü işler.
        var a = NewGame(T0, kol: 42);
        var b = NewGame(T0.AddHours(12), kol: 42);
        var x = Assert.Single(a.Door);
        var y = Assert.Single(b.Door);
        Assert.Equal((x.Name, x.Profession, x.Wish, x.Class, x.GameDay), (y.Name, y.Profession, y.Wish, y.Class, y.GameDay));
        Assert.NotEqual(x.Id, y.Id); // opak kimlik seed'den gelmez
    }

    [Fact]
    public void ClockGoingBack_ProcessesNothing()
    {
        var s = NewGame(T0.AddDays(1));
        var hero = Assert.Single(s.Door);
        s.Sync(Pack, T0);
        Assert.Same(hero, Assert.Single(s.Door));
        Assert.Equal(Day.Number + 1, s.Lodge!.LastProcessedGameDay);
    }

    // ---- Kapı eylemleri ----

    [Fact]
    public void Accept_TakesTheHeroIntoTheRoster_WithAUniqueCoreId()
    {
        var s = NewGame(T0);
        var first = Assert.Single(s.Door);
        var accepted = s.AcceptDoorHero(Pack, first.Id, T0);
        Assert.True(accepted.Accepted);
        Assert.Empty(s.Door);
        Assert.Equal(DoorHeroStatus.Accepted, first.Status);
        Assert.Equal(accepted.Hero!.Id, first.HeroId);
        Assert.Equal(4, s.RosterCount);

        s.Sync(Pack, T0.AddDays(1));
        var second = Assert.Single(s.Door);
        Assert.True(s.AcceptDoorHero(Pack, second.Id, T0.AddDays(1)).Accepted);

        // Aynı şablondan iki kahraman aynı takımda: Core kimlikleri ayrıdır.
        var ids = s.Heroes.Where(h => !h.IsStory).Select(h => h.ContentId).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
        var team = s.Heroes.Where(h => h.ContentId.StartsWith(first.TemplateId, StringComparison.Ordinal)).Select(h => h.Id).ToArray();
        Assert.Equal(3, team.Length);
        Assert.True(s.StartOrdinary(Pack, 0, team, Layer, 60, T0.AddDays(1)).Accepted);
    }

    [Fact]
    public void Accept_Twice_IsNotWaiting_AndUnknownIsUnknown()
    {
        var s = NewGame(T0);
        var hero = Assert.Single(s.Door);
        Assert.True(s.AcceptDoorHero(Pack, hero.Id, T0).Accepted);
        Assert.Equal(GameActionError.DoorHeroNotWaiting, s.AcceptDoorHero(Pack, hero.Id, T0).Error);
        Assert.Equal(GameActionError.DoorHeroNotWaiting, s.DeclineDoorHero(Pack, hero.Id, T0).Error);
        Assert.Equal(GameActionError.UnknownDoorHero, s.AcceptDoorHero(Pack, Guid.NewGuid(), T0).Error);
    }

    [Fact]
    public void YesterdaysHero_CannotBeAcceptedAfterTheRollover()
    {
        var s = NewGame(T0);
        var yesterday = Assert.Single(s.Door);
        Assert.Equal(GameActionError.DoorHeroNotWaiting, s.AcceptDoorHero(Pack, yesterday.Id, T0.AddDays(1)).Error);
        Assert.Equal(Day.Number + 1, Assert.Single(s.Door).GameDay);
    }

    [Fact]
    public void Decline_SendsTheHeroAway()
    {
        var s = NewGame(T0);
        var hero = Assert.Single(s.Door);
        Assert.True(s.DeclineDoorHero(Pack, hero.Id, T0).Accepted);
        Assert.Empty(s.Door);
        Assert.Equal(DoorHeroStatus.Declined, hero.Status);
        Assert.Equal(3, s.RosterCount);
        // Aynı gün yenisi gelmez.
        s.Sync(Pack, T0.AddHours(3));
        Assert.Empty(s.Door);
    }

    [Fact]
    public void FullLodge_RejectsAccept_ReplaceStillWorks()
    {
        var s = NewGame(T0);
        var at = FillToBase(s, T0);
        Assert.True(s.DeclineDoorHero(Pack, Assert.Single(Daily(s)).Id, at).Accepted);
        for (var day = 1; s.RosterCount < s.LodgeSlots; day++)
        {
            at = Rollover.AddDays(day).AddMinutes(5);
            s.Sync(Pack, at);
            Assert.True(s.AcceptDoorHero(Pack, Assert.Single(Daily(s)).Id, at).Accepted);
        }

        Assert.Equal(LodgeCapacity.Slots(1, 0), s.RosterCount);
        at = at.AddDays(1);
        s.Sync(Pack, at);
        var waiting = Assert.Single(Daily(s));
        Assert.Equal(GameActionError.LodgeFull, s.AcceptDoorHero(Pack, waiting.Id, at).Error);
        Assert.True(waiting.IsWaiting);

        var leaving = s.Heroes.First(h => h.InRoster);
        var replaced = s.ReplaceWithDoorHero(Pack, waiting.Id, leaving.Id, at);
        Assert.True(replaced.Accepted, replaced.Error.ToString());
        Assert.Equal(leaving.Id, replaced.Departed);
        Assert.Equal(LodgeCapacity.Slots(1, 0), s.RosterCount);
    }

    [Fact]
    public void Replace_RemovesTheHero_WithoutDeathOrKaralik()
    {
        var s = NewGame(T0);
        var door = Assert.Single(s.Door);
        var leaving = s.Heroes[0];
        var item = new InventoryItem(Guid.NewGuid(), s.Account.Id, s.Generation!.Id, TestWorld.NewItem(42), T0);
        s.Items.Add(item);
        item.Equip(leaving.Id);
        var karalik = s.Karalik!.Value;
        var changes = s.Karalik.RecordedChanges;

        var outcome = s.ReplaceWithDoorHero(Pack, door.Id, leaving.Id, T0);
        Assert.True(outcome.Accepted, outcome.Error.ToString());
        Assert.Equal(HeroStatus.Departed, leaving.Status);
        Assert.True(leaving.IsGone);
        Assert.Equal(door.Id, outcome.DoorHero!.Id);
        Assert.Equal(leaving.Id, door.ReplacedHeroId);
        Assert.Null(item.EquippedHeroId);
        Assert.Equal(3, s.RosterCount);
        // Ölüm değildir: Karalık olayı, mezar, gömme ya da eritme sayımı yok.
        Assert.Equal(karalik, s.Karalik.Value);
        Assert.Equal(changes, s.Karalik.RecordedChanges);
        Assert.Empty(s.Added.OfType<GraveyardEntry>());
        Assert.Empty(s.Added.OfType<KaralikLogEntry>());
        Assert.Equal((0, 0), (s.Stats!.HeroesBuried, s.Stats.HeroesMelted));
        Assert.Equal(GameActionError.UnknownHero, s.StartOrdinary(Pack, 0, new[] { leaving.Id }, Layer, 60, T0).Error);
    }

    [Fact]
    public void Replace_RejectsLockedHeroes()
    {
        var s = NewGame(T0);
        var door = Assert.Single(s.Door);
        var ordinary = s.Heroes[0];
        var deep = s.Heroes[1];
        Assert.True(s.StartOrdinary(Pack, 0, new[] { ordinary.Id }, Layer, 60, T0).Accepted);
        Assert.True(s.StartDeep(Pack, new[] { deep.Id }, Layer, DeepTelling.Truth, T0).Accepted);

        var onOrdinary = s.ReplaceWithDoorHero(Pack, door.Id, ordinary.Id, T0);
        Assert.Equal(GameActionError.HeroOnOrdinaryExpedition, onOrdinary.Error);
        Assert.Equal(ordinary.Id, onOrdinary.ConflictingHero);
        Assert.Equal(GameActionError.HeroOnDeepExpedition, s.ReplaceWithDoorHero(Pack, door.Id, deep.Id, T0).Error);
        Assert.Equal(GameActionError.UnknownHero, s.ReplaceWithDoorHero(Pack, door.Id, Guid.NewGuid(), T0).Error);
        Assert.True(door.IsWaiting);
        Assert.All(new[] { ordinary, deep }, h => Assert.NotEqual(HeroStatus.Departed, h.Status));
    }

    [Fact]
    public void Replace_RejectsAHeroAwaitingTheDeathDecision()
    {
        var (s, fallen, at) = DeepDeath(fillToBase: false);
        var door = s.Door.First();
        var outcome = s.ReplaceWithDoorHero(Pack, door.Id, fallen.Id, at);
        Assert.Equal(GameActionError.HeroAwaitingDeathDecision, outcome.Error);
        Assert.Equal(HeroStatus.Fallen, fallen.Status);
    }

    // ---- Kadro alt sınırı ----

    [Fact]
    public void BaseRoster_IsOneQueuePlusTheDeepSlot_TimesTheTeamLimit()
    {
        var s = NewGame(T0);
        Assert.Equal(8, s.BaseRoster);
        Assert.Equal((1 + ExpeditionCapacity.DeepSlots) * GameState.MaxTeamSize, s.BaseRoster);
        Assert.Equal(10, s.LodgeSlots);
    }

    [Fact]
    public void BelowBase_EachReturnBringsOneFloorHero_UntilBase()
    {
        var s = NewGame(T0);
        Assert.Equal(3, s.RosterCount);
        Assert.Empty(Floor(s));

        // Sync dönüş değildir.
        s.Sync(Pack, T0.AddMinutes(5));
        Assert.Empty(Floor(s));

        // Bekleyen alt sınır kahramanları da sayılır: 3 kadro + 5 kapıda = 8, fazlası gelmez.
        var at = T0.AddMinutes(5);
        for (var i = 1; i <= 7; i++)
        {
            at = Return(s, at);
            Assert.Equal(Math.Min(i, 5), Floor(s).Count());
        }

        var floor = Floor(s).ToArray();
        Assert.Equal(floor.Length, floor.Select(f => f.ReturnNumber).Distinct().Count());
        Assert.Equal(new long?[] { 1, 2, 3, 4, 5 }, floor.Select(f => f.ReturnNumber).ToArray());

        // Seed dönüş numarasıyla ayrışır: kol.Door(gün).Roster(dönüş).
        var expected = TemplateHeroes.Generate(Pack, RootSeeds.KolFromStored(77).Door(Day.SeedValue).Roster(1).CreateRandom());
        Assert.Equal((expected.Name, expected.Profession, expected.Wish), (floor[0].Name, floor[0].Profession, floor[0].Wish));

        // Geri çevrilen alt sınır kahramanının yerine bir sonraki dönüşte yenisi gelir.
        Assert.True(s.DeclineDoorHero(Pack, floor[0].Id, at).Accepted);
        at = Return(s, at);
        Assert.Equal(5, Floor(s).Count());
    }

    [Fact]
    public void AtBase_NoFloorHeroComes()
    {
        var s = NewGame(T0);
        var at = FillToBase(s, T0);
        Assert.Equal(s.BaseRoster, s.RosterCount);
        for (var i = 0; i < 3; i++)
        {
            at = Return(s, at);
            Assert.Empty(Floor(s));
        }
    }

    [Fact]
    public void WoundedHeroes_CountInTheRoster()
    {
        var s = NewGame(T0);
        FillToBase(s, T0);
        var hero = s.Heroes.First(h => h.InRoster);
        Domain.Game.Rules.HeroRules.Wound(hero);
        Assert.Equal(s.BaseRoster, s.RosterCount);
    }

    [Fact]
    public void DeepDeath_BringsAFloorHero_OnTheFirstReturn()
    {
        var (s, fallen, at) = DeepDeath(fillToBase: true);
        Assert.Equal(HeroStatus.Fallen, fallen.Status);
        Assert.Equal(s.BaseRoster - 1, s.RosterCount);
        var floor = Assert.Single(Floor(s));
        Assert.Equal(at, floor.ArrivedAt);

        // Kapıdaki alt sınır kahramanı sayıldığı için bir sonraki dönüşte ikincisi gelmez.
        Assert.True(s.DecideDeath(Pack, fallen.Id, DeathDecision.Bury, at).Accepted);
        Return(s, at);
        Assert.Single(Floor(s));
    }

    /// <summary>Derin seferde kahramanı ölen ilk kol_seed: toplanmış, karar bekleyen hal ve dönüş anı.</summary>
    private static (GameState State, Hero Fallen, DateTimeOffset At) DeepDeath(bool fillToBase)
    {
        for (ulong kol = 1; kol < 3000; kol++)
        {
            var s = NewGame(T0, kol);
            var at = fillToBase ? FillToBase(s, T0) : T0;
            var hero = s.Heroes.First(h => h.InRoster);
            Assert.True(s.StartDeep(Pack, new[] { hero.Id }, Layer, DeepTelling.Truth, at).Accepted);
            var back = at.AddMinutes(DeepRules.DurationMinutes);
            var collected = s.Collect(Pack, CollectKind.Deep, null, back);
            Assert.True(collected.Accepted);
            if (collected.Fallen is { } id)
            {
                return (s, s.Heroes.Single(h => h.Id == id), back);
            }
        }

        throw new InvalidOperationException("Ölen derin sefer bulunamadı.");
    }

    // ---- Günlük sayaçlar ----

    [Fact]
    public void DailyCounters_ResetAtTheRollover_AndHoldTheF8Limits()
    {
        var s = NewGame(T0);
        var today = s.CountersOn(Day);
        Assert.Equal(DailyLimits.Ads, today.AdsLeft);
        for (var i = 0; i < DailyLimits.Ads; i++)
        {
            Assert.True(today.TryRecordAd());
        }

        Assert.False(today.TryRecordAd());
        Assert.True(today.TryRecordLampIncense());
        Assert.False(today.TryRecordLampIncense());

        // 00:59:59 UTC hâlâ bugün; 01:00 UTC yeni gün ve yeni satır.
        var late = GameDay.FromUtcSeconds(Rollover.AddDays(1).AddSeconds(-1).ToUnixTimeSeconds());
        Assert.Same(today, s.CountersOn(late));
        s.Sync(Pack, Rollover.AddDays(1));
        var tomorrow = s.CountersOn(Day.Next);
        Assert.NotSame(today, tomorrow);
        Assert.Equal((1, 0, 0), (tomorrow.DailyHero, tomorrow.Ads, tomorrow.LampIncense));
        Assert.Equal(DailyLimits.Ads, tomorrow.AdsLeft);
    }

    [Fact]
    public void DeterminismPack_WithoutTemplates_BringsNobody()
    {
        var s = new GameState(new Account(Guid.NewGuid(), T0, RootSeeds.KolFromStored(1)), new GameRecords());
        s.Sync(SyncScenario.Pack, T0, SyncScenario.Heir);
        Assert.Empty(s.Door);
        Assert.Equal(Day.Number, s.Lodge!.LastProcessedGameDay);
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ErlikBorcu.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Depo kökü bulunamadı.");
    }
}
