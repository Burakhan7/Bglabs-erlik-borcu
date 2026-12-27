using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Tests;

public class DeepExpeditionTests
{
    private static readonly Lazy<ContentPack> Pack = new(() => ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath)));

    private static ContentPack P => Pack.Value;

    private static readonly KolSeed Kol = new(20261222);

    private static DeepSeed Deep(ulong n) => Kol.Gen(0).Descent(0).Deep(n);

    private static ExpeditionMember Member(int hero, HeroClass c, bool injured = false, params ItemInstance[] items) =>
        ExpeditionTests.Member(hero, c, injured, items);

    private static DeepExpeditionPlan Plan(int layer, ulong deep, params ExpeditionMember[] team) =>
        new(P, P.Layers[layer], team, Depth.Zero, Deep(deep), Fixed.One);

    /// <summary>Kat 1'de yenilmeyen üçlü (güç 86).</summary>
    private static ExpeditionMember[] Strong() =>
        new[] { Member(1, HeroClass.Vanguard), Member(2, HeroClass.Hunter), Member(3, HeroClass.Wolf) };

    private const long T0 = 1798434000; // 2026-12-28 04:00 TR

    private static long At(long minutes) => T0 + minutes * 60;

    private static string Line(DeepExpeditionPlan plan)
    {
        var slot = new ExpeditionBoard(Array.Empty<ExpeditionQueue>(), DeepSlot.Empty).StartDeep(plan, T0).Board;
        slot.CollectDeep(At(DeepRules.DurationMinutes), out var result);
        return $"{ExpeditionTests.Line(result.Expedition)}|{(result.Died ? 1 : 0)}|{result.Fallen?.Hero.Value ?? "-"}";
    }

    // ---- Python referansı (tools/reference/deep_ref.py), F1-11 için ----

    [Fact]
    public void ReferenceVector_TenDeepExpeditions()
    {
        var blade = ExpeditionTests.Drop(0, 10);
        var mail = ExpeditionTests.Drop(0, 2336);
        var ring = ExpeditionTests.Drop(1, 31);
        var epicMail = ExpeditionTests.Drop(2, 0);

        DeepExpeditionPlan At(int layer, int depth, ulong deep, Fixed multiplier, params ExpeditionMember[] team) =>
            new(P, P.Layers[layer], team, Depth.FromBasisPoints(depth), Deep(deep), multiplier);

        var plans = new[]
        {
            At(0, 0, 300, Fixed.One, Member(1, HeroClass.Shaman)),
            At(0, 0, 301, Fixed.One, Member(1, HeroClass.Vanguard, false, mail), Member(2, HeroClass.Hunter, false, blade)),
            At(1, 2000, 302, Fixed.One, Member(1, HeroClass.Vanguard, false, mail), Member(2, HeroClass.Hunter, true, blade),
                Member(3, HeroClass.Wolf, false, ring)),
            At(2, 0, 303, Fixed.One, Member(1, HeroClass.Hunter)),
            At(1, 0, 304, Fixed.One, Member(1, HeroClass.Vanguard, false, mail), Member(2, HeroClass.Hunter, false, blade),
                Member(3, HeroClass.Wolf, false, ring), Member(4, HeroClass.Shaman, false, epicMail)),
            At(0, 9000, 305, Fixed.One, Member(1, HeroClass.Wolf, true, ring)),
            At(0, 0, 306, Fixed.FromPercent(150), Member(1, HeroClass.Vanguard), Member(2, HeroClass.Hunter)),
            At(0, 0, 371, Fixed.One, Member(1, HeroClass.Shaman)),
            At(0, 0, 383, Fixed.One, Member(3, HeroClass.Wolf), Member(1, HeroClass.Vanguard), Member(2, HeroClass.Hunter)),
            At(2, 0, 386, Fixed.One, Member(1, HeroClass.Vanguard), Member(2, HeroClass.Hunter), Member(3, HeroClass.Shaman),
                Member(4, HeroClass.Wolf, true)),
        };

        var expected = new[]
        {
            "26000000|-|120|507|42|dfe508d211f4e3cd|1521|10000|1|0|0|0|-",
            "60455624|-|120|1163|90|64659c25b1ea8aa9|3489|10000|1|0|00|0|-",
            "85851413|-|120|487|39|85c628e2559c9ae9|7305|4040|0|0|000|0|-",
            "28000000|1|1|1|0|e3b0c44298fc1c14|27|10|0|1|1|0|-",
            "119267483|-|120|666|55|00ed6f3e8abde31e|9990|2040|0|0|0000|0|-",
            "25239209|-|120|484|46|dc02925568836095|1452|10000|1|0|0|0|-",
            "56000000|-|120|1077|74|afcd0cec97606399|4905|10000|1|0|00|0|-",
            "26000000|-|120|498|38|970aed350f9f365b|1494|10000|1|0|0|1|hero_0001",
            "86000000|-|120|1440|98|b598ffedf775010e|4320|10000|1|0|000|1|hero_0001",
            "106000000|7|7|19|1|14bef67d923f726a|513|70|0|1|1111|1|hero_0004",
        };

        Assert.Equal(expected, plans.Select(Line).ToArray());
    }

    // ---- Ölüm zarı ----

    [Fact]
    public void DeathRate_HundredThousandDeepExpeditions_IsSixPercent()
    {
        const int n = 100_000;
        var deaths = 0;
        for (var i = 0; i < n; i++)
        {
            var team = Enumerable.Range(1, 1 + i % 4).Select(h => Member(h, (HeroClass)(h % 4), i % 3 == 0)).ToArray();
            if (Plan(i % 3, (ulong)(10_000 + i), team).Dies)
            {
                deaths++;
            }
        }

        // Beklenen n·p = 6000, varyans n·p·(1−p) = 5640; ±6σ tamsayıyla: (sapma)² ≤ 36·5640.
        long deviation = deaths - n * DeepRules.DeathChancePermille / 1000;
        Assert.True(deviation * deviation <= 36L * n * 60 * 940 / 1_000_000, $"{deaths} ölüm");
    }

    [Fact]
    public void Death_DependsOnlyOnTheSeed_NotTeamSizeInjuryOrDefeat()
    {
        var variants = new Func<ulong, DeepExpeditionPlan>[]
        {
            s => Plan(0, s, Member(1, HeroClass.Hunter)),
            s => Plan(0, s, Member(1, HeroClass.Hunter, true)),
            s => Plan(0, s, Strong()),
            s => Plan(0, s, Member(1, HeroClass.Vanguard, true), Member(2, HeroClass.Hunter, true), Member(3, HeroClass.Shaman, true),
                Member(4, HeroClass.Wolf, true)),
            s => Plan(2, s, Member(1, HeroClass.Hunter, true)), // yenilir
        };

        var counts = new int[variants.Length];
        for (ulong s = 0; s < 20_000; s++)
        {
            var dies = variants.Select(v => v(s).Dies).ToArray();
            Assert.All(dies, d => Assert.Equal(dies[0], d));
            for (var v = 0; v < dies.Length; v++)
            {
                counts[v] += dies[v] ? 1 : 0;
            }
        }

        Assert.True(Plan(2, 0, Member(1, HeroClass.Hunter, true)).Expedition.EndsInDefeat);
        Assert.All(counts, c => Assert.Equal(counts[0], c));
        Assert.InRange(counts[0], 1000, 1400); // ≈ 20000 × %6 = 1200
    }

    [Fact]
    public void SameSeed_GivesTheSameDeathAndVictim_FromSeparateLeaves()
    {
        var deaths = 0;
        var victims = new int[4];
        for (ulong s = 0; s < 3000; s++)
        {
            var team = new[] { Member(4, HeroClass.Wolf), Member(2, HeroClass.Hunter), Member(1, HeroClass.Vanguard), Member(3, HeroClass.Shaman) };
            var a = Plan(0, s, team);
            var b = Plan(0, s, team.Reverse().ToArray()); // giriş sırası kurbanı değiştirmez
            Assert.Equal(a.Dies, b.Dies);
            Assert.Equal(a.Victim?.Hero, b.Victim?.Hero);

            var seed = Deep(s);
            Assert.NotEqual(SeedHash.H(seed.Value, SeedTag.Death, 0), SeedHash.H(seed.Value, SeedTag.Victim, 0));
            Assert.Equal(seed.CreateDeathRandom().Chance(60, 1000), a.Dies);
            if (a.Dies)
            {
                deaths++;
                var index = seed.CreateVictimRandom().NextInt(4);
                Assert.Equal(new HeroId($"hero_{index + 1:D4}"), a.Victim!.Hero);
                victims[index]++;
            }
            else
            {
                Assert.Null(a.Victim);
            }
        }

        Assert.InRange(deaths, 130, 230); // ≈ 180
        Assert.All(victims, v => Assert.True(v > 15, string.Join(",", victims)));
    }

    // ---- Sonuç ----

    [Fact]
    public void Collect_DeathResult_RemovesTheFallenAndWaitsForBuryOrMelt()
    {
        var mail = ExpeditionTests.Drop(0, 2336);
        var plan = Plan(0, 383, Member(3, HeroClass.Wolf), Member(1, HeroClass.Vanguard, true, mail), Member(2, HeroClass.Hunter));
        var board = new ExpeditionBoard(Array.Empty<ExpeditionQueue>(), DeepSlot.Empty).StartDeep(plan, T0).Board;

        var after = board.CollectDeep(At(120), out var result);

        Assert.True(result.Died);
        Assert.Equal(new HeroId("hero_0001"), result.Fallen!.Hero);
        Assert.Equal(DeepPendingDecision.BuryOrMelt, result.PendingDecision);
        Assert.Equal(new[] { "hero_0003", "hero_0002" }, result.ReturningTeam.Select(m => m.Hero.Value));
        Assert.All(result.ReturningTeam, m => Assert.False(m.IsInjured));
        var back = Assert.Single(result.FallenEquipment);
        Assert.Equal(mail.Id, back.Id);
        Assert.Equal(mail.HasTrace, back.HasTrace); // ata izi ezilmez; izsizse ölenin izi yazılır (F1-06 kuralı)
        Assert.False(after.Deep.IsOccupied);
        Assert.Equal(ExpeditionStartError.HeroAwaitingDeathDecision, after.WhereIs(new HeroId("hero_0001")));
    }

    [Fact]
    public void Collect_WithoutDeath_ReturnsEveryoneAndNoDecision()
    {
        var plan = Plan(0, 300, Strong());
        Assert.False(plan.Dies);
        new ExpeditionBoard(Array.Empty<ExpeditionQueue>(), DeepSlot.Empty).StartDeep(plan, T0).Board.CollectDeep(At(120), out var result);

        Assert.False(result.Died);
        Assert.Null(result.Fallen);
        Assert.Empty(result.FallenEquipment);
        Assert.Equal(DeepPendingDecision.None, result.PendingDecision);
        Assert.Equal(3, result.ReturningTeam.Count);
        Assert.Equal(120, result.Expedition.MinutesElapsed);
    }

    [Fact]
    public void Defeat_EndsTheFightEarly_ButTheSlotStaysBusyForTwoHours()
    {
        var plan = Plan(2, 386, Member(1, HeroClass.Vanguard), Member(2, HeroClass.Hunter), Member(3, HeroClass.Shaman),
            Member(4, HeroClass.Wolf, true));
        var board = new ExpeditionBoard(Array.Empty<ExpeditionQueue>(), DeepSlot.Empty).StartDeep(plan, T0).Board;

        Assert.True(board.Deep.State(At(30)).IsFinished);        // savaş 7. dakikada biter
        Assert.False(board.Deep.IsFinished(At(119)));             // yuva 120 dakika dolu
        Assert.Throws<InvalidOperationException>(() => board.CollectDeep(At(119), out _));

        board.CollectDeep(At(120), out var result);
        Assert.True(result.Expedition.IsDefeated);
        Assert.True(result.Died);                                  // ölüm zarı yenilgiden bağımsız
        Assert.All(result.ReturningTeam, m => Assert.True(m.IsInjured));
        Assert.DoesNotContain(result.ReturningTeam, m => m.Hero == result.Fallen!.Hero);
    }

    // ---- 3 kat ganimet ----

    [Fact]
    public void Loot_IsThreeTimesTheSameOrdinaryExpedition()
    {
        long kills = 0, deepLoot = 0, ordinaryLoot = 0;
        for (ulong s = 0; s < 40; s++)
        {
            var deep = new DeepExpeditionPlan(P, P.Layers[1], Strong(), Depth.Zero, Deep(s), Fixed.One);
            var ordinary = new ExpeditionPlan(P, P.Layers[1], Strong(), DeepRules.DurationMinutes, Depth.Zero, new SeferSeed(Deep(s).Value), Fixed.One);
            var d = deep.Expedition.Run();
            var o = ordinary.Run();

            Assert.Equal(3, deep.Expedition.LootFactor);
            Assert.Null(deep.Expedition.Seed);
            Assert.Equal(DeepRules.DurationMinutes, d.MinutesElapsed);
            Assert.Equal(o.Kills, d.Kills);          // öldürme her dakikanın ilk çekişi: aynı yaprak, aynı öldürme
            Assert.Equal(3 * o.Embers, d.Embers);    // kor tam 3 kat
            Assert.Equal(o.Depth, d.Depth);
            kills += d.Kills;
            deepLoot += d.Loot.Count;
            ordinaryLoot += o.Loot.Count;
        }

        // Loot öldürme başına binde 25 → binde 75; ikisi de ±6σ içinde.
        static bool Within(long hits, long n, int permille) =>
            Square(1000 * hits - n * permille) <= 36L * n * permille * (1000 - permille);
        static long Square(long x) => x * x;
        Assert.True(Within(deepLoot, kills, 75), $"{deepLoot}/{kills}");
        Assert.True(Within(ordinaryLoot, kills, 25), $"{ordinaryLoot}/{kills}");
        Assert.True(deepLoot > 2 * ordinaryLoot);
    }

    [Fact]
    public void DeepMinuteLeaf_IsHOfDeepSeedMinute()
    {
        var plan = Plan(0, 5, Strong());
        for (var m = 0; m < DeepRules.DurationMinutes; m += 17)
        {
            var leaf = Deep(5).Minute((ulong)m).CreateRandom();
            var ordinary = new ExpeditionPlan(P, P.Layers[0], Strong(), 120, Depth.Zero, new SeferSeed(Deep(5).Value), Fixed.One);
            Assert.Equal(ordinary.SimulateMinute(m).Kills, plan.Expedition.SimulateMinute(m).Kills);
            Assert.Equal(new XorShift128Plus(SeedHash.H(Deep(5).Value, SeedTag.Minute, (ulong)m)).NextULong(), leaf.NextULong());
        }
    }

    // ---- Yuva kuralları ----

    private static ExpeditionBoard Board(int queues = 2) =>
        new(Enumerable.Range(0, queues).Select(_ => ExpeditionQueue.Create(T0)), DeepSlot.Empty);

    private static ExpeditionPlan Ordinary(params ExpeditionMember[] team) =>
        new(P, P.Layers[0], team, 5000, Depth.Zero, Kol.Gen(0).Descent(0).Sefer(500), Fixed.One);

    [Fact]
    public void SecondDeepExpedition_IsRejected_EvenWhenFinishedButNotCollected()
    {
        var board = Board().StartDeep(Plan(0, 1, Member(1, HeroClass.Hunter)), T0);
        Assert.True(board.Accepted);

        var second = board.Board.StartDeep(Plan(0, 2, Member(2, HeroClass.Wolf)), At(10));
        Assert.Equal(ExpeditionStartError.DeepSlotOccupied, second.Error);
        Assert.Same(board.Board, second.Board);

        var late = board.Board.StartDeep(Plan(0, 2, Member(2, HeroClass.Wolf)), At(500));
        Assert.Equal(ExpeditionStartError.DeepSlotOccupied, late.Error); // bitti ama toplanmadı: kuyruğa alınmaz

        var collected = board.Board.CollectDeep(At(500), out _);
        Assert.False(collected.Deep.IsOccupied);                       // toplamak yenisini başlatmaz
        Assert.True(collected.StartDeep(Plan(0, 2, Member(2, HeroClass.Wolf)), At(500)).Accepted); // elle
    }

    [Fact]
    public void HeroOnDeep_CannotGoOnOrdinary()
    {
        var board = Board().StartDeep(Plan(0, 1, Member(1, HeroClass.Hunter)), T0).Board;
        var result = board.StartOrdinary(0, Ordinary(Member(2, HeroClass.Wolf), Member(1, HeroClass.Hunter)), At(5), false);

        Assert.Equal(ExpeditionStartError.HeroOnDeepExpedition, result.Error);
        Assert.Equal(new HeroId("hero_0001"), result.ConflictingHero);
        Assert.Null(result.Board.Queues[0].Expedition);
        Assert.True(board.StartOrdinary(0, Ordinary(Member(2, HeroClass.Wolf)), At(5), false).Accepted); // aynı anda yürür
    }

    [Fact]
    public void HeroOnOrdinary_CannotGoOnDeep_OrOnASecondQueue()
    {
        var board = Board().StartOrdinary(1, Ordinary(Member(2, HeroClass.Wolf)), T0, false).Board;

        var deep = board.StartDeep(Plan(0, 1, Member(1, HeroClass.Hunter), Member(2, HeroClass.Wolf)), At(5));
        Assert.Equal(ExpeditionStartError.HeroOnOrdinaryExpedition, deep.Error);
        Assert.Equal(new HeroId("hero_0002"), deep.ConflictingHero);
        Assert.False(deep.Board.Deep.IsOccupied);

        Assert.Equal(ExpeditionStartError.HeroOnOrdinaryExpedition,
            board.StartOrdinary(0, Ordinary(Member(2, HeroClass.Wolf)), At(5), false).Error);
        Assert.Equal(ExpeditionStartError.QueueBusy,
            board.StartOrdinary(1, Ordinary(Member(3, HeroClass.Wolf)), At(5), false).Error);
    }

    [Fact]
    public void HeroIsFreeAgain_OnlyAfterCollect()
    {
        var shortPlan = new ExpeditionPlan(P, P.Layers[0], new[] { Member(1, HeroClass.Hunter) }, 30, Depth.Zero,
            Kol.Gen(0).Descent(0).Sefer(501), Fixed.One);
        var board = Board().StartOrdinary(0, shortPlan, T0, false).Board;
        Assert.True(board.Queues[0].Advance(At(60), false).Expedition!.IsFinished); // bitti ama toplanmadı

        Assert.Equal(ExpeditionStartError.HeroOnOrdinaryExpedition, board.StartDeep(Plan(0, 1, Member(1, HeroClass.Hunter)), At(60)).Error);

        var freed = board.WithQueue(0, board.Queues[0].Collect(At(60), false, out _));
        Assert.True(freed.StartDeep(Plan(0, 1, Member(1, HeroClass.Hunter)), At(60)).Accepted);
    }

    // ---- Toplama ve göm/erit kilidi ----

    /// <summary>Derin sefer 383: hero_0001 ölür (vektördeki 9. satır).</summary>
    private static (ExpeditionBoard Board, DeepExpeditionResult Result) CollectedDeath()
    {
        var mail = ExpeditionTests.Drop(0, 2336);
        var plan = Plan(0, 383, Member(3, HeroClass.Wolf), Member(1, HeroClass.Vanguard, false, mail), Member(2, HeroClass.Hunter));
        var board = Board().StartDeep(plan, T0).Board.CollectDeep(At(120), out var result);
        return (board, result);
    }

    [Fact]
    public void Collect_FreesTheSlotAndSurvivors_AndMovesLootAndEmbersToTheInventory()
    {
        var (board, result) = CollectedDeath();

        Assert.False(board.Deep.IsOccupied);
        Assert.Equal(ExpeditionStartError.None, board.WhereIs(new HeroId("hero_0002")));
        Assert.Equal(ExpeditionStartError.None, board.WhereIs(new HeroId("hero_0003")));
        Assert.True(board.StartOrdinary(0, Ordinary(Member(2, HeroClass.Hunter), Member(3, HeroClass.Wolf)), At(120), false).Accepted);

        Assert.Equal(result.Expedition.Embers, board.Inventory.Embers);
        Assert.Equal(result.Expedition.Loot.Concat(result.FallenEquipment).Select(i => i.Id), board.Inventory.Items.Select(i => i.Id));
        Assert.True(result.Expedition.Loot.Count > 0);
    }

    [Fact]
    public void FallenHero_StaysPending_AndCannotGoOnAnyExpedition()
    {
        var (board, _) = CollectedDeath();
        var fallen = Assert.Single(board.PendingDeaths);
        Assert.Equal(new HeroId("hero_0001"), fallen.Id);
        Assert.Equal(DeepPendingDecision.BuryOrMelt, fallen.Decision);
        Assert.Equal(P.Layers[0].Id, fallen.Layer.Id);

        var ordinary = board.StartOrdinary(0, Ordinary(Member(2, HeroClass.Hunter), Member(1, HeroClass.Vanguard)), At(200), false);
        Assert.Equal(ExpeditionStartError.HeroAwaitingDeathDecision, ordinary.Error);
        Assert.Equal(new HeroId("hero_0001"), ordinary.ConflictingHero);
        Assert.Null(ordinary.Board.Queues[0].Expedition);
    }

    [Fact]
    public void PendingDecision_BlocksANewDeepExpedition_ButNotOrdinaryOnes()
    {
        var (board, _) = CollectedDeath();

        var deep = board.StartDeep(Plan(0, 1, Member(5, HeroClass.Hunter)), At(120));
        Assert.Equal(ExpeditionStartError.PendingDeathDecision, deep.Error);
        Assert.Equal(new HeroId("hero_0001"), deep.ConflictingHero);
        Assert.Same(board, deep.Board);
        Assert.False(board.Deep.IsOccupied);

        // Zaman geçmesi ya da sıradan seferi toplamak kararı vermez.
        var withOrdinary = board.StartOrdinary(0, new ExpeditionPlan(P, P.Layers[0], new[] { Member(2, HeroClass.Hunter) }, 30, Depth.Zero,
            Kol.Gen(0).Descent(0).Sefer(502), Fixed.One), At(120), false);
        Assert.True(withOrdinary.Accepted);
        var collected = withOrdinary.Board.CollectOrdinary(0, At(3 * 1440), false, out var finished);
        Assert.Equal(board.Inventory.Embers + finished.Embers, collected.Inventory.Embers);
        Assert.Equal(board.Inventory.Items.Count + finished.Loot.Count, collected.Inventory.Items.Count);
        Assert.Single(collected.PendingDeaths);
        Assert.Equal(ExpeditionStartError.PendingDeathDecision, collected.StartDeep(Plan(0, 1, Member(5, HeroClass.Hunter)), At(3 * 1440)).Error);

        // Sunucunun sakladığı durumdan kurulan pano da kilitli.
        var reloaded = new ExpeditionBoard(board.Queues, board.Deep, board.Inventory, board.PendingDeaths);
        Assert.Equal(ExpeditionStartError.PendingDeathDecision, reloaded.StartDeep(Plan(0, 1, Member(5, HeroClass.Hunter)), At(130)).Error);
        Assert.True(new ExpeditionBoard(board.Queues, board.Deep, board.Inventory, Array.Empty<FallenHero>())
            .StartDeep(Plan(0, 1, Member(5, HeroClass.Hunter)), At(130)).Accepted);
    }

    [Fact]
    public void NoDeath_NoLock()
    {
        var plan = Plan(0, 300, Strong());
        var board = Board().StartDeep(plan, T0).Board.CollectDeep(At(120), out var result);

        Assert.False(result.Died);
        Assert.Empty(board.PendingDeaths);
        Assert.False(board.HasPendingDeathDecision);
        Assert.Equal(result.Expedition.Loot.Count, board.Inventory.Items.Count);
        Assert.True(board.StartDeep(Plan(0, 301, Strong()), At(120)).Accepted); // aynı takım, elle yeni derin sefer
    }

    // ---- Tütsü, bütçe, süre ----

    [Fact]
    public void Incense_IsClosedOnDeep()
    {
        var board = Board().StartDeep(Plan(0, 1, Strong()), T0).Board;
        Assert.Equal(IncenseClosedReason.DeepExpedition, board.Deep.IncenseClosedReason);
        Assert.Equal(IncenseClosedReason.DeepExpedition, RoadIncense.ClosedReasonFor(ExpeditionKind.Deep));
    }

    [Fact]
    public void Deep_DoesNotTouchTheDailyBudget_AndIgnoresTheOfflineCap()
    {
        var ordinary = Ordinary(Member(5, HeroClass.Vanguard), Member(6, HeroClass.Hunter), Member(7, HeroClass.Wolf));
        var without = Board().StartOrdinary(0, ordinary, T0, false).Board;
        var with = without.StartDeep(Plan(0, 1, Strong()), T0).Board;

        foreach (var minutes in new long[] { 60, 120, 600, 3 * 1440 })
        {
            Assert.Equal(without.Queues[0].Advance(At(minutes), false).BudgetRemaining(At(minutes)),
                with.Queues[0].Advance(At(minutes), false).BudgetRemaining(At(minutes)));
            Assert.Equal(without.Queues[1].BudgetRemaining(At(minutes)), with.Queues[1].BudgetRemaining(At(minutes)));
        }

        Assert.Equal(2, with.Queues.Count); // derin yuva kuyruk sayılmaz
        Assert.Equal(119, with.Deep.MinutesElapsed(At(119)));
        Assert.Equal(120, with.Deep.MinutesElapsed(At(3 * 1440)));          // 3 gün yoklukta da tam 120 dakika
        Assert.Equal(120, with.Deep.State(At(3 * 1440)).MinutesElapsed);
        Assert.True(with.Deep.IsFinished(At(120)));
        Assert.False(with.Deep.IsFinished(At(119)));
    }

    [Fact]
    public void StateByTime_EqualsStepwise()
    {
        var plan = Plan(1, 77, Strong());
        var slot = Board().StartDeep(plan, T0 + 59).Board.Deep; // dakikaya aşağı: başlangıç 04:00
        var stepwise = plan.Expedition.Start();
        for (var m = 1; m <= 120; m++)
        {
            stepwise = stepwise.Advance(1);
            var byTime = slot.State(At(m));
            Assert.Equal((stepwise.MinutesElapsed, stepwise.Kills, stepwise.Embers, stepwise.Loot.Count, stepwise.Depth),
                (byTime.MinutesElapsed, byTime.Kills, byTime.Embers, byTime.Loot.Count, byTime.Depth));
        }

        Assert.Throws<ArgumentException>(() => slot.State(T0 - 60));
    }
}
