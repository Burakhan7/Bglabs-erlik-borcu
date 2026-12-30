using System.Reflection;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;
using ErlikBorcu.Domain.Game.Rules;
using ErlikBorcu.Domain.Seeds;

namespace ErlikBorcu.Infrastructure.Tests.Sync;

/// <summary>
/// /sync'in oyun kısmı (veritabanısız, sahte saat): çevrimdışı sınır, gün dönümü, bölünme kuralı ve karar kilidi.
/// Uç nokta ve eşzamanlılık Api.Tests › SyncApiTests'te.
/// </summary>
public class GameStateSyncTests
{
    private static readonly DateTimeOffset T0 = SyncScenario.DayStart.AddMinutes(10);

    [Fact]
    public void Scenario_ExpeditionOutlastsEveryWindow()
    {
        // Testler 30 saatlik pencereler kullanır: sefer yenilgiyle erken bitmemeli.
        var s = SyncScenario.Start(T0);
        Assert.False(s.Expedition.EndsInDefeat);
        Assert.Equal(3000, s.Expedition.EffectiveMinutes);
    }

    [Fact]
    public void OfflineCap_Is12Hours()
    {
        var s = SyncScenario.Start(T0);

        Assert.Equal(12 * 60, s.SyncAfter(20 * 60));
        Assert.Equal(12 * 60, s.Expedition.MinutesElapsed);
    }

    [Fact]
    public void OfflineCap_Is24HoursWithWellLamp()
    {
        var s = SyncScenario.Start(T0, wellLamp: true);

        Assert.Equal(24 * 60, s.SyncAfter(30 * 60));
        Assert.Equal(24 * 60, s.Expedition.MinutesElapsed);
    }

    [Fact]
    public void WithinTheCap_EveryMinuteIsProcessed()
    {
        var s = SyncScenario.Start(T0);

        Assert.Equal(12 * 60, s.SyncAfter(12 * 60));
        Assert.Equal(11 * 60, s.SyncAfter(11 * 60));
        Assert.Equal(23 * 60, s.Expedition.MinutesElapsed);
    }

    [Fact]
    public void OfflineCap_RestartsAtEverySync()
    {
        // Her sync bir dönüştür: 12 saatlik pencere yeniden başlar (kanon: sınır son girişten sayılır).
        var s = SyncScenario.Start(T0);
        s.SyncAfter(20 * 60);
        Assert.Equal(12 * 60, s.SyncAfter(20 * 60));
        Assert.Equal(24 * 60, s.Expedition.MinutesElapsed);
    }

    [Fact]
    public void DayRollover_At0100Utc_ResetsTheBudget()
    {
        var start = SyncScenario.DayStart.AddHours(-2); // 23:00 UTC, önceki oyun günü
        var s = SyncScenario.Start(start);
        var before = s.Queue.GameDay;

        s.SyncAt(SyncScenario.DayStart.AddMinutes(-1)); // 00:59 UTC
        Assert.Equal(before, s.Queue.GameDay);
        Assert.Equal(119, s.Queue.UsedMinutes);

        s.SyncAt(SyncScenario.DayStart.AddMinutes(1)); // 01:01 UTC
        Assert.Equal(before + 1, s.Queue.GameDay);
        Assert.Equal(1, s.Queue.UsedMinutes);
        Assert.Equal(121, s.Expedition.MinutesElapsed);
    }

    [Fact]
    public void DayRollover_InsideOneSync_SplitsTheBudgetThere()
    {
        var start = SyncScenario.DayStart.AddHours(-3);
        var s = SyncScenario.Start(start);

        Assert.Equal(5 * 60, s.SyncAt(SyncScenario.DayStart.AddHours(2)));
        // Önceki günün 3 saati o günün bütçesinden düştü; yeni gün yalnızca 01:00'dan sonrasını sayar.
        Assert.Equal(new GameDay(20_454).Number, s.Queue.GameDay);
        Assert.Equal(2 * 60, s.Queue.UsedMinutes);
    }

    public static IEnumerable<object[]> Splits() => new[]
    {
        new object[] { new[] { 600 } },
        new object[] { new[] { 1, 599 } },
        new object[] { Enumerable.Repeat(60, 10).ToArray() },
        new object[] { new[] { 7, 13, 29, 101, 450 } },
        new object[] { Enumerable.Repeat(1, 600).ToArray() },
    };

    [Theory]
    [MemberData(nameof(Splits))]
    public void SplitRule_SameTotalTime_SameResult(int[] steps)
    {
        Assert.Equal(600, steps.Sum());
        var whole = SyncScenario.Start(T0);
        whole.SyncAfter(600);

        var split = SyncScenario.Start(T0);
        foreach (var step in steps)
        {
            split.SyncAfter(step);
        }

        Assert.Equal(whole.Snapshot(), split.Snapshot());
        Assert.NotEmpty(whole.Expedition.Loot);
    }

    [Fact]
    public void SplitRule_HoldsAcrossTheDayRollover()
    {
        var start = SyncScenario.DayStart.AddHours(-5);
        var whole = SyncScenario.Start(start);
        whole.SyncAfter(11 * 60);

        var split = SyncScenario.Start(start);
        var random = new Random(1234);
        var left = 11 * 60;
        while (left > 0)
        {
            var step = Math.Min(left, random.Next(1, 90));
            split.SyncAfter(step);
            left -= step;
        }

        Assert.Equal(whole.Snapshot(), split.Snapshot());
    }

