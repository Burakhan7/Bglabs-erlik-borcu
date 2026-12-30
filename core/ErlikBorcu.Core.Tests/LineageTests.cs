using System.Reflection;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Stats;
using ErlikBorcu.Core.Trust;

namespace ErlikBorcu.Core.Tests;

public class LineageTests
{
    private static BlackeningOccurrence Occurrence(BlackeningEvent kind, string subject) => kind switch
    {
        BlackeningEvent.MeltFallenHero => BlackeningOccurrence.MeltFallenHero(new HeroId(subject)),
        BlackeningEvent.BuryFallenHero => BlackeningOccurrence.BuryFallenHero(new HeroId(subject)),
        BlackeningEvent.LieToHero => BlackeningOccurrence.LieToHero(new HeroId(subject)),
        BlackeningEvent.ExcessiveReroll => BlackeningOccurrence.ExcessiveReroll(new ItemInstanceId(Convert.ToUInt64(subject, 16))),
        BlackeningEvent.FullAncestorSet => BlackeningOccurrence.FullAncestorSet(new SetId(subject)),
        BlackeningEvent.Floor3Sacrifice => BlackeningOccurrence.Floor3Sacrifice,
        BlackeningEvent.Floor3Refusal => BlackeningOccurrence.Floor3Refusal,
        BlackeningEvent.Floor6Bargain => BlackeningOccurrence.Floor6Bargain,
        BlackeningEvent.BlackMaidenStoryCompleted => BlackeningOccurrence.BlackMaidenStoryCompleted(new LayerId(subject)),
        BlackeningEvent.WriteTheName => BlackeningOccurrence.WriteTheName(new LayerId(subject)),
        BlackeningEvent.RememberTheName => BlackeningOccurrence.RememberTheName(new LayerId(subject)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static BlackeningOccurrence Sample(BlackeningEvent kind) => Occurrence(kind, kind switch
    {
        BlackeningEvent.MeltFallenHero or BlackeningEvent.BuryFallenHero or BlackeningEvent.LieToHero => "hero_0001",
        BlackeningEvent.ExcessiveReroll => "0000000000000001",
        BlackeningEvent.FullAncestorSet => "set_0001",
        _ => "kat_0001",
    });

    private static Blackening Apply(Blackening b, BlackeningOccurrence o, BlackeningOutcome expected)
    {
        var next = b.Apply(o, out var outcome);
        Assert.Equal(expected, outcome);
        return next;
    }

    // ---- Python referansı (tools/reference/lineage_ref.py) ----

    [Fact]
    public void ReferenceVector_EventSequence()
    {
        var lines = new List<string>();

        // Karalık: üç kuşak.
        var script = new List<(string Kind, string Subject)>
        {
            ("LieToHero", "hero_0001"), ("LieToHero", "hero_0001"), ("ExcessiveReroll", "0000000000000005"), ("ExcessiveReroll", "0000000000000005"),
            ("FullAncestorSet", "set_0001"), ("FullAncestorSet", "set_0001"), ("MeltFallenHero", "hero_0002"),
            ("BuryFallenHero", "hero_0002"), ("Floor3Sacrifice", ""), ("Floor3Refusal", ""), ("Floor6Bargain", ""),
            ("MeltFallenHero", "hero_0003"), ("RememberTheName", "kat_0001"), ("WriteTheName", "kat_0001"),
            ("RememberTheName", "kat_0001"), ("WriteTheName", "kat_0001"), ("BlackMaidenStoryCompleted", "kat_0002"),
            ("Floor6Bargain", ""), ("FullAncestorSet", "set_0002"), ("FullAncestorSet", "set_0003"),
        };
        script.AddRange(Enumerable.Range(4, 5).Select(n => ("MeltFallenHero", $"hero_{n:D4}")));
        script.AddRange(Enumerable.Repeat(("LieToHero", "hero_0001"), 8));
        script.AddRange(new[]
        {
            ("NextGeneration", "TellTheTruth"), ("RememberTheName", "kat_0001"), ("RememberTheName", "kat_0001"),
            ("WriteTheName", "kat_0002"), ("RememberTheName", "kat_0002"), ("BuryFallenHero", "hero_0002"),
            ("FullAncestorSet", "set_0001"), ("ExcessiveReroll", "0000000000000005"), ("BuryFallenHero", "hero_0009"),
            ("Floor3Refusal", ""), ("BlackMaidenStoryCompleted", "kat_0002"), ("Floor3Sacrifice", ""),
            ("NextGeneration", "PayTheDebt"), ("RememberTheName", "kat_0002"), ("RememberTheName", "kat_0001"),
        });

        var b = Blackening.FirstGeneration();
        foreach (var (kind, subject) in script)
        {
            var before = b.Value;
            if (kind == "NextGeneration")
            {
                b = b.NextGeneration(Enum.Parse<HeirLetter>(subject));
                lines.Add($"{b.Generation}|NextGeneration:{subject}|-|{before}|{b.Value}|{b.Tier}");
                continue;
            }

            var occurrence = Occurrence(Enum.Parse<BlackeningEvent>(kind), subject);
            b = b.Apply(occurrence, out var outcome);
            lines.Add($"{b.Generation}|{occurrence}|{outcome}|{before}|{b.Value}|{b.Tier}");
        }

        // Ysolde.
        var ysolde = YsoldeTrust.NotYetArrived;
        var ysoldeScript = new List<string>
        {
            "HeroBuried", "Arrive", "AnswerQuestion", "AnswerQuestion", "AnswerQuestion", "HeroMelted", "HeroMelted", "HeroMelted",
            "ListenToYsoldeAtFloor7", "ListenToCrowAtFloor7",
        };
        ysoldeScript.AddRange(Enumerable.Repeat("HeroBuried", 20));
        foreach (var e in ysoldeScript)
        {
            string outcome;
            if (e == "Arrive")
            {
                ysolde = ysolde.Arrive();
                outcome = "-";
            }
            else
            {
                ysolde = ysolde.Apply(Enum.Parse<YsoldeTrustEvent>(e), out var o);
                outcome = o.ToString();
            }

            lines.Add($"{e}|{outcome}|{ysolde.Value}|{ysolde.Answers}|{ysolde.BurialsSinceArrival}");
        }

        // Bir kahraman.
        var trust = HeroTrust.None;
        var heroScript = Enumerable.Repeat(HeroTrustEvent.RestScene, 6)
            .Concat(new[] { HeroTrustEvent.ToldLie, HeroTrustEvent.ToldTruth, HeroTrustEvent.BossVictory })
            .Concat(Enumerable.Repeat(HeroTrustEvent.ToldLie, 6));
        foreach (var e in heroScript)
        {
            trust = trust.Apply(e);
            lines.Add($"{e}|{trust.Value}|{trust.StatMultiplier.Raw}");
        }

        var expected = File.ReadAllLines(Path.Combine(Repo.Root, "core", "ErlikBorcu.Core.Tests", "TestData", "lineage-vector.txt"));
        Assert.Equal(expected, lines);
    }

    // ---- Karalık: tablo, sınırlar, "bir kez" ----

    [Theory]
    [InlineData(BlackeningEvent.MeltFallenHero, 4)]
    [InlineData(BlackeningEvent.BuryFallenHero, -3)]
    [InlineData(BlackeningEvent.LieToHero, 2)]
    [InlineData(BlackeningEvent.ExcessiveReroll, 1)]
    [InlineData(BlackeningEvent.FullAncestorSet, 5)]
    [InlineData(BlackeningEvent.Floor3Sacrifice, 10)]
    [InlineData(BlackeningEvent.Floor3Refusal, -10)]
    [InlineData(BlackeningEvent.Floor6Bargain, 15)]
    [InlineData(BlackeningEvent.BlackMaidenStoryCompleted, -5)]
    [InlineData(BlackeningEvent.WriteTheName, -2)]
    public void EachRow_AppliesItsCanonDelta_AndIsLogged(BlackeningEvent kind, int delta)
    {
        var first = Blackening.FirstGeneration();
        Assert.Equal(20, first.Value);
        Assert.Equal(delta, Blackening.DeltaOf(kind));

        var after = Apply(first, Sample(kind), BlackeningOutcome.Applied);
        Assert.Equal(20 + delta, after.Value);
        var change = Assert.Single(after.Log);
        Assert.Equal((kind, delta, 20, 20 + delta), (change.Occurrence.Kind, change.Delta, change.Before, change.After));
        Assert.Empty(first.Log); // değişmez
    }

    [Fact]
    public void RememberTheName_IsMinusTwo_OnlyInLaterGenerations_OncePerGeneration()
    {
        var name = new LayerId("kat_0004");
        var b = Apply(Blackening.FirstGeneration(), BlackeningOccurrence.WriteTheName(name), BlackeningOutcome.Applied);
        Assert.True(b.IsNameWritten(name));
        b = Apply(b, BlackeningOccurrence.RememberTheName(name), BlackeningOutcome.NotAvailable); // aynı kuşak
        b = Apply(b, BlackeningOccurrence.RememberTheName(new LayerId("kat_0005")), BlackeningOutcome.NotAvailable); // yazılmamış

        var second = b.NextGeneration(HeirLetter.PayTheDebt);
        Assert.True(second.IsNameWritten(name)); // ad kuşakla silinmez
        var remembered = Apply(second, BlackeningOccurrence.RememberTheName(name), BlackeningOutcome.Applied);
        Assert.Equal(30 - 2, remembered.Value);
        Apply(remembered, BlackeningOccurrence.RememberTheName(name), BlackeningOutcome.AlreadyApplied);

        var third = remembered.NextGeneration(HeirLetter.PayTheDebt);
        Assert.Equal(28, Apply(third, BlackeningOccurrence.RememberTheName(name), BlackeningOutcome.Applied).Value); // yeni kuşakta yine
        Apply(third, BlackeningOccurrence.WriteTheName(name), BlackeningOutcome.AlreadyApplied); // ad başına bir kez, soy boyunca
    }

    [Fact]
    public void Value_IsClampedBetweenZeroAndHundred()
    {
        var b = Blackening.FirstGeneration();
        for (var i = 0; i < 50; i++)
        {
            b = Apply(b, BlackeningOccurrence.LieToHero(new HeroId("hero_0001")), BlackeningOutcome.Applied);
        }

        Assert.Equal(100, b.Value);
        Assert.Equal(BlackeningTier.Abyss, b.Tier);
        var last = b.Log[^1];
        Assert.Equal((2, 100, 100), (last.Delta, last.Before, last.After)); // kanon deltası kaydedilir, değer sıkışır

        var low = Blackening.FirstGeneration().NextGeneration(HeirLetter.TellTheTruth);
        Assert.Equal(10, low.Value);
        low = Apply(low, BlackeningOccurrence.Floor3Refusal, BlackeningOutcome.Applied);
        Assert.Equal(0, low.Value);
        low = Apply(low, BlackeningOccurrence.BuryFallenHero(new HeroId("hero_0002")), BlackeningOutcome.Applied);
        Assert.Equal(0, low.Value);
        Assert.Equal((-3, 0, 0), (low.Log[^1].Delta, low.Log[^1].Before, low.Log[^1].After));
    }

    [Fact]
    public void ExcessiveReroll_IsPerItem_NotPerBaseItem()
    {
        // Aynı taban eşyadan iki ayrı eşya: her biri kendi 21. reroll'unda +1 alır.
        var drops = Enumerable.Range(0, 200).Select(m => ExpeditionTests.Drop(0, (ulong)m)).ToArray();
        var pair = drops.Where(d => d.BaseItem != null).GroupBy(d => d.BaseItem!.Id).First(g => g.Count() > 1).Take(2).ToArray();
        var (first, second) = (pair[0], pair[1]);
        Assert.Equal(first.BaseItem!.Id, second.BaseItem!.Id);
        Assert.NotEqual(first.Id, second.Id);
        var b = Blackening.FirstGeneration();
        b = Apply(b, BlackeningOccurrence.ExcessiveReroll(first.Id), BlackeningOutcome.Applied);
        b = Apply(b, BlackeningOccurrence.ExcessiveReroll(first.Id), BlackeningOutcome.AlreadyApplied);
        b = Apply(b, BlackeningOccurrence.ExcessiveReroll(second.Id), BlackeningOutcome.Applied);
        Assert.Equal(22, b.Value);
        Assert.Equal(first.Id.ToString(), b.Log[0].Occurrence.Subject);
    }

    [Fact]
    public void OnceRules_GiveZeroDeltaTheSecondTime()
    {
        var hero = new HeroId("hero_0007");
        var item = new ItemInstanceId(3);
        var set = new SetId("set_0002");
        var b = Blackening.FirstGeneration();
        b = Apply(b, BlackeningOccurrence.ExcessiveReroll(item), BlackeningOutcome.Applied);
        b = Apply(b, BlackeningOccurrence.ExcessiveReroll(item), BlackeningOutcome.AlreadyApplied);
        b = Apply(b, BlackeningOccurrence.ExcessiveReroll(new ItemInstanceId(4)), BlackeningOutcome.Applied); // başka eşya
        b = Apply(b, BlackeningOccurrence.FullAncestorSet(set), BlackeningOutcome.Applied);
        b = Apply(b, BlackeningOccurrence.FullAncestorSet(set), BlackeningOutcome.AlreadyApplied);  // çıkarıp yeniden giymek
        b = Apply(b, BlackeningOccurrence.BuryFallenHero(hero), BlackeningOutcome.Applied);
        b = Apply(b, BlackeningOccurrence.MeltFallenHero(hero), BlackeningOutcome.AlreadyApplied);  // bir ölüye tek karar
        b = Apply(b, BlackeningOccurrence.Floor3Refusal, BlackeningOutcome.Applied);
        b = Apply(b, BlackeningOccurrence.Floor3Sacrifice, BlackeningOutcome.AlreadyApplied);       // Kat 3 kuşakta bir kez
        b = Apply(b, BlackeningOccurrence.Floor6Bargain, BlackeningOutcome.Applied);
        b = Apply(b, BlackeningOccurrence.Floor6Bargain, BlackeningOutcome.AlreadyApplied);
        b = Apply(b, BlackeningOccurrence.LieToHero(hero), BlackeningOutcome.Applied);
        b = Apply(b, BlackeningOccurrence.LieToHero(hero), BlackeningOutcome.Applied);              // yalanın sınırı yok
        Assert.Equal(20 + 1 + 1 + 5 - 3 - 10 + 15 + 2 + 2, b.Value);
        Assert.Equal(8, b.Log.Count); // yalnızca uygulananlar günlükte

        // Yeni kuşak: set ve Kat 3/6 yeniden açılır; eşya ve ölü kararları soy boyunca kalır.
        var next = b.NextGeneration(HeirLetter.PayTheDebt);
        Assert.Empty(next.Log);
        Apply(next, BlackeningOccurrence.FullAncestorSet(set), BlackeningOutcome.Applied);
        Apply(next, BlackeningOccurrence.Floor3Sacrifice, BlackeningOutcome.Applied);
        Apply(next, BlackeningOccurrence.ExcessiveReroll(item), BlackeningOutcome.AlreadyApplied);
        Apply(next, BlackeningOccurrence.MeltFallenHero(hero), BlackeningOutcome.AlreadyApplied);
    }

    [Fact]
    public void HeirLetter_SetsTheNextGenerationsStart()
    {
        var first = Blackening.FirstGeneration();
        Assert.Equal(1, first.Generation);
        Assert.Equal((2, 30), (first.NextGeneration(HeirLetter.PayTheDebt).Generation, first.NextGeneration(HeirLetter.PayTheDebt).Value));
        Assert.Equal(10, first.NextGeneration(HeirLetter.TellTheTruth).Value);
    }

    // ---- Kademeler ----

    [Theory]
    [InlineData(0, BlackeningTier.Er)]
    [InlineData(25, BlackeningTier.Er)]
    [InlineData(26, BlackeningTier.Erlik)]
    [InlineData(60, BlackeningTier.Erlik)]
    [InlineData(61, BlackeningTier.Master)]
    [InlineData(85, BlackeningTier.Master)]
    [InlineData(86, BlackeningTier.Abyss)]
    [InlineData(100, BlackeningTier.Abyss)]
    public void TierBoundaries(int value, BlackeningTier tier) => Assert.Equal(tier, BlackeningTiers.TierOf(value));

    [Fact]
    public void TierMapsToCrowAddressAndMirror_AndOutOfRangeThrows()
    {
        Assert.Equal(new[] { CrowAddress.Er, CrowAddress.Erlik, CrowAddress.Master, CrowAddress.MasterLowVoice },
            Enum.GetValues<BlackeningTier>().Select(BlackeningTiers.AddressOf));
        Assert.Equal(new[] { MirrorFace.OwnFace, MirrorFace.AnvilSoot, MirrorFace.FathersLines, MirrorFace.UnknownFace },
            Enum.GetValues<BlackeningTier>().Select(BlackeningTiers.MirrorOf));
        Assert.Throws<ArgumentOutOfRangeException>(() => BlackeningTiers.TierOf(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => BlackeningTiers.TierOf(101));
    }

    [Fact]
    public void Tiers_AreReversible()
    {
        var b = Blackening.FirstGeneration();
        Assert.Equal((BlackeningTier.Er, CrowAddress.Er, MirrorFace.OwnFace), (b.Tier, b.CrowAddress, b.MirrorFace));
        b = Apply(b, BlackeningOccurrence.Floor3Sacrifice, BlackeningOutcome.Applied); // 30
        Assert.Equal(BlackeningTier.Erlik, b.Tier);
        b = Apply(b, BlackeningOccurrence.BuryFallenHero(new HeroId("hero_0001")), BlackeningOutcome.Applied); // 27
        b = Apply(b, BlackeningOccurrence.BuryFallenHero(new HeroId("hero_0002")), BlackeningOutcome.Applied); // 24
        Assert.Equal((BlackeningTier.Er, CrowAddress.Er, MirrorFace.OwnFace), (b.Tier, b.CrowAddress, b.MirrorFace));
    }

    [Fact]
    public void TheNumber_IsNotOnAnyPublicSurface()
    {
        // F2-07 sunucu uçlarını test edecek; çekirdekte Karalık sayısı ve günlüğü yalnızca internal.
        var type = typeof(Blackening);
        var publicProperties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).OrderBy(n => n);
        Assert.Equal(new[] { "CrowAddress", "Generation", "MirrorFace", "Tier" }, publicProperties);
        Assert.DoesNotContain(type.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static), f => f.FieldType == typeof(int));
        Assert.False(typeof(Blackening).Assembly.GetType("ErlikBorcu.Core.Lineage.BlackeningChange")!.IsPublic);
        Assert.Null(typeof(BlackeningTiers).GetMethod("TierOf", BindingFlags.Public | BindingFlags.Static));
        Assert.All(type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => !m.IsSpecialName),
            m => Assert.NotEqual(typeof(int), m.ReturnType));
    }

