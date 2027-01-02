using ErlikBorcu.Core.Barks;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Tests;

public class BarkEngineTests
{
    private const string Trigger = "on_hub_enter";

    private static readonly BarkSeed Seed = new(0x0123456789ABCDEFUL);

    private static readonly GlossaryEntry Crow = new(BarkEngine.Crow, "the Black Crow", GlossaryKind.Character, "Test.", null);

    private static readonly GlossaryEntry Goldblack = new(new GlossaryId("soz_0012"), "Goldblack", GlossaryKind.Ancestor, "Test.", null);

    /// <summary>Dilimin tetikleyicileri (F3-03).</summary>
    private static readonly string[] SliceTriggers =
    {
        "on_hub_enter", "on_expedition_return", "on_item_melt", "on_item_reroll", "on_deep_start_risk", "on_hero_death",
        "on_boss_win", "on_boss_loss", "on_door_arrival",
    };

    private static readonly Lazy<ContentPack> RealPack = new(() => ContentPack.Load(ContentPackTests.RealPackBytes.Value));

    // ---- Kademe → hitap ve ton ----

    [Theory]
    [InlineData(0, BarkAddress.Er, BarkTone.Normal)]
    [InlineData(20, BarkAddress.Er, BarkTone.Normal)]
    [InlineData(25, BarkAddress.Er, BarkTone.Normal)]
    [InlineData(26, BarkAddress.Erlik, BarkTone.Normal)]
    [InlineData(60, BarkAddress.Erlik, BarkTone.Normal)]
    [InlineData(61, BarkAddress.Master, BarkTone.Normal)]
    [InlineData(85, BarkAddress.Master, BarkTone.Normal)]
    [InlineData(86, BarkAddress.Master, BarkTone.Low)]
    [InlineData(100, BarkAddress.Master, BarkTone.Low)]
    public void Tier_GivesTheAddressAndTone(int blackening, BarkAddress address, BarkTone tone)
    {
        var crow = BlackeningTiers.AddressOf(BlackeningTiers.TierOf(blackening));

        Assert.Equal(address, BarkEngine.AddressOf(crow));
        Assert.Equal(tone, BarkEngine.ToneOf(crow));
    }

