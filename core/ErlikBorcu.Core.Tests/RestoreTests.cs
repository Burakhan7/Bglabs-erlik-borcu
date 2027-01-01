using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Trust;

namespace ErlikBorcu.Core.Tests;

/// <summary>
/// Sunucunun sakladığı durumdan geri kurma (F2-04): kuyruk, derin yuva ve eşya. Geri kurulan nesne, aynı duruma
/// Core'un kendisiyle ulaşılmış nesneyle adım adım aynı davranmalı.
/// </summary>
public class RestoreTests
{
    private static readonly Lazy<ContentPack> Pack = new(() => ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath)));

    private static ContentPack P => Pack.Value;

    private static readonly KolSeed Kol = new(20261230);

    private const long T0 = 1798434000; // 2026-12-28 04:00 TR

    private static ExpeditionMember[] Team() => new[]
    {
        new ExpeditionMember(new HeroId("hero_0001"), HeroClass.Vanguard, Array.Empty<ItemInstance>(), false),
        new ExpeditionMember(new HeroId("hero_0002"), HeroClass.Hunter, Array.Empty<ItemInstance>(), false),
        new ExpeditionMember(new HeroId("hero_0003"), HeroClass.Wolf, Array.Empty<ItemInstance>(), false),
    };

    private static ExpeditionPlan Plan() => new(P, P.Layers[0], Team(), 5000, Depth.Zero, Kol.Gen(1).Descent(0).Sefer(7), Fixed.One);

    private static ExpeditionQueue Restored(ExpeditionQueue q, ExpeditionPlan plan) =>
        ExpeditionQueue.Restore(q.Expedition == null ? null : plan.Start().Advance(q.Expedition.MinutesElapsed),
            DailyCounter.Start(q.Budget.Day).Add(q.Budget.Day, q.Budget.Used), q.LastTickMinute, q.LastVisitMinute);

    private static string Describe(ExpeditionQueue q) =>
        $"{q.LastTickMinute}|{q.LastVisitMinute}|{q.Budget.Day.Number}|{q.Budget.Used}|{q.Expedition?.MinutesElapsed}|{q.Expedition?.Kills}|" +
        $"{q.Expedition?.Embers}|{q.Expedition?.Depth.BasisPoints}|{string.Join(";", q.Expedition?.Loot.Select(ItemGeneratorTests.Describe) ?? Array.Empty<string>())}";

    [Fact]
    public void Queue_RestoredAtEveryStep_BehavesLikeCore()
    {
        var plan = Plan();
        var now = T0;
        var core = ExpeditionQueue.Create(now).Start(plan, now, false);
        var restored = Restored(core, plan);
        foreach (var (minutes, visit) in new[] { (45, true), (300, false), (900, true), (61, true), (2000, false), (1, true) })
        {
            now += minutes * 60L;
            core = visit ? core.Visit(now, false) : core.Advance(now, false);
            restored = visit ? restored.Visit(now, false) : restored.Advance(now, false);
            Assert.Equal(Describe(core), Describe(restored));

            // Her adımda yeniden geri kur: zincir kopmadan aynı kalmalı.
            restored = Restored(restored, plan);
            Assert.Equal(Describe(core), Describe(restored));
        }
    }

    [Fact]
    public void Queue_RestoredEmpty_StartsLikeCore()
    {
        var core = ExpeditionQueue.Create(T0).Visit(T0 + 3600, true);
        var restored = Restored(core, Plan());

        Assert.Equal(Describe(core.Start(Plan(), T0 + 7200, false)), Describe(restored.Start(Plan(), T0 + 7200, false)));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(10, 11)]
    public void Queue_RejectsImpossibleTimes(long lastTick, long lastVisit) =>
        Assert.ThrowsAny<ArgumentException>(() =>
            ExpeditionQueue.Restore(null, DailyCounter.Start(new GameDay(0)), lastTick, lastVisit));

    [Fact]
    public void Queue_RejectsBudgetDayAfterLastTick()
    {
        var minute = T0 / 60;
        var tomorrow = GameDay.FromUtcSeconds(T0).Number + 1;
        Assert.Throws<ArgumentException>(() => ExpeditionQueue.Restore(null, DailyCounter.Start(new GameDay(tomorrow)), minute, minute));
    }

    [Fact]
    public void DeepSlot_Restored_CollectsLikeCore()
    {
        var plan = new DeepExpeditionPlan(P, P.Layers[0], Team(), Depth.Zero, Kol.Gen(1).Descent(0).Deep(3), Fixed.One);
        var core = new ExpeditionBoard(Array.Empty<ExpeditionQueue>(), DeepSlot.Empty).StartDeep(plan, T0).Board;
        var again = new DeepExpeditionPlan(P, P.Layers[0], Team(), Depth.Zero, Kol.Gen(1).Descent(0).Deep(3), Fixed.One);
        var restored = new ExpeditionBoard(Array.Empty<ExpeditionQueue>(), DeepSlot.Restore(again, core.Deep.StartMinute));

        Assert.Equal(core.Deep.MinutesElapsed(T0 + 3000), restored.Deep.MinutesElapsed(T0 + 3000));
        core.CollectDeep(T0 + 7200, out var a);
        restored.CollectDeep(T0 + 7200, out var b);
        Assert.Equal(a.Died, b.Died);
        Assert.Equal(a.Fallen?.Hero, b.Fallen?.Hero);
        Assert.Equal(a.Expedition.Embers, b.Expedition.Embers);
        Assert.Equal(a.Expedition.Loot.Select(ItemGeneratorTests.Describe), b.Expedition.Loot.Select(ItemGeneratorTests.Describe));
    }

    [Fact]
    public void DeepSlot_Restored_IsOccupied()
    {
        var plan = new DeepExpeditionPlan(P, P.Layers[0], Team(), Depth.Zero, Kol.Gen(1).Descent(0).Deep(0), Fixed.One);
        var board = new ExpeditionBoard(Array.Empty<ExpeditionQueue>(), DeepSlot.Restore(plan, T0 / 60));

        Assert.Equal(ExpeditionStartError.DeepSlotOccupied, board.StartDeep(plan, T0 + 60).Error);
    }

    [Fact]
    public void Item_RestoredWithEveryField_IsEqual()
    {
        var generator = new ItemGenerator(P);
        var rng = Kol.Gen(1).Descent(0).Sefer(1).Minute(0).CreateRandom();
        for (var i = 0; i < 40; i++)
        {
            var item = generator.Generate(P.Layers[i % 3], rng);
            item = i % 3 == 0 ? item.WithHeroTrace(new HeroId("hero_0002")).WithTraceRead() : item;
            item = i % 4 == 0 ? item.AsHeirloom() : item;

            var trace = item.Trace;
            var restored = ItemInstance.Restore(item.Id, item.SourceLayer, item.BaseItem, item.Slot, item.Rarity, item.Affixes,
                trace.HasValue ? ItemTrace.Restore(trace.Value.Kind, trace.Value.Ancestor, trace.Value.ErlikGeneration, trace.Value.Hero, trace.Value.IsRead) : null,
                item.SetId, item.IsHeirloom, item.RerollCount);

            Assert.Equal(ItemGeneratorTests.Describe(item), ItemGeneratorTests.Describe(restored));
            Assert.Equal(item.Trace, restored.Trace);
            Assert.Equal((item.IsHeirloom, item.RerollCount, item.SetId), (restored.IsHeirloom, restored.RerollCount, restored.SetId));
        }
    }

    [Fact]
    public void Affix_RestoredFromIdAndRawValue_IsEqual_AndGivesTheSameModifier()
    {
        // İstemci (F3-01) dondurulan kuşamı sunucunun gönderdiği (affix kimliği, ham değer) çiftinden kurar.
        var generator = new ItemGenerator(P);
        var rng = Kol.Gen(1).Descent(0).Sefer(2).Minute(0).CreateRandom();
        var seen = 0;
        for (var i = 0; i < 40; i++)
        {
            foreach (var rolled in generator.Generate(P.Layers[i % 3], rng).Affixes)
            {
                Assert.True(P.TryGetAffix(rolled.Affix.Id, out var affix));
                var restored = RolledAffix.Restore(affix, Fixed.FromRaw(rolled.Value.Raw));
                Assert.Equal(rolled, restored);
                Assert.Equal(rolled.ToModifier(), restored.ToModifier());
                seen++;
            }
        }

        Assert.True(seen > 0);
    }

    [Fact]
    public void Affix_Restore_KeepsAValueOutsideTodaysRange_AndRejectsNull()
    {
        var affix = P.Affixes[0];
        var above = Fixed.FromRaw(affix.ValueMax.Raw + 1);
        Assert.Equal(above, RolledAffix.Restore(affix, above).Value);
        Assert.Throws<ArgumentNullException>(() => RolledAffix.Restore(null!, Fixed.One));
    }

    [Fact]
    public void Ysolde_Restored_AppliesLikeCore()
    {
        var core = YsoldeTrust.NotYetArrived.Arrive().Apply(YsoldeTrustEvent.AnswerQuestion, out _);
        for (var i = 0; i < 4; i++)
        {
            core = core.Apply(YsoldeTrustEvent.HeroBuried, out _);
        }

        var restored = YsoldeTrust.Restore(core.HasArrived, core.Value, core.Answers, core.Floor7Decided, core.BurialsSinceArrival);
        var a = core.Apply(YsoldeTrustEvent.HeroBuried, out _);
        var b = restored.Apply(YsoldeTrustEvent.HeroBuried, out _);
        Assert.Equal((a.Value, a.Answers, a.BurialsSinceArrival), (b.Value, b.Answers, b.BurialsSinceArrival));
        Assert.Same(YsoldeTrust.NotYetArrived, YsoldeTrust.Restore(false, 0, 0, false, 0));
        Assert.Throws<ArgumentException>(() => YsoldeTrust.Restore(false, 1, 0, false, 0));
    }

    [Fact]
    public void ItemTrace_RejectsMixedOwners()
    {
        Assert.Throws<ArgumentException>(() => ItemTrace.Restore(ItemTraceKind.Hero, null, 2, new HeroId("hero_0001"), false));
        Assert.Throws<ArgumentException>(() => ItemTrace.Restore(ItemTraceKind.Ancestor, null, null, null, false));
        Assert.Equal(ItemTrace.FromPreviousErlik(2), ItemTrace.Restore(ItemTraceKind.Ancestor, null, 2, null, false));
    }
}

