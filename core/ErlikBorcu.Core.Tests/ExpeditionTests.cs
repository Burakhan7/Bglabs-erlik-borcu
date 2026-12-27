using System.Security.Cryptography;
using System.Text;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Stats;

namespace ErlikBorcu.Core.Tests;

public class ExpeditionTests
{
    private static readonly Lazy<ContentPack> Pack = new(() => ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath)));

    private static ContentPack P => Pack.Value;

    private static readonly KolSeed Kol = new(20261222);

    private static SeferSeed Sefer(ulong n) => Kol.Gen(0).Descent(0).Sefer(n);

    internal static ItemInstance Drop(int layer, ulong minute) =>
        new ItemGenerator(P).Generate(P.Layers[layer], Sefer(1).Minute(minute).CreateRandom());

    internal static ExpeditionMember Member(int hero, HeroClass c, bool injured = false, params ItemInstance[] items) =>
        new(new HeroId($"hero_{hero:D4}"), c, items, injured);

    private static ExpeditionPlan Plan(int layer, int minutes, ulong sefer, params ExpeditionMember[] team) =>
        new(P, P.Layers[layer], team, minutes, Depth.Zero, Sefer(sefer), Fixed.One);

    /// <summary>tools/reference/expedition_ref.py'nin satır biçimi.</summary>
    internal static string Line(ExpeditionState s)
    {
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join("\n", s.Loot.Select(ItemGeneratorTests.Describe))))).ToLowerInvariant()[..16];
        var after = string.Concat(s.ReturningTeam().Select(m => m.IsInjured ? "1" : "0"));
        return string.Join("|",
            s.Plan.TeamPower.Raw, s.Plan.MinutesUntilDefeat?.ToString() ?? "-", s.MinutesElapsed, s.Kills, s.Loot.Count,
            digest, s.Embers, s.Depth.BasisPoints, s.BossGateOpen ? 1 : 0, s.IsDefeated ? 1 : 0, after);
    }

    // ---- Python referansı (tools/reference/expedition_ref.py), F1-11 için ----

    [Fact]
    public void ReferenceVector_TenExpeditions()
    {
        var blade = Drop(0, 10);    // Epic Weapon, item_0005
        var mail = Drop(0, 2336);   // Ancestral Armor, item_0002
        var ring = Drop(1, 31);     // Ancestral Ring, item_0004
        var epicMail = Drop(2, 0);  // Epic Armor, item_0006

        var plans = new[]
        {
            Plan(0, 30, 200, Member(1, HeroClass.Shaman)),
            WithDepth(Plan(0, 60, 201, Member(1, HeroClass.Vanguard, false, mail), Member(2, HeroClass.Hunter, false, blade)), 9500),
            Plan(1, 45, 202, Member(1, HeroClass.Shaman)),
            WithDepth(Plan(1, 90, 203, Member(1, HeroClass.Vanguard, false, mail), Member(2, HeroClass.Hunter, true, blade),
                Member(3, HeroClass.Wolf, false, ring)), 1000),
            Plan(2, 120, 204, Member(1, HeroClass.Vanguard), Member(2, HeroClass.Hunter), Member(3, HeroClass.Shaman), Member(4, HeroClass.Wolf)),
            Plan(0, 120, 205, Member(1, HeroClass.Wolf, true, ring)),
            WithDepth(Plan(0, 200, 206, Member(1, HeroClass.Vanguard), Member(2, HeroClass.Hunter), Member(3, HeroClass.Wolf)), 5000),
            Plan(1, 60, 207, Member(1, HeroClass.Vanguard, false, mail), Member(2, HeroClass.Hunter, false, blade),
                Member(3, HeroClass.Wolf, false, ring), Member(4, HeroClass.Shaman, false, epicMail)),
            Plan(2, 15, 208, Member(1, HeroClass.Hunter)),
            new ExpeditionPlan(P, P.Layers[0], new[] { Member(1, HeroClass.Vanguard) }, 60, Depth.Zero, Sefer(209), Fixed.FromPercent(150)),
        };

        var expected = new[]
        {
            "26000000|-|30|123|3|d6630fb89efb8865|123|2520|0|0|0",
            "60455624|-|60|585|22|c05f4c91dd808abd|585|10000|1|0|00",
            "26000000|3|3|3|0|e3b0c44298fc1c14|15|51|0|1|1",
            "85851413|-|90|365|13|201bb0433ce980c9|1825|2530|0|0|000",
            "112000000|7|7|21|0|e3b0c44298fc1c14|189|70|0|1|1111",
            "25239209|-|120|489|12|24dafd8a88968301|489|10000|1|0|0",
            "86000000|-|200|2400|64|a57ef65cb864bd47|2400|10000|1|0|000",
            "119267483|-|60|337|9|852aa1f0102adff3|1685|1020|0|0|0000",
            "28000000|1|1|1|0|e3b0c44298fc1c14|9|10|0|1|1",
            "28000000|-|60|275|5|9c7ee6c34f7fb612|430|5040|0|0|0",
        };

        Assert.Equal(expected, plans.Select(p => Line(p.Run())).ToArray());
    }

    private static ExpeditionPlan WithDepth(ExpeditionPlan p, int basisPoints) =>
        new(p.Pack, p.Layer, p.Team, p.DurationMinutes, Depth.FromBasisPoints(basisPoints), p.Seed!.Value, p.EmberMultiplier);

    // ---- Determinizm ----

    [Fact]
    public void SameSeedAndInput_GiveTheSameResult_ThousandExpeditions()
    {
        static string HashOf(ContentPack pack)
        {
            var generator = new ItemGenerator(pack);
            var sb = new StringBuilder();
            for (var i = 0; i < 1000; i++)
            {
                var gear = generator.Generate(pack.Layers[i % 3], new XorShift128Plus((ulong)i));
                var team = new[]
                {
                    new ExpeditionMember(new HeroId("hero_0001"), (HeroClass)(i % 4), new[] { gear }, i % 7 == 0),
                    new ExpeditionMember(new HeroId("hero_0002"), (HeroClass)((i + 1) % 4), Array.Empty<ItemInstance>(), false),
                };
                var plan = new ExpeditionPlan(pack, pack.Layers[i % 3], team, 1 + i % 90, Depth.FromBasisPoints(i * 7 % 10001),
                    Sefer((ulong)(1000 + i)), Fixed.One);
                sb.Append(Line(plan.Run())).Append('\n');
            }

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
        }

        Assert.Equal(HashOf(P), HashOf(ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath))));
    }

    [Fact]
    public void SixtyMinutesAtOnce_EqualsSixtyOneMinuteSteps()
    {
        var plan = Plan(0, 60, 300, Member(1, HeroClass.Vanguard, false, Drop(0, 2336)), Member(2, HeroClass.Hunter));
        var once = plan.Start().Advance(60);
        var state = plan.Start();
        for (var i = 0; i < 60; i++)
        {
            state = state.Advance(1);
        }

        Assert.Equal(Line(once), Line(state));
        Assert.Equal(once.Loot.Select(ItemGeneratorTests.Describe), state.Loot.Select(ItemGeneratorTests.Describe));
        Assert.Equal(Line(plan.Run()), Line(once));

        // Düzensiz parçalar da aynı (sync aralıkları rastgele).
        var uneven = plan.Start().Advance(7).Advance(0).Advance(23).Advance(1).Advance(29).Advance(500);
        Assert.Equal(Line(once), Line(uneven));
        Assert.True(once.IsFinished);
        Assert.Same(once, once.Advance(10)); // bitmiş sefer ilerlemez
    }

    [Fact]
    public void MinuteByMinute_KillsLootEmbersAndDepth_AddUp()
    {
        var plan = Plan(0, 40, 301, Member(1, HeroClass.Wolf, false, Drop(1, 31)), Member(2, HeroClass.Shaman));
        var outcomes = Enumerable.Range(0, 40).Select(plan.SimulateMinute).ToList();
        var end = plan.Run();

        Assert.Equal(outcomes.Sum(o => o.Kills), end.Kills);
        Assert.Equal(outcomes.Sum(o => o.Embers), end.Embers);
        Assert.Equal(outcomes.SelectMany(o => o.Loot).Select(ItemGeneratorTests.Describe), end.Loot.Select(ItemGeneratorTests.Describe));
        Assert.Equal(40 * ExpeditionBalance.DepthPerMinute(1), end.Depth.BasisPoints);
        Assert.All(outcomes, o => Assert.Equal(o.Kills * ExpeditionBalance.EmbersPerKill(1), o.Embers));
        Assert.All(end.Loot, item => Assert.Equal(plan.Layer.Id, item.SourceLayer));
        Assert.All(end.Loot, item => Assert.Equal(plan.Layer.Boss.Glossary.Id, item.Trace!.Value.Ancestor));

        // Her dakika yalnızca kendi yaprağına bağlı: tekrar hesaplamak aynı sonucu verir.
        Assert.Equal(outcomes[17].Kills, plan.SimulateMinute(17).Kills);
        Assert.Throws<ArgumentOutOfRangeException>(() => plan.SimulateMinute(40));
        Assert.Throws<ArgumentOutOfRangeException>(() => plan.SimulateMinute(-1));
    }

    [Fact]
    public void Kills_FollowPowerOverDifficulty_UpToThreeTimes()
    {
        // Kat 1 zorluğu 25: güç 26 → beklenen 4.16/dk; güç 86 (3 kahraman) → oran 3'te kesilir, 12/dk.
        var single = Plan(0, 1000, 302, Member(1, HeroClass.Shaman)).Run();
        var trio = Plan(0, 1000, 302, Member(1, HeroClass.Vanguard), Member(2, HeroClass.Hunter), Member(3, HeroClass.Wolf)).Run();

        Assert.Equal(12 * 1000, trio.Kills); // tam sayı beklenen: kesir 0, Chance(0) hep false
        Assert.InRange(single.Kills, 4000 + 160 - 60, 4000 + 160 + 60); // 4 + Bernoulli(0.16): ±5σ ≈ ±58
    }

    [Fact]
    public void EmberMultiplier_IsAppliedPerMinute_AndDefaultsToOne()
    {
        var team = new[] { Member(1, HeroClass.Vanguard) };
        var one = new ExpeditionPlan(P, P.Layers[1], team, 30, Depth.Zero, Sefer(303), Fixed.One).Run();
        var zero = new ExpeditionPlan(P, P.Layers[1], team, 30, Depth.Zero, Sefer(303), Fixed.Zero).Run();
        Assert.Equal(one.Kills * ExpeditionBalance.EmbersPerKill(5), one.Embers);
        Assert.Equal(0, zero.Embers);
        Assert.Equal(one.Kills, zero.Kills); // çarpan öldürmeyi ve loot'u değiştirmez
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ExpeditionPlan(P, P.Layers[1], team, 30, Depth.Zero, Sefer(303), Fixed.FromInt(-1)));
    }

    // ---- Derinlik ve boss kapısı ----

    [Fact]
    public void Depth_OpensTheBossGateAtHundred_AndNeverExceedsIt()
    {
        var plan = WithDepth(Plan(0, 200, 304, Member(1, HeroClass.Vanguard), Member(2, HeroClass.Hunter)), 9000);
        var state = plan.Start();
        Assert.False(state.BossGateOpen);

        var opened = -1;
        for (var m = 1; m <= 200; m++)
        {
            state = state.Advance(1);
            Assert.InRange(state.Depth.BasisPoints, 0, 10000);
            if (state.BossGateOpen && opened < 0)
            {
                opened = m;
            }
        }

        Assert.Equal(12, opened); // 9000 + 12 × 84 = 10008 → %100
        Assert.Equal(Depth.Full, state.Depth);
        Assert.Equal(Fixed.FromInt(100), state.Depth.Percent);
        Assert.True(state.Kills > 0); // kapı açılınca sefer sürer (boss F1-09)
        Assert.True(WithDepth(Plan(0, 5, 305, Member(1, HeroClass.Vanguard)), 10000).Start().BossGateOpen);
        Assert.Throws<ArgumentOutOfRangeException>(() => Depth.FromBasisPoints(10001));
        Assert.Throws<ArgumentOutOfRangeException>(() => Depth.FromPercent(-1));
        Assert.Equal(2550, Depth.FromBasisPoints(2550).BasisPoints);
        Assert.Equal(Fixed.FromRatio(51, 2), Depth.FromBasisPoints(2550).Percent);
    }

    // ---- Yenilgi ve yaralanma ----

    [Fact]
    public void WeakTeam_IsDefeated_AfterTheGraceMinutes_AndNobodyDies()
    {
        // Kat 5 zorluğu 85; tek Shaman 26 → ⌊10 × 26 / 85⌋ = 3 dakika savaşır.
        var plan = Plan(1, 120, 306, Member(1, HeroClass.Shaman), Member(2, HeroClass.Vanguard, false, Drop(0, 2336)));
        Assert.True(plan.EndsInDefeat);
        var expectedMinutes = (int)(10 * plan.TeamPower.Raw / plan.Difficulty.Raw);
        Assert.Equal(expectedMinutes, plan.MinutesUntilDefeat);

        var end = plan.Run();
        Assert.True(end.IsFinished);
        Assert.True(end.IsDefeated);
        Assert.Equal(expectedMinutes, end.MinutesElapsed);
        Assert.Equal(expectedMinutes * ExpeditionBalance.DepthPerMinute(5), end.Depth.BasisPoints);

        var back = end.ReturningTeam();
        Assert.Equal(plan.Team.Select(m => m.Hero), back.Select(m => m.Hero)); // kimse ölmez
        Assert.All(back, m => Assert.True(m.IsInjured));

        // Yenilgi bitene kadar görünmez; bitmeden dönüş yok.
        var mid = plan.Start().Advance(1);
        Assert.False(mid.IsDefeated);
        Assert.Throws<InvalidOperationException>(() => mid.ReturningTeam());
    }

    [Fact]
    public void DefeatMinute_IsAtLeastOne_AndAtMostTheDuration()
    {
        Assert.Equal(1, Plan(2, 60, 307, Member(1, HeroClass.Hunter)).MinutesUntilDefeat); // ⌊10 × 28 / 145⌋ = 1
        var shortTrip = Plan(1, 2, 308, Member(1, HeroClass.Shaman)); // 3 dakikalık direnç, 2 dakikalık sefer
        Assert.Equal(2, shortTrip.MinutesUntilDefeat);
        Assert.True(shortTrip.Run().IsDefeated);
        Assert.Null(Plan(0, 60, 309, Member(1, HeroClass.Hunter)).MinutesUntilDefeat); // güç 28 ≥ zorluk 25
        Assert.Null(new ExpeditionPlan(P, P.Layers[0], new[] { Member(1, HeroClass.Shaman) }, 5, Depth.Zero, Sefer(1), Fixed.One)
            .MinutesUntilDefeat); // 26 ≥ 25: eşitlik ve üstü yenilmez
    }

    [Fact]
    public void Injury_WeakensTheNextExpeditionByTwentyPercent_ThenHeals()
    {
        var hero = Member(1, HeroClass.Wolf, false, Drop(1, 31));
        var healthy = hero.Power();

        // 1. sefer: yenilgi (Kat 9, zorluk 145) → yaralı döner.
        var first = Plan(2, 30, 310, hero).Run();
        Assert.True(first.IsDefeated);
        var injured = first.ReturningTeam()[0];
        Assert.True(injured.IsInjured);

        // 2. sefer: %20 zayıf (her stata 0.8 çarpan); kazanırsa iyileşir.
        foreach (var stat in new[] { StatType.Damage, StatType.Toughness, StatType.Speed })
        {
            Assert.Equal(hero.StatValue(stat) * Fixed.FromPercent(80), injured.StatValue(stat));
            Assert.Contains(StatModifier.Multiplier(stat, Fixed.FromPercent(80)), injured.Modifiers());
        }

        Assert.InRange(injured.Power().Raw, healthy.Raw * 8 / 10 - 3, healthy.Raw * 8 / 10 + 3);
        var second = Plan(0, 30, 311, injured).Run();
        Assert.Equal(injured.Power(), second.Plan.TeamPower);
        Assert.False(second.IsDefeated);
        var healed = second.ReturningTeam()[0];
        Assert.False(healed.IsInjured);

        // 3. sefer: tam güç.
        Assert.Equal(healthy, healed.Power());
        Assert.Equal(healthy, Plan(0, 30, 312, healed).TeamPower);
    }

    [Fact]
    public void Injury_CanTurnAWinIntoADefeat()
    {
        // Kat 1 zorluğu 25: Hunter 28 kazanır, yaralı Hunter 22.4 yenilir.
        Assert.False(Plan(0, 30, 313, Member(1, HeroClass.Hunter)).EndsInDefeat);
        var plan = Plan(0, 30, 313, Member(1, HeroClass.Hunter, injured: true));
        Assert.Equal(Fixed.FromRatio(224, 10), plan.TeamPower);
        Assert.True(plan.EndsInDefeat);
        Assert.Equal(8, plan.MinutesUntilDefeat); // ⌊10 × 22.4 / 25⌋
    }

    [Fact]
    public void ReturningTeam_KeepsTheAncestorTraceOfEquipment()
    {
        var gear = Drop(0, 10).WithTraceRead(); // ata izi (soz_0001), okunmuş
        var end = Plan(0, 10, 314, Member(2, HeroClass.Hunter, false, gear)).Run();
        var item = Assert.Single(end.ReturningTeam()[0].Equipment);
        Assert.Same(gear, item); // iz değişmez, ikinci iz eklenmez
        Assert.Equal(ItemTraceKind.Ancestor, item.Trace!.Value.Kind);
        Assert.Equal(new GlossaryId("soz_0001"), item.Trace!.Value.Ancestor);
        Assert.False(item.HasUnreadTrace);

        // Yenilgide de (Kat 9) aynı.
        var defeated = Plan(2, 10, 315, Member(2, HeroClass.Hunter, false, gear)).Run();
        Assert.True(defeated.IsDefeated);
        Assert.Same(gear, Assert.Single(defeated.ReturningTeam()[0].Equipment));
    }

    [Fact]
    public void ReturningTeam_WritesTheHeroTraceOnATracelessItem_AndTheFirstHeroStays()
    {
        var bare = ItemGeneratorTests.Traceless(P.Layers[0]);
        Assert.False(bare.HasTrace);

        // 1. sefer: izsiz eşya hero_0002 ile döner, onun izini alır (okunmamış).
        var first = Plan(0, 10, 316, Member(2, HeroClass.Hunter, false, bare)).Run();
        var carried = Assert.Single(first.ReturningTeam()[0].Equipment);
        Assert.Equal(bare.Id, carried.Id);
        Assert.Equal(ItemTraceKind.Hero, carried.Trace!.Value.Kind);
        Assert.Equal(new HeroId("hero_0002"), carried.Trace!.Value.Hero);
        Assert.True(carried.HasUnreadTrace);
        Assert.False(bare.HasTrace); // girdi değişmedi

        // 2. sefer: aynı eşya başka bir kahramanla (hero_0003) döner; ilk kahramanın izi kalır.
        var second = Plan(0, 10, 317, Member(3, HeroClass.Wolf, false, carried.WithTraceRead())).Run();
        var again = Assert.Single(second.ReturningTeam()[0].Equipment);
        Assert.Equal(new HeroId("hero_0002"), again.Trace!.Value.Hero);
        Assert.False(again.HasUnreadTrace); // okunmuş iz yeniden okunmamış olmaz
    }

    // ---- Doğrulama ----

    [Fact]
    public void InvalidPlans_AreRejected()
    {
        var blade = Drop(0, 10);
        var other = Drop(0, 1); // Weapon
        Assert.Throws<ArgumentException>(() => Member(1, HeroClass.Hunter, false, blade, other)); // aynı yuva
        Assert.Throws<ArgumentException>(() => Plan(0, 10, 1, Member(1, HeroClass.Hunter), Member(1, HeroClass.Wolf)));
        Assert.Throws<ArgumentException>(() => Plan(0, 10, 1, Member(1, HeroClass.Hunter, false, blade), Member(2, HeroClass.Wolf, false, blade)));
        Assert.Throws<ArgumentException>(() => Plan(0, 10, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Plan(0, 0, 1, Member(1, HeroClass.Hunter)));
        var foreign = ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath)).Layers[0];
        Assert.Throws<ArgumentException>(() =>
            new ExpeditionPlan(P, foreign, new[] { Member(1, HeroClass.Hunter) }, 10, Depth.Zero, Sefer(1), Fixed.One));
        Assert.Throws<ArgumentOutOfRangeException>(() => Plan(0, 10, 1, Member(1, HeroClass.Hunter)).Start().Advance(-1));
    }
}