    // ---- Ysolde'nin güveni ----

    [Fact]
    public void Ysolde_AtMostTwoAnswersPerGeneration_FloorZero_CountsOnlyAfterArrival()
    {
        var y = YsoldeTrust.NotYetArrived;
        for (var i = 0; i < 10; i++)
        {
            y = y.Apply(YsoldeTrustEvent.HeroBuried, out var before);
            Assert.Equal(YsoldeTrustOutcome.NotArrived, before);
        }

        y = y.Arrive();
        Assert.Equal((0, 0), (y.Value, y.BurialsSinceArrival)); // gelmeden gömülenler sayılmaz

        y = y.Apply(YsoldeTrustEvent.HeroMelted, out _);
        Assert.Equal(0, y.Value); // 0'ın altına düşmez
        y = y.Apply(YsoldeTrustEvent.AnswerQuestion, out _).Apply(YsoldeTrustEvent.AnswerQuestion, out _);
        y = y.Apply(YsoldeTrustEvent.AnswerQuestion, out var third);
        Assert.Equal(YsoldeTrustOutcome.AlreadyApplied, third);
        Assert.Equal(2, y.Value);

        var crow = y.Apply(YsoldeTrustEvent.ListenToCrowAtFloor7, out _);
        Assert.Equal(2, crow.Value); // Crow'u dinleyen almaz
        crow.Apply(YsoldeTrustEvent.ListenToYsoldeAtFloor7, out var late);
        Assert.Equal(YsoldeTrustOutcome.AlreadyApplied, late);

        y = y.Apply(YsoldeTrustEvent.ListenToYsoldeAtFloor7, out _); // 4
        for (var i = 0; i < 4; i++)
        {
            y = y.Apply(YsoldeTrustEvent.HeroBuried, out _);
        }

        Assert.Equal(4, y.Value);
        y = y.Apply(YsoldeTrustEvent.HeroBuried, out _);
        Assert.True(y.IsFull); // 5. gömme
        Assert.Same(y, y.Arrive());
    }