    [Fact]
    public void SplitRule_HoldsThroughTheEndOfTheExpedition()
    {
        var whole = SyncScenario.Start(T0, duration: 500);
        whole.SyncAfter(700);

        var split = SyncScenario.Start(T0, duration: 500);
        for (var i = 0; i < 7; i++)
        {
            split.SyncAfter(100);
        }

        Assert.True(whole.Expedition.IsFinished);
        Assert.Equal(whole.Snapshot(), split.Snapshot());
    }

    [Fact]
    public void DifferentKolSeed_DifferentLoot()
    {
        var a = SyncScenario.Start(T0, kol: 1);
        var b = SyncScenario.Start(T0, kol: 2);
        a.SyncAfter(600);
        b.SyncAfter(600);

        Assert.NotEqual(a.Snapshot(), b.Snapshot());
    }

    [Fact]
    public void ServerClockGoingBack_ProcessesNothing()
    {
        var s = SyncScenario.Start(T0);
        s.SyncAfter(60);
        var before = s.Snapshot();

        Assert.Equal(0, s.SyncAt(T0.AddMinutes(30)));
        Assert.Equal(before, s.Snapshot());
    }

    [Fact]
    public void PendingDeathDecision_TimeIsStillProcessed()
    {
        var s = SyncScenario.Start(T0);
        var fallen = new ErlikBorcu.Domain.Game.Hero(Guid.NewGuid(), s.State.Account.Id, s.State.Generation!.Id, "hero_0009", "Düşen",
            ErlikBorcu.Core.Content.HeroClass.Wolf, isStory: false, T0);
        HeroRules.Fall(fallen);
        s.State.Heroes.Add(fallen);

        Assert.True(s.State.HasPendingDeathDecision);
        Assert.Equal(120, s.SyncAfter(120));
        Assert.Equal(120, s.Expedition.MinutesElapsed);
    }

    [Fact]
    public void FirstSync_OpensGenerationAndFirstQueue()
    {
        var s = SyncScenario.Start(T0);

        Assert.Equal(1, s.State.Generation!.Number);
        Assert.Equal(GameState.DefaultHeirName, s.State.Generation.HeirName);
        Assert.Single(s.State.Queues);
        Assert.Equal(1, s.State.Generation.ExpeditionsStarted);
        Assert.Equal(0, s.Expedition.Number);
    }

    [Fact]
    public void QueueRestore_MatchesCore()
    {
        // CoreState kuyruğu yansımayla kurar: Core'un kendi ilerlettiği kuyrukla aynı davranmalı.
        var s = SyncScenario.Start(T0);
        var plan = CoreState.Plan(SyncScenario.Pack, s.State.Account.Kol, 1, s.Expedition);
        var now = T0.ToUnixTimeSeconds();
        var core = ExpeditionQueue.Create(now).Start(plan, now, false);
        foreach (var minutes in new[] { 45, 300, 900, 61 })
        {
            now += minutes * 60L;
            core = core.Visit(now, false);
            s.SyncAt(DateTimeOffset.FromUnixTimeSeconds(now));

            var restored = CoreState.Queue(s.Queue, CoreState.State(SyncScenario.Pack, s.State.Account.Kol, 1, s.Expedition));
            Assert.Equal(core.LastTickMinute, restored.LastTickMinute);
            Assert.Equal(core.LastVisitMinute, restored.LastVisitMinute);
            Assert.Equal(core.Budget.Day, restored.Budget.Day);
            Assert.Equal(core.Budget.Used, restored.Budget.Used);
            Assert.Equal(core.Expedition!.MinutesElapsed, restored.Expedition!.MinutesElapsed);
            Assert.Equal(core.Expedition.Kills, restored.Expedition.Kills);
            Assert.Equal(core.Expedition.Embers, restored.Expedition.Embers);
            Assert.Equal(core.Expedition.Loot.Select(ItemSnapshot.From), restored.Expedition.Loot.Select(ItemSnapshot.From), new SnapshotComparer());
        }
    }

    [Fact]
    public void QueueRestore_CoreConstructorStillExists()
    {
        var ctor = typeof(ExpeditionQueue).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(c => string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)));
        Assert.Contains("ExpeditionState,DailyCounter,Int64,Int64", ctor);
    }

    [Fact]
    public void KolSeed_IsNewForEveryAccount_AndNotPublic()
    {
        var a = new ErlikBorcu.Domain.Accounts.Account(Guid.NewGuid(), T0);
        var b = new ErlikBorcu.Domain.Accounts.Account(Guid.NewGuid(), T0);
        Assert.NotEqual(RootSeeds.ToStored(a.Kol), RootSeeds.ToStored(b.Kol));

        var property = typeof(ErlikBorcu.Domain.Accounts.Account).GetProperty("KolSeedStored", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(property);
        Assert.DoesNotContain(typeof(ErlikBorcu.Domain.Accounts.Account).GetProperties(), p => p.Name.Contains("Kol", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class SnapshotComparer : IEqualityComparer<ItemSnapshot>
    {
        public bool Equals(ItemSnapshot? x, ItemSnapshot? y) =>
            System.Text.Json.JsonSerializer.Serialize(x) == System.Text.Json.JsonSerializer.Serialize(y);

        public int GetHashCode(ItemSnapshot obj) => 0;
    }
}