    [Fact]
    public void LowVoice_GivesTheSameLineAsMaster_OnlyTheToneDiffers()
    {
        var lines = new[] { Line(1, "hitap==master"), Line(2, "hitap==master"), Line(3, "hitap==master") };

        for (var fire = 0; fire < 50; fire++)
        {
            var history = Fired(fire);
            var master = BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.Master), history, Seed);
            var low = BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.MasterLowVoice), history, Seed);

            Assert.Equal(master.Line!.Id, low.Line!.Id);
            Assert.Equal(BarkTone.Normal, master.Tone);
            Assert.Equal(BarkTone.Low, low.Tone);
        }
    }

    [Fact]
    public void AddressIsTheOnlyInput_FirstGenerationBackToEr_NeedsNothingElse()
    {
        // İlk kuşak 20'yle başlar ve adı verildikten sonra Crow yine "Er" der: motor yalnızca hitabı görür.
        var lines = new[] { Line(1, "hitap==er"), Line(2, "hitap==erlik") };
        var crow = BlackeningTiers.AddressOf(BlackeningTiers.TierOf(20));

        var result = BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(crow), BarkHistory.Empty, Seed);

        Assert.Equal("rep_0001", result.Line!.Id.Value);
    }

    // ---- Hitap ----

    [Theory]
    [InlineData(CrowAddress.Er, "rep_0001")]
    [InlineData(CrowAddress.Erlik, "rep_0002")]
    [InlineData(CrowAddress.Master, "rep_0003")]
    [InlineData(CrowAddress.MasterLowVoice, "rep_0003")]
    public void OnlyTheAddressesLines_AreCandidates(CrowAddress address, string expected)
    {
        var lines = new[] { Line(1, "hitap==er"), Line(2, "hitap==erlik"), Line(3, "hitap==master") };

        var candidates = BarkEngine.Candidates(lines, BarkEngine.Crow, Trigger, Context(address), BarkHistory.Empty);

        Assert.Equal(new[] { expected }, candidates.Select(c => c.Id.Value));
    }

    [Theory]
    [InlineData(CrowAddress.Er)]
    [InlineData(CrowAddress.Erlik)]
    [InlineData(CrowAddress.Master)]
    [InlineData(CrowAddress.MasterLowVoice)]
    public void AnyLine_MatchesEveryAddress(CrowAddress address)
    {
        var lines = new[] { Line(1, ""), Line(2, "hitap==er") };

        var candidates = BarkEngine.Candidates(lines, BarkEngine.Crow, Trigger, Context(address), BarkHistory.Empty);

        Assert.Contains(candidates, c => c.Id.Value == "rep_0001");
        Assert.Equal(address == CrowAddress.Er, candidates.Any(c => c.Id.Value == "rep_0002"));
    }

    // ---- Sessizlik ----

    [Fact]
    public void NoLineForTheAddress_IsSilent_NeverAnotherAddressesLine()
    {
        var lines = new[] { Line(1, "hitap==erlik"), Line(2, "hitap==master") };

        for (var fire = 0; fire < 20; fire++)
        {
            var result = BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.Er), Fired(fire), Seed);

            Assert.True(result.IsSilent);
            Assert.Null(result.Line);
        }
    }

    [Fact]
    public void UnknownTrigger_OtherSpeaker_AndZeroWeight_AreSilent()
    {
        Assert.True(BarkEngine.Select(new[] { Line(1, "") }, BarkEngine.Crow, "on_unknown", Context(CrowAddress.Er), BarkHistory.Empty, Seed).IsSilent);
        Assert.True(BarkEngine.Select(new[] { Line(1, "", speaker: Goldblack) }, BarkEngine.Crow, Trigger, Context(CrowAddress.Er),
            BarkHistory.Empty, Seed).IsSilent);
        Assert.True(BarkEngine.Select(new[] { Line(1, "", weight: 0) }, BarkEngine.Crow, Trigger, Context(CrowAddress.Er),
            BarkHistory.Empty, Seed).IsSilent);
        Assert.True(BarkEngine.Select(Array.Empty<Bark>(), BarkEngine.Crow, Trigger, Context(CrowAddress.Er), BarkHistory.Empty, Seed).IsSilent);
    }

    [Fact]
    public void SilentFire_StillCountsAsAFire()
    {
        var result = BarkEngine.Select(Array.Empty<Bark>(), BarkEngine.Crow, Trigger, Context(CrowAddress.Er), BarkHistory.Empty, Seed);

        Assert.Equal(1, result.History.FiresOf(Trigger));
        Assert.Empty(result.History.Shown);
    }

    // ---- Satış (kural 16) ----

    [Fact]
    public void SalesLine_IsNeverGivenToCrow()
    {
        var lines = new[] { Line(1, "", tags: new[] { "kural16", Bark.SalesTag }, weight: 1000), Line(2, "", weight: 1) };

        for (var fire = 0; fire < 500; fire++)
        {
            var result = BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.Er), Fired(fire), Seed);
            Assert.Equal("rep_0002", result.Line!.Id.Value);
        }

        var onlySales = new[] { Line(1, "", tags: new[] { Bark.SalesTag }) };
        Assert.True(BarkEngine.Select(onlySales, BarkEngine.Crow, Trigger, Context(CrowAddress.Er), BarkHistory.Empty, Seed).IsSilent);
    }

    [Fact]
    public void AnotherSpeakersLine_IsNeverGivenToCrow()
    {
        var lines = new[] { Line(1, "", speaker: Goldblack, weight: 1000), Line(2, "", weight: 1) };

        for (var fire = 0; fire < 200; fire++)
        {
            Assert.Equal("rep_0002",
                BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.Er), Fired(fire), Seed).Line!.Id.Value);
        }
    }

    // ---- Koşullar ----

    [Fact]
    public void Conditions_FilterOnFacts_AndAMissingFactDoesNotHold()
    {
        var lines = new[]
        {
            Line(1, "hitap==er&reroll_sayisi<=9"),
            Line(2, "hitap==er&reroll_sayisi>=10&reroll_sayisi<=20"),
            Line(3, "hitap==er&reroll_sayisi>=21"),
            Line(4, "derin==1&yarali_sayisi>0"),
            Line(5, "kat!=2"),
        };

        Assert.Equal(new[] { "rep_0001", "rep_0005" }, Ids(lines, Facts(("kat", 1), ("reroll_sayisi", 0))));
        Assert.Equal(new[] { "rep_0001", "rep_0005" }, Ids(lines, Facts(("kat", 1), ("reroll_sayisi", 9))));
        Assert.Equal(new[] { "rep_0002", "rep_0005" }, Ids(lines, Facts(("kat", 1), ("reroll_sayisi", 10))));
        Assert.Equal(new[] { "rep_0002", "rep_0005" }, Ids(lines, Facts(("kat", 1), ("reroll_sayisi", 20))));
        Assert.Equal(new[] { "rep_0003", "rep_0005" }, Ids(lines, Facts(("kat", 1), ("reroll_sayisi", 21))));
        Assert.Equal(new[] { "rep_0004", "rep_0005" }, Ids(lines, Facts(("kat", 1), ("derin", 1), ("yarali_sayisi", 2))));
        Assert.Equal(new[] { "rep_0005" }, Ids(lines, Facts(("kat", 1), ("derin", 1), ("yarali_sayisi", 0))));
        Assert.Empty(Ids(lines, Facts(("kat", 2))));

        // Olgu hiç verilmediyse o olguya bakan koşul tutmaz; "kat!=2" de tutmaz.
        Assert.Empty(Ids(lines, Facts()));
    }

    [Theory]
    [InlineData("", null, 0)]
    [InlineData("hitap==er", BarkAddress.Er, 0)]
    [InlineData(" hitap == master & kat >= 3 ", BarkAddress.Master, 1)]
    [InlineData("olu_sayisi>=1", null, 1)]
    [InlineData("hitap==erlik&derin==1&inis_sayisi<2", BarkAddress.Erlik, 2)]
    public void Parse_ReadsTheAddressAndClauses(string text, BarkAddress? address, int clauses)
    {
        var condition = BarkConditions.Parse(text);

        Assert.Equal(address, condition.Address);
        Assert.Equal(clauses, condition.Clauses.Count);
    }

    [Theory]
    [InlineData("hitap==efendim")]
    [InlineData("hitap!=er")]
    [InlineData("hitap==er&hitap==erlik")]
    [InlineData("karalik>=50")]
    [InlineData("kat==ikinci")]
    [InlineData("kat")]
    [InlineData("kat==")]
    [InlineData("hitap==er&")]
    public void Parse_RejectsBadConditions(string text)
    {
        Assert.Throws<FormatException>(() => BarkConditions.Parse(text));
    }

    [Fact]
    public void FactKeys_HaveNoBlackeningNumber()
    {
        Assert.Equal(new[] { "kat", "derin", "reroll_sayisi", "yarali_sayisi", "olu_sayisi", "inis_sayisi" }, BarkConditions.FactKeys);
        Assert.DoesNotContain(BarkConditions.FactKeys, k => k.Contains("kara", StringComparison.Ordinal));
    }

    // ---- Bekleme ----

    [Fact]
    public void TriggerCooldown_SameLineIsNotRepeatedWithinNTriggers()
    {
        // Üç satır, her biri 2 tetiklenme bekler: her üç ardışık tetiklenmede üç farklı satır çıkmalı, hiç sessiz kalmamalı.
        var lines = new[] { Line(1, "", cooldownTriggers: 2), Line(2, "", cooldownTriggers: 2), Line(3, "", cooldownTriggers: 2) };
        var shown = Run(lines, 300, BarkHistory.Empty, Seed);

        Assert.DoesNotContain(null, shown);
        for (var i = 2; i < shown.Count; i++)
        {
            Assert.Equal(3, new[] { shown[i], shown[i - 1], shown[i - 2] }.Distinct().Count());
        }
    }

    [Fact]
    public void TriggerCooldown_LineComesBackAfterNTriggers()
    {
        var lines = new[] { Line(1, "", cooldownTriggers: 2) };

        Assert.Equal(new[] { "rep_0001", null, null, "rep_0001", null, null, "rep_0001" }, Run(lines, 7, BarkHistory.Empty, Seed));
    }

    [Fact]
    public void TriggerCooldown_CountsOnlyItsOwnTrigger()
    {
        var lines = new[] { Line(1, "", cooldownTriggers: 1) };
        var first = BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.Er), BarkHistory.Empty, Seed);
        var other = BarkEngine.Select(lines, BarkEngine.Crow, "on_item_melt", Context(CrowAddress.Er), first.History, Seed);

        Assert.NotNull(first.Line);
        Assert.True(BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.Er), other.History, Seed).IsSilent);
    }

    [Fact]
    public void ZeroCooldown_AllowsTheSameLineNextTime()
    {
        var lines = new[] { Line(1, "") };

        Assert.All(Run(lines, 5, BarkHistory.Empty, Seed), id => Assert.Equal("rep_0001", id));
    }

    [Fact]
    public void SecondsCooldown_UsesTheCallersServerClock()
    {
        var lines = new[] { Line(1, "", cooldownSeconds: 3600) };
        var history = BarkHistory.Empty;

        var at0 = BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.Er, now: 10_000), history, Seed);
        var at1 = BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.Er, now: 13_599), at0.History, Seed);
        var at2 = BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.Er, now: 13_600), at1.History, Seed);

        Assert.NotNull(at0.Line);
        Assert.True(at1.IsSilent);
        Assert.NotNull(at2.Line);
        Assert.Equal(new BarkShown(2, 13_600), at2.History.Shown[at2.Line!.Id]);
    }

    // ---- Belirlenimcilik ----

    [Fact]
    public void SameSeedAndHistory_GiveTheSameLines()
    {
        var lines = Enumerable.Range(1, 8).Select(i => Line(i, "", weight: i, cooldownTriggers: i % 3)).ToArray();

        var a = Run(lines, 200, BarkHistory.Empty, Seed);
        var b = Run(lines, 200, BarkHistory.Empty, Seed);
        var c = Run(lines, 200, BarkHistory.Empty, new BarkSeed(Seed.Value + 1));

        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
    }

    [Fact]
    public void LineOrderInTheTable_DoesNotChangeThePick()
    {
        var lines = Enumerable.Range(1, 8).Select(i => Line(i, "", weight: i)).ToArray();

        Assert.Equal(Run(lines, 100, BarkHistory.Empty, Seed), Run(lines.Reverse().ToArray(), 100, BarkHistory.Empty, Seed));
    }

    [Fact]
    public void RestoredHistory_GivesTheSameNextLine()
    {
        var lines = Enumerable.Range(1, 6).Select(i => Line(i, "", cooldownTriggers: 2, cooldownSeconds: i * 10)).ToArray();
        var history = BarkHistory.Empty;
        for (var i = 0; i < 17; i++)
        {
            history = BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.Er, now: i * 7), history, Seed).History;
        }

        var restored = new BarkHistory(history.Triggers.ToArray(), history.Shown.ToArray());
        var direct = Run(lines, 30, history, Seed);
        var fromCache = Run(lines, 30, restored, Seed);

        Assert.Equal(direct, fromCache);
    }

    [Fact]
    public void PickSeed_FollowsTheTree()
    {
        var expected = SeedHash.H(Seed.Value, SeedTag.Pick, BarkEngine.TriggerKey(Trigger), 7);

        Assert.Equal(new XorShift128Plus(expected).NextULong(), BarkEngine.RandomFor(Seed, Trigger, 7).NextULong());
        Assert.NotEqual(BarkEngine.TriggerKey("on_hub_enter"), BarkEngine.TriggerKey("on_expedition_return"));

        // SHA-256("on_hub_enter") ilk 8 bayt, büyük uçtan: başka dilde yeniden kurulabilsin diye sabit.
        var sha = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Trigger));
        Assert.Equal(System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(sha), BarkEngine.TriggerKey(Trigger));
    }

    [Fact]
    public void WeightDistribution_Over10000Picks_IsWithinRange()
    {
        var lines = new[] { Line(1, "", weight: 10), Line(2, "", weight: 30), Line(3, "", weight: 60) };
        var counts = new Dictionary<string, int>();

        for (var fire = 0; fire < 10_000; fire++)
        {
            var id = BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.Er), Fired(fire), Seed).Line!.Id.Value;
            counts[id] = counts.TryGetValue(id, out var n) ? n + 1 : 1;
        }

        // Beklenen 1000 / 3000 / 6000; sınır ±5σ (σ = √(n·p·(1-p))).
        AssertNear(counts["rep_0001"], 1000, 150);
        AssertNear(counts["rep_0002"], 3000, 230);
        AssertNear(counts["rep_0003"], 6000, 245);
    }

    // ---- Gerçek paket ----

    [Fact]
    public void RealPack_EverySliceTrigger_HasAtLeastFiveLinesPerAddress()
    {
        var crowLines = RealPack.Value.Barks.Where(b => b.Speaker.Id == BarkEngine.Crow && !b.IsSales).ToArray();

        foreach (var trigger in SliceTriggers)
        {
            foreach (var address in new[] { BarkAddress.Er, BarkAddress.Erlik, BarkAddress.Master })
            {
                var count = crowLines.Count(b => b.Trigger == trigger && b.Conditions.MatchesAddress(address));
                Assert.True(count >= 5, $"{trigger} / {address}: {count} satır");
            }
        }
    }

    [Fact]
    public void RealPack_HasNoSalesLineForCrow_AndPlaceholdersAreMarked()
    {
        var crowLines = RealPack.Value.Barks.Where(b => b.Speaker.Id == BarkEngine.Crow).ToArray();

        Assert.DoesNotContain(crowLines, b => b.IsSales);
        Assert.All(crowLines.Where(b => b.CanonTags.Contains("ph")), b => Assert.StartsWith("[PH] ", b.Text));
    }

    [Theory]
    [InlineData(CrowAddress.Er, "er")]
    [InlineData(CrowAddress.Erlik, "erlik")]
    [InlineData(CrowAddress.Master, "master")]
    [InlineData(CrowAddress.MasterLowVoice, "master")]
    public void RealPack_HubEnter_SpeaksInTheAddress(CrowAddress address, string label)
    {
        var history = BarkHistory.Empty;
        for (var i = 0; i < 30; i++)
        {
            var result = BarkEngine.SelectCrow(RealPack.Value, "on_hub_enter", Context(address, now: i), history, Seed);
            Assert.NotNull(result.Line);
            Assert.Contains($" · {label} · ", result.Line!.Text);
            history = result.History;
        }
    }

    [Fact]
    public void RealPack_Reroll_MovesFromMockeryToUnease()
    {
        string[] Texts(long rerolls) => Enumerable.Range(0, 40)
            .Select(fire => BarkEngine.SelectCrow(RealPack.Value, "on_item_reroll",
                Context(CrowAddress.Er, facts: Facts(("reroll_sayisi", rerolls))), Fired(fire, "on_item_reroll"), Seed).Line!.Text)
            .Distinct().ToArray();

        Assert.All(Texts(1), t => Assert.EndsWith("kaderi dövmeye alay", t));
        Assert.All(Texts(15), t => Assert.EndsWith("alay azalır", t));
        Assert.All(Texts(25), t => Assert.EndsWith("tedirginlik", t));
    }

    // ---- Reroll tonu (F3-06) ----

    [Theory]
    [InlineData(1, RerollTone.Mocking)]
    [InlineData(9, RerollTone.Mocking)]
    [InlineData(10, RerollTone.Waning)]
    [InlineData(20, RerollTone.Waning)]
    [InlineData(21, RerollTone.Uneasy)]
    [InlineData(500, RerollTone.Uneasy)]
    public void RerollTone_Bands(long rerolls, RerollTone tone)
    {
        Assert.Equal(tone, RerollTones.Of(rerolls));
        Assert.Equal(tone, RerollTones.Parse(RerollTones.Name(tone)));
    }

    [Fact]
    public void RerollTone_IsAskedAfterAReroll() => Assert.Throws<ArgumentOutOfRangeException>(() => RerollTones.Of(0));

    /// <summary>
    /// İstemci sayacı görmez, bandın ilk değerini olgu olarak geçer. Bu, her sayıda gerçek paketin <c>on_item_reroll</c>
    /// koşullarıyla aynı satırları seçmeli; tablo eşikleri değişirse burası kırılır.
    /// </summary>
    [Fact]
    public void RealPack_RerollToneFact_SelectsTheSameLinesAsTheCount()
    {
        foreach (var address in new[] { CrowAddress.Er, CrowAddress.Erlik, CrowAddress.Master })
        {
            for (long rerolls = 1; rerolls <= 60; rerolls++)
            {
                var exact = Candidates(address, rerolls);
                var banded = Candidates(address, RerollTones.Fact(RerollTones.Of(rerolls)));
                Assert.NotEmpty(exact);
                Assert.Equal(exact, banded);
            }
        }

        string[] Candidates(CrowAddress address, long fact) => BarkEngine
            .Candidates(RealPack.Value.Barks, BarkEngine.Crow, "on_item_reroll", Context(address, facts: Facts(("reroll_sayisi", fact))),
                BarkHistory.Empty)
            .Select(b => b.Id.Value).ToArray();
    }

    // ---- Yardımcılar ----

    private static Bark Line(int n, string condition, GlossaryEntry? speaker = null, int weight = 10, int cooldownSeconds = 0,
        int cooldownTriggers = 0, string[]? tags = null, string trigger = Trigger) =>
        new(new BarkId($"rep_{n:D4}"), speaker ?? Crow, trigger, condition, BarkConditions.Parse(condition), weight, cooldownSeconds,
            cooldownTriggers, $"Test {n}.", tags ?? new[] { "kural8" });

    private static BarkContext Context(CrowAddress address, long now = 0, IReadOnlyDictionary<string, long>? facts = null) =>
        new(address, facts, now);

    private static IReadOnlyDictionary<string, long> Facts(params (string Key, long Value)[] facts) =>
        facts.ToDictionary(f => f.Key, f => f.Value);

    private static BarkHistory Fired(long fires, string trigger = Trigger) =>
        new(new[] { new KeyValuePair<string, long>(trigger, fires) }, Array.Empty<KeyValuePair<BarkId, BarkShown>>());

    private static string[] Ids(IEnumerable<Bark> lines, IReadOnlyDictionary<string, long> facts) =>
        BarkEngine.Candidates(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.Er, facts: facts), BarkHistory.Empty)
            .Select(c => c.Id.Value).ToArray();

    private static List<string?> Run(IReadOnlyList<Bark> lines, int fires, BarkHistory history, BarkSeed seed)
    {
        var shown = new List<string?>();
        for (var i = 0; i < fires; i++)
        {
            var result = BarkEngine.Select(lines, BarkEngine.Crow, Trigger, Context(CrowAddress.Er, now: i), history, seed);
            shown.Add(result.Line?.Id.Value);
            history = result.History;
        }

        return shown;
    }

    private static void AssertNear(int actual, int expected, int tolerance) =>
        Assert.True(Math.Abs(actual - expected) <= tolerance, $"{actual}, beklenen {expected} ± {tolerance}");
}