    // ---- Kahraman güveni ve savaş çarpanı ----

    [Fact]
    public void HeroTrust_IsZeroToFive()
    {
        Assert.Equal(0, HeroTrust.None.Value);
        Assert.Equal(0, HeroTrust.None.Apply(HeroTrustEvent.ToldLie).Value);
        Assert.Equal(5, new HeroTrust(5).Apply(HeroTrustEvent.RestScene).Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => new HeroTrust(6));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HeroTrust(-1));
        Assert.Equal(Fixed.One, HeroTrust.None.StatMultiplier);
        Assert.Equal(3, new HeroTrust(3).UnlockedStoryLines);
    }

    [Fact]
    public void TrustMultiplier_IsAppliedToEveryStat_AfterInjury()
    {
        var plain = new ExpeditionMember(new HeroId("hero_0001"), HeroClass.Hunter, Array.Empty<Items.ItemInstance>(), true);
        var trusted = new ExpeditionMember(new HeroId("hero_0001"), HeroClass.Hunter, Array.Empty<Items.ItemInstance>(), true, new HeroTrust(5));
        foreach (var stat in new[] { StatType.Damage, StatType.Toughness, StatType.Speed })
        {
            // Çarpanlar küçükten büyüğe: önce 0.8, sonra 1.1.
            Assert.Equal(plain.StatValue(stat) * Fixed.FromPercent(110), trusted.StatValue(stat));
        }

        Assert.Equal(plain.Modifiers().Count, new ExpeditionMember(new HeroId("hero_0001"), HeroClass.Hunter,
            Array.Empty<Items.ItemInstance>(), true, HeroTrust.None).Modifiers().Count); // güven 0: çarpan eklenmez
    }

    [Fact]
    public void TrustZero_LeavesTheExpeditionAndBossVectorsUnchanged()
    {
        var pack = ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath));
        var kol = new KolSeed(20261222);
        ExpeditionMember M(int h, HeroClass c, HeroTrust t) => new(new HeroId($"hero_{h:D4}"), c, Array.Empty<Items.ItemInstance>(), false, t);

        // F1-06 vektörünün 5. seferi ve F1-09 vektörünün 1. savaşı, güven açıkça 0 verilerek.
        var plan = new ExpeditionPlan(pack, pack.Layers[2],
            new[] { M(1, HeroClass.Vanguard, HeroTrust.None), M(2, HeroClass.Hunter, HeroTrust.None), M(3, HeroClass.Shaman, HeroTrust.None), M(4, HeroClass.Wolf, HeroTrust.None) },
            120, Depth.Zero, kol.Gen(0).Descent(0).Sefer(204), Fixed.One);
        Assert.Equal("112000000|7|7|21|0|e3b0c44298fc1c14|189|70|0|1|1111", ExpeditionTests.Line(plan.Run()));

        var team = new[] { M(1, HeroClass.Vanguard, HeroTrust.None), M(2, HeroClass.Hunter, HeroTrust.None), M(3, HeroClass.Shaman, HeroTrust.None), M(4, HeroClass.Wolf, HeroTrust.None) };
        var initial = BattleState.Create(BattleBalance.For(pack.Bosses[0]), team, Fixed.One);
        var seed = kol.Gen(0).Descent(0).Boss(1, 0);
        var replay = BattleReplay.Run(seed, initial, AutoPlayer.Play(seed, initial));
        Assert.StartsWith("6947201b6372e393", replay.Result!.Hash);

        // Güven 5 aynı seferi değiştirir (çarpan gerçekten girer).
        var trusted = new ExpeditionPlan(pack, pack.Layers[2],
            new[] { M(1, HeroClass.Vanguard, new HeroTrust(5)), M(2, HeroClass.Hunter, new HeroTrust(5)), M(3, HeroClass.Shaman, new HeroTrust(5)), M(4, HeroClass.Wolf, new HeroTrust(5)) },
            120, Depth.Zero, kol.Gen(0).Descent(0).Sefer(204), Fixed.One);
        Assert.Equal(plan.TeamPower * Fixed.FromPercent(110), trusted.TeamPower);
        Assert.True(new BattleState[] { BattleState.Create(BattleBalance.For(pack.Bosses[0]), new[] { M(1, HeroClass.Hunter, new HeroTrust(5)) }, Fixed.One) }
            .Single().Heroes[0].Damage > BattleState.Create(BattleBalance.For(pack.Bosses[0]), new[] { M(1, HeroClass.Hunter, HeroTrust.None) }, Fixed.One).Heroes[0].Damage);
        Assert.Equal(new HeroTrust(5), replay.Result.ReturningTeam[0].Trust.Apply(HeroTrustEvent.BossVictory).Apply(HeroTrustEvent.RestScene)
            .Apply(HeroTrustEvent.RestScene).Apply(HeroTrustEvent.RestScene).Apply(HeroTrustEvent.RestScene));
    }
}