public class EmberGainTests
{
    [Theory]
    [InlineData(0, false, 1_000_000)]
    [InlineData(1, false, 1_100_000)]
    [InlineData(9, false, 1_900_000)]
    [InlineData(0, true, 850_000)]
    [InlineData(3, true, 1_105_000)]
    public void Multiplier_IsAnvilHeatTimesRefusalPenalty(int heat, bool refusal, long raw) =>
        Assert.Equal(raw, EmberGain.Multiplier(heat, refusal).Raw);

    [Theory]
    [InlineData(-1)]
    [InlineData(10)]
    public void Multiplier_RejectsHeatOutsideTheNineLayers(int heat) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => EmberGain.Multiplier(heat, false));

    [Fact]
    public void Multiplier_ScalesExpeditionEmbers()
    {
        var pack = ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath));
        var team = new[] { new ExpeditionMember(new HeroId("hero_0001"), HeroClass.Vanguard, Array.Empty<ItemInstance>(), false) };
        var seed = new KolSeed(5).Gen(1).Descent(0).Sefer(0);
        var plain = new ExpeditionPlan(pack, pack.Layers[0], team, 120, Depth.Zero, seed, EmberGain.Multiplier(0, false)).Start().Advance(120);
        var hot = new ExpeditionPlan(pack, pack.Layers[0], team, 120, Depth.Zero, seed, EmberGain.Multiplier(5, false)).Start().Advance(120);

        Assert.Equal(plain.Kills, hot.Kills);
        Assert.True(hot.Embers > plain.Embers);
    }
}
