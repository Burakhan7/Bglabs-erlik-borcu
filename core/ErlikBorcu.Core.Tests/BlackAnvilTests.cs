using ErlikBorcu.Core.Anvil;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Tests;

public class BlackAnvilTests
{
    private const ulong KolValue = 20261222;

    private static readonly Lazy<ContentPack> Pack = new(() => ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath)));

    private static ContentPack P => Pack.Value;

    private static readonly KolSeed Kol = new(KolValue);

    private static BlackAnvil Anvil => new(P);

    private static ItemInstance Drop(int layer, ulong minute) =>
        new ItemGenerator(P).Generate(P.Layers[layer], Kol.Gen(0).Descent(0).Sefer(1).Minute(minute).CreateRandom());

    /// <summary>Sunucudaki gibi: reroll_seed = H(kol, REROLL, item_id, reroll_sayısı).</summary>
    private static XorShift128Plus RerollRng(ItemInstance item) => Kol.Reroll(item.Id.Value, (ulong)item.RerollCount).CreateRandom();

    private static RerollResult RerollOnce(ItemInstance item, IReadOnlyCollection<AffixId>? locks = null) =>
        Anvil.Reroll(item, RerollRng(item), locks);

    private static string Line(RerollResult r) =>
        $"{r.Item.RerollCount}|{ItemGeneratorTests.Describe(r.Item)}|cost={r.Cost}|" +
        (r.Events.Count == 0 ? "-" : string.Join(",", r.Events.Select(e => e.Kind.ToString())));

    // ---- Python referansı (tools/reference/anvil_ref.py), F1-11 için ----

    [Fact]
    public void ReferenceVector_RerollsAndMelts()
    {
        var expected = new[]
        {
            "melt=75|f9a0bf46c869a960|Ancestral|Armor|item_0002|set_0001|soz_0001|affix_0003=24858,affix_0002=84404,affix_0005=59785",
            "1|f9a0bf46c869a960|Ancestral|Armor|item_0002|set_0001|soz_0001|affix_0002=56929,affix_0003=29247,affix_0005=52837|cost=50|-",
            "2|f9a0bf46c869a960|Ancestral|Armor|item_0002|set_0001|soz_0001|affix_0003=26134,affix_0002=41883,affix_0005=50482|cost=50|-",
            "3|f9a0bf46c869a960|Ancestral|Armor|item_0002|set_0001|soz_0001|affix_0003=36775,affix_0002=71024,affix_0005=49094|cost=50|-",
            "melt=30|27334a64c7e22990|Epic|Weapon|item_0005|-|soz_0001|affix_0001=35677,affix_0005=54209,affix_0004=149658",
            "1|27334a64c7e22990|Epic|Weapon|item_0005|-|soz_0001|affix_0001=30786,affix_0004=175663,affix_0005=24201|cost=25|-",
            "2|27334a64c7e22990|Epic|Weapon|item_0005|-|soz_0001|affix_0001=64593,affix_0005=51983,affix_0004=247800|cost=25|-",
            "3|27334a64c7e22990|Epic|Weapon|item_0005|-|soz_0001|affix_0004=207072,affix_0001=78012,affix_0005=37232|cost=25|-",
            "melt=5|5fe2ea83fe622fbe|Wrought|Weapon|-|-|soz_0001|affix_0004=170683",
            "1|5fe2ea83fe622fbe|Wrought|Weapon|-|-|soz_0001|affix_0005=26996|cost=4|-",
            "2|5fe2ea83fe622fbe|Wrought|Weapon|-|-|soz_0001|affix_0001=72636|cost=4|-",
            "3|5fe2ea83fe622fbe|Wrought|Weapon|-|-|soz_0001|affix_0001=69623|cost=4|-",
            "melt=54|afbb3457d8de45f1|Epic|Ring|-|-|soz_0002|affix_0001=52199,affix_0005=42276,affix_0003=21523",
            "1|afbb3457d8de45f1|Epic|Ring|-|-|soz_0002|affix_0005=38253,affix_0001=33897,affix_0003=19335|cost=25|-",
            "2|afbb3457d8de45f1|Epic|Ring|-|-|soz_0002|affix_0001=79623,affix_0003=36846,affix_0007=50000|cost=25|-",
            "3|afbb3457d8de45f1|Epic|Ring|-|-|soz_0002|affix_0003=25938,affix_0001=39392,affix_0005=34554|cost=25|-",
            "lock=affix_0005|1|27334a64c7e22990|Epic|Weapon|item_0005|-|soz_0001|affix_0001=30786,affix_0005=54209,affix_0004=175663|cost=25|-",
            "events_at=[21]|25|65a4457e75862244|Ancestral|Ring|item_0004|set_0002|soz_0002|affix_0005=43686,affix_0001=53086,affix_0003=26276|cost=50|-",
        };

        var actual = new List<string>();
        foreach (var (layer, minute) in new[] { (0, 2336UL), (0, 10UL), (0, 1UL), (1, 0UL) })
        {
            var item = Drop(layer, minute);
            actual.Add($"melt={Anvil.Melt(item).Embers}|{ItemGeneratorTests.Describe(item)}");
            for (var i = 0; i < 3; i++)
            {
                var r = RerollOnce(item);
                actual.Add(Line(r));
                item = r.Item;
            }
        }

        var epic = Drop(0, 10);
        var locked = epic.Affixes[1].Affix.Id;
        actual.Add($"lock={locked}|" + Line(RerollOnce(epic, new[] { locked })));

        var ring = Drop(1, 31);
        var fired = new List<int>();
        RerollResult last = null!;
        for (var i = 0; i < 25; i++)
        {
            last = RerollOnce(ring);
            if (last.Events.Count > 0)
            {
                fired.Add(last.Item.RerollCount);
            }

            ring = last.Item;
        }

        actual.Add($"events_at=[{string.Join(", ", fired)}]|" +
                   $"{ring.RerollCount}|{ItemGeneratorTests.Describe(ring)}|cost={last.Cost}|-");

        Assert.Equal(expected, actual);
    }

    // ---- Reroll determinizmi ----

    [Fact]
    public void SameItemIdAndCount_GiveTheSameResult_AndRetryingWithoutAdvancingIsIdempotent()
    {
        var item = Drop(0, 10);
        var first = RerollOnce(item);
        var again = RerollOnce(item); // sayaç ilerlemedi: uygulamayı kapatıp açmak gibi
        var fromOtherPack = new BlackAnvil(ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath)))
            .Reroll(item, RerollRng(item));

        Assert.Equal(ItemGeneratorTests.Describe(first.Item), ItemGeneratorTests.Describe(again.Item));
        Assert.Equal(ItemGeneratorTests.Describe(first.Item), ItemGeneratorTests.Describe(fromOtherPack.Item));
        Assert.Equal(0, item.RerollCount); // girdi değişmedi
        Assert.Equal(1, first.Item.RerollCount);
        Assert.Same(item, first.Before);

        // Bir sonraki reroll farklı yapraktan (sayaç 1) gelir.
        var second = RerollOnce(first.Item);
        Assert.NotEqual(ItemGeneratorTests.Describe(first.Item), ItemGeneratorTests.Describe(second.Item));
        Assert.Equal(2, second.Item.RerollCount);
    }

    [Fact]
    public void RerollSeed_IsTheSeedTreeLeaf()
    {
        var item = Drop(1, 31);
        var leaf = SeedHash.H(KolValue, SeedTag.Reroll, item.Id.Value, 0UL);
        Assert.Equal(new RerollSeed(leaf), Kol.Reroll(item.Id.Value, 0));
        Assert.Equal(
            ItemGeneratorTests.Describe(RerollOnce(item).Item),
            ItemGeneratorTests.Describe(Anvil.Reroll(item, new XorShift128Plus(leaf)).Item));
    }

    [Fact]
    public void Reroll_KeepsIdentityRarityBaseSlotTracesAndHeirloom_AndRedrawsAffixes()
    {
        var anvil = Anvil;
        var rng = new XorShift128Plus(7);
        var g = new ItemGenerator(P);
        var changed = 0;
        for (var i = 0; i < 3000; i++)
        {
            var item = g.Generate(P.Layers[i % 3], rng).WithHeroTrace(new HeroId("hero_0001"));
            if (i % 5 == 0)
            {
                item = item.AsHeirloom();
            }

            if (!anvil.CanReroll(item))
            {
                Assert.Equal(Rarity.Common, item.Rarity);
                continue;
            }

            var r = anvil.Reroll(item, new XorShift128Plus((ulong)i + 1));
            var after = r.Item;
            Assert.Equal(item.Id, after.Id);
            Assert.Equal(item.Rarity, after.Rarity);
            Assert.Same(item.BaseItem, after.BaseItem);
            Assert.Equal(item.Slot, after.Slot);
            Assert.Equal(item.SetId, after.SetId);
            Assert.Equal(item.SourceLayer, after.SourceLayer);
            Assert.Equal(item.Traces, after.Traces);
            Assert.Equal(item.IsHeirloom, after.IsHeirloom);
            Assert.Equal(item.Affixes.Count, after.Affixes.Count);
            Assert.Equal(after.Affixes.Count, after.Affixes.Select(a => a.Affix.Id).Distinct().Count());
            Assert.All(after.Affixes, a => Assert.InRange(a.Value, a.Affix.ValueMin, a.Affix.ValueMax));
            Assert.All(after.Affixes, a => Assert.Contains(after.Slot, a.Affix.AllowedSlots));
            Assert.Equal(AnvilBalance.RerollCost(item.Rarity), r.Cost);
            changed += item.Affixes.SequenceEqual(after.Affixes) ? 0 : 1;
        }

        Assert.True(changed > 1000);
    }

    [Fact]
    public void Common_CannotBeRerolled()
    {
        var common = FindRarity(Rarity.Common);
        Assert.False(Anvil.CanReroll(common));
        Assert.Throws<InvalidOperationException>(() => Anvil.Reroll(common, new XorShift128Plus(1)));
    }

    [Fact]
    public void RerollCount_SurvivesOtherChanges()
    {
        var item = RerollOnce(RerollOnce(Drop(0, 10)).Item).Item;
        Assert.Equal(2, item.WithHeroTrace(new HeroId("hero_0002")).WithTracesRead().AsHeirloom().RerollCount);
        Assert.Equal(2, item.ForSuccession(1).RerollCount);
    }

    // ---- Karalık olayı ----

    [Fact]
    public void ExcessiveReroll_OnlyOnThe21stReroll()
    {
        var item = Drop(0, 2336);
        for (var n = 1; n <= 40; n++)
        {
            var r = RerollOnce(item);
            Assert.Equal(n, r.Item.RerollCount);
            if (n == 21)
            {
                var e = Assert.Single(r.Events);
                Assert.Equal(AnvilEventKind.ExcessiveReroll, e.Kind);
                Assert.Equal(item.Id, e.Item);
            }
            else
            {
                Assert.Empty(r.Events); // 20. ve öncesi yok; 22. ve sonrası da yok
            }

            item = r.Item;
        }
    }

    [Fact]
    public void ExcessiveReroll_RepeatingThe21stRerollDoesNotAdvance()
    {
        // 21. reroll'u (sayaç 20) iki kez çağırmak aynı olayı verir; olayı uygulamak ve sayacı yazmak sunucunun tek
        // işlemidir (F2-05), yani olay eşya başına bir kez sayılır.
        var item = Drop(0, 2336);
        for (var n = 0; n < 20; n++)
        {
            item = RerollOnce(item).Item;
        }

        Assert.Equal(RerollOnce(item).Events, RerollOnce(item).Events);
        Assert.Single(RerollOnce(item).Events);
    }

    // ---- Kuşak sayacı ----

    [Fact]
    public void GenerationRerolls_CountsAndCrossesFiveHundred()
    {
        var item = Drop(0, 10);
        var tally = GenerationRerolls.Empty;
        for (var i = 0; i < 500; i++)
        {
            var r = RerollOnce(item);
            tally = tally.Record(r);
            item = r.Item;
        }

        Assert.Equal(500, tally.Total);
        Assert.False(tally.ExceedsFatesmithThreshold); // "500'den fazla"
        var more = tally.Record(RerollOnce(item));
        Assert.Equal(501, more.Total);
        Assert.True(more.ExceedsFatesmithThreshold);
        Assert.Equal(500, tally.Total); // değişmez
        Assert.Equal(0, GenerationRerolls.Empty.Total);
        Assert.Equal(more, GenerationRerolls.FromTotal(501));
        Assert.Same(GenerationRerolls.Empty, GenerationRerolls.FromTotal(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => GenerationRerolls.FromTotal(-1));
    }

    // ---- Kilitli affix (Kırık Kalıp için yer) ----

    [Fact]
    public void LockedAffix_StaysInPlace_WithItsValue_AndIsNotRedrawn()
    {
        var anvil = Anvil;
        var g = new ItemGenerator(P);
        var rng = new XorShift128Plus(17);
        var checkedItems = 0;
        for (var i = 0; i < 2000; i++)
        {
            var item = g.Generate(P.Layers[i % 2], rng);
            if (item.Affixes.Count < 2)
            {
                continue;
            }

            var index = i % item.Affixes.Count;
            var locked = item.Affixes[index];
            var after = anvil.Reroll(item, new XorShift128Plus((ulong)i), new[] { locked.Affix.Id }).Item;
            Assert.Equal(locked, after.Affixes[index]);
            Assert.Single(after.Affixes, a => a.Affix.Id == locked.Affix.Id);
            Assert.Equal(item.Affixes.Count, after.Affixes.Count);
            checkedItems++;
        }

        Assert.True(checkedItems > 100);
    }

    [Fact]
    public void Locks_AreValidated_AndEmptyByDefault()
    {
        var anvil = Anvil;
        var item = Drop(0, 10);
        var noLock = anvil.Reroll(item, RerollRng(item));
        Assert.Equal(ItemGeneratorTests.Describe(noLock.Item),
            ItemGeneratorTests.Describe(anvil.Reroll(item, RerollRng(item), Array.Empty<AffixId>()).Item));

        var id = item.Affixes[0].Affix.Id;
        Assert.Throws<ArgumentException>(() => anvil.Reroll(item, RerollRng(item), new[] { id, id }));
        Assert.Throws<ArgumentException>(() => anvil.Reroll(item, RerollRng(item), new[] { new AffixId("affix_0006") }));

        var all = item.Affixes.Select(a => a.Affix.Id).ToArray();
        Assert.False(anvil.CanReroll(item, all));
        Assert.Throws<InvalidOperationException>(() => anvil.Reroll(item, RerollRng(item), all));
    }

    // ---- Eritme ----

    [Fact]
    public void MeltEmbers_ComeFromTheTable_ForEveryRarityAndLayer()
    {
        var anvil = Anvil;
        var table = AnvilBalance.MeltTable();
        Assert.Equal(9, table.Count);
        Assert.All(table, row => Assert.Equal(5, row.Count));
        Assert.Equal(new[] { 2, 5, 12, 30, 75 }, table[0]);
        Assert.Equal(new[] { 4, 9, 22, 54, 135 }, table[4]);
        Assert.Equal(new[] { 5, 13, 31, 78, 195 }, table[8]);

        var g = new ItemGenerator(P);
        var rng = new XorShift128Plus(23);
        var seen = new HashSet<(int, Rarity)>();
        for (var i = 0; i < 200_000 && seen.Count < 14; i++) // Kat 9'da Ancestral yok: 3·5 − 1
        {
            var layer = P.Layers[i % 3];
            var item = g.Generate(layer, rng);
            var melt = anvil.Melt(item);
            Assert.Equal(table[layer.Order - 1][(int)item.Rarity], melt.Embers);
            Assert.Equal(AnvilBalance.MeltEmbers(layer.Order, item.Rarity), anvil.MeltValue(item));
            seen.Add((layer.Order, item.Rarity));
        }

        Assert.Equal(14, seen.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => AnvilBalance.MeltEmbers(0, Rarity.Common));
        Assert.Throws<ArgumentOutOfRangeException>(() => AnvilBalance.MeltEmbers(10, Rarity.Common));
    }

    [Fact]
    public void Melt_IsPure_DestroysTheItem_AndAcceptsEveryKindOfItem()
    {
        var anvil = Anvil;
        var piece = Drop(0, 2336); // set parçası, okunmamış iz
        var heirloom = Drop(0, 1).WithTracesRead().AsHeirloom();
        var rerolled = RerollOnce(Drop(0, 10)).Item;

        foreach (var item in new[] { piece, heirloom, rerolled, piece.ForSuccession(2) })
        {
            var before = ItemGeneratorTests.Describe(item);
            var r = anvil.Melt(item);
            Assert.True(r.ItemDestroyed);
            Assert.Same(item, r.Item);
            Assert.Equal(item.Id, r.ItemId);
            Assert.True(r.Embers > 0);
            Assert.Equal(r.Embers, anvil.Melt(item).Embers); // saf: tekrar aynı
            Assert.Equal(before, ItemGeneratorTests.Describe(item));
        }

        Assert.Equal(AnvilBalance.MeltEmbers(1, Rarity.Ancestral), anvil.Melt(piece).Embers);
    }

    [Fact]
    public void RerollCosts_ComeFromTheTable()
    {
        Assert.Equal(new long[] { 0, 4, 10, 25, 50 }, Enum.GetValues<Rarity>().Select(AnvilBalance.RerollCost).ToArray());
        Assert.Equal(25, Anvil.RerollCost(Drop(0, 10)));
    }

    private static ItemInstance FindRarity(Rarity rarity)
    {
        var g = new ItemGenerator(P);
        var rng = new XorShift128Plus(3);
        while (true)
        {
            var item = g.Generate(P.Layers[0], rng);
            if (item.Rarity == rarity)
            {
                return item;
            }
        }
    }
}
