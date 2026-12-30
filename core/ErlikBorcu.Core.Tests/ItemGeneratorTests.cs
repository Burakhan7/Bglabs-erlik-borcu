using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Stats;

namespace ErlikBorcu.Core.Tests;

public class ItemGeneratorTests
{
    internal static readonly string TestPackPath = Path.Combine(Repo.Root, "core", "ErlikBorcu.Core.Tests", "TestData", "item-pack.json");

    private static readonly Lazy<string> TestJson = new(() => File.ReadAllText(TestPackPath));

    private static readonly Lazy<ContentPack> Pack = new(() => ContentPack.Load(TestJson.Value));

    private static ContentPack P => Pack.Value;

    private static ItemGenerator Generator => new(P);

    private static Layer L(int index) => P.Layers[index];

    // ---- Python referansı (tools/reference/item_generation_ref.py), F1-11 için ----

    [Fact]
    public void ReferenceVector_TenItems()
    {
        // (kat, dakika): kol 20261222, kuşak 0, iniş 0, sefer 1. 4. ve 5. eşya aynı yapraktan (dakika 0) farklı
        // katlarda üretildi: aynı RNG durumu aynı kimliği verir. Oyunda bir yaprak tek kez kullanılır.
        var vector = new (int Layer, ulong Minute, string Expected)[]
        {
            (0, 2336, "f9a0bf46c869a960|Ancestral|Armor|item_0002|set_0001|soz_0001|affix_0003=24858,affix_0002=84404,affix_0005=59785"),
            (1, 31, "65a4457e75862244|Ancestral|Ring|item_0004|set_0002|soz_0002|affix_0003=33614,affix_0001=60801,affix_0005=39736"),
            (0, 10, "27334a64c7e22990|Epic|Weapon|item_0005|-|soz_0001|affix_0001=35677,affix_0005=54209,affix_0004=149658"),
            (2, 0, "afbb3457d8de45f1|Epic|Armor|item_0006|-|soz_0003|affix_0003=16834,affix_0002=95664,affix_0005=45358"),
            (1, 0, "afbb3457d8de45f1|Epic|Ring|-|-|soz_0002|affix_0001=52199,affix_0005=42276,affix_0003=21523"),
            (0, 1, "5fe2ea83fe622fbe|Wrought|Weapon|-|-|soz_0001|affix_0004=170683"),
            (1, 2, "9c6e83704c2ee8a5|Common|Ring|-|-|soz_0002|"),
            (2, 3, "0c4818fe8bb65a6f|Wrought|Weapon|-|-|soz_0003|affix_0005=20467"),
            (0, 4, "2be672a3d3cd0429|Common|Weapon|-|-|soz_0001|"),
            (2, 5, "6f369287d1bf3f46|Epic|Armor|item_0006|-|soz_0003|affix_0003=34209,affix_0002=98851,affix_0005=59704"),
        };

        var generator = Generator;
        var sefer = new KolSeed(20261222).Gen(0).Descent(0).Sefer(1);
        foreach (var (layer, minute, expected) in vector)
        {
            Assert.Equal(expected, Describe(generator.Generate(L(layer), sefer.Minute(minute).CreateRandom())));
        }
    }

    // ---- Determinizm ----

    [Fact]
    public void SameRngState_GivesTheSameThousandItems()
    {
        var a = new XorShift128Plus(777);
        var b = XorShift128Plus.FromState(new XorShift128Plus(777).State);

        var hashA = HashOf(Generator, a, 1000);
        var hashB = HashOf(new ItemGenerator(ContentPack.Load(TestJson.Value)), b, 1000);

        Assert.Equal(hashA, hashB);
        Assert.Equal(a.State, b.State);
        Assert.NotEqual(hashA, HashOf(Generator, new XorShift128Plus(778), 1000));
    }

    [Fact]
    public void SameRngState_GivesTheSameId_DifferentStatesDifferentIds()
    {
        var sefer = new KolSeed(1).Gen(0).Descent(0).Sefer(0);
        var g = Generator;

        Assert.Equal(g.Generate(L(0), sefer.Minute(5).CreateRandom()).Id, g.Generate(L(0), sefer.Minute(5).CreateRandom()).Id);
        var ids = Enumerable.Range(0, 2000).Select(m => g.Generate(L(m % 3), sefer.Minute((ulong)m).CreateRandom()).Id).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
    }

    // ---- Nadirlik dağılımı ----

    [Theory]
    [InlineData(0)] // Kat 1: setin parçaları var
    [InlineData(1)] // Kat 5
    public void RarityDistribution_FollowsTheLayerWeights(int layerIndex)
    {
        const int n = 100_000;
        var layer = L(layerIndex);
        var counts = Count(layer, n);
        var weights = ItemBalance.RarityWeights(layer.Order);

        for (var r = 0; r < 5; r++)
        {
            AssertWithinSixSigma(n, weights[r], weights.Sum(), counts[r], ((Rarity)r).ToString());
        }
    }

    [Fact]
    public void AncestralWithoutSetPieces_BecomesEpic()
    {
        // Kat 9'un setinin (set_0003) içerikte parçası yok: Ancestral çıkmaz, ağırlığı Epic'e geçer.
        const int n = 100_000;
        var layer = L(2);
        var counts = Count(layer, n);
        var w = ItemBalance.RarityWeights(layer.Order);

        Assert.Equal(0, counts[(int)Rarity.Ancestral]);
        AssertWithinSixSigma(n, w[3] + w[4], w.Sum(), counts[(int)Rarity.Epic], "Epic + Ancestral");
    }

    // ---- Affix'ler ----

    [Fact]
    public void Affixes_AreInRange_Unique_AllowedForTheSlot_AndCountFollowsRarity()
    {
        var g = Generator;
        var rng = new XorShift128Plus(99);
        var poolSize = new Dictionary<ItemSlot, int>
        {
            // Test paketinde ağırlığı 0 olmayan ve yuvaya uyan affix sayısı.
            [ItemSlot.Weapon] = 3, [ItemSlot.Armor] = 3, [ItemSlot.Ring] = 4,
        };

        for (var i = 0; i < 20_000; i++)
        {
            var item = g.Generate(L(i % 3), rng);
            Assert.Equal(Math.Min(ItemBalance.AffixCount(item.Rarity), poolSize[item.Slot]), item.Affixes.Count);
            Assert.Equal(item.Affixes.Count, item.Affixes.Select(a => a.Affix.Id).Distinct().Count());
            foreach (var a in item.Affixes)
            {
                Assert.InRange(a.Value, a.Affix.ValueMin, a.Affix.ValueMax);
                Assert.Contains(item.Slot, a.Affix.AllowedSlots);
                Assert.True(a.Affix.RarityWeight > 0);
                Assert.NotEqual("affix_0006", a.Affix.Id.Value);
            }

            var even = item.Affixes.Where(a => a.Affix.Id.Value == "affix_0007");
            Assert.All(even, a => Assert.Equal(50_000, a.Value.Raw)); // min = max = %5
        }
    }

    [Fact]
    public void Affixes_ConvertToPercentModifiers()
    {
        var item = Find(i => i.Affixes.Count >= 2);
        var modifiers = item.ToModifiers();

        Assert.Equal(item.Affixes.Count, modifiers.Count);
        for (var i = 0; i < modifiers.Count; i++)
        {
            Assert.Equal(item.Affixes[i].Affix.Stat, modifiers[i].Stat);
            Assert.Equal(ModifierKind.Percent, modifiers[i].Kind);
            Assert.Equal(item.Affixes[i].Value, modifiers[i].Value);
        }

        // StatCalculator'a doğrudan verilebilir: yüzdeler toplanıp bir kez uygulanır.
        var stat = modifiers[0].Stat;
        var percent = item.Affixes.Where(a => a.Affix.Stat == stat).Aggregate(Fixed.Zero, (s, a) => s + a.Value);
        Assert.Equal(Fixed.FromInt(100) * (Fixed.One + percent), StatCalculator.Compute(stat, Fixed.FromInt(100), modifiers));
    }

    // ---- İz ----

    [Fact]
    public void NewDrop_CarriesTheLayersAncestor_Unread()
    {
        var g = Generator;
        var rng = new XorShift128Plus(5);
        foreach (var layer in P.Layers)
        {
            var item = g.Generate(layer, rng);
            var trace = Assert.NotNull(item.Trace); // her eşya tek bir iz taşır
            Assert.Equal(ItemTraceKind.Ancestor, trace.Kind);
            Assert.Equal(layer.Boss.Glossary.Id, trace.Ancestor);
            Assert.False(trace.IsRead);
            Assert.True(item.HasUnreadTrace);
            Assert.Equal(layer.Id, item.SourceLayer);
        }
    }

    [Fact]
    public void HeroTrace_NeverOverwritesAnExistingTrace()
    {
        var maren = new HeroId("hero_0001");
        var drop = Generator.Generate(L(0), new XorShift128Plus(5));
        Assert.Same(drop, drop.WithHeroTrace(maren)); // ata izi kalır, ikinci iz eklenmez
        Assert.Equal(new GlossaryId("soz_0001"), drop.Trace!.Value.Ancestor);

        var read = drop.WithTraceRead();
        Assert.False(read.HasUnreadTrace);
        Assert.Same(read, read.WithTraceRead());
        Assert.Same(read, read.WithHeroTrace(maren)); // okunmuş ata izi de ezilmez
        Assert.True(drop.HasUnreadTrace); // değişmez: eski örnek aynı kaldı
        Assert.Equal(drop.Id, read.Id);
    }

    [Fact]
    public void HeroTrace_IsWrittenOnlyOnATracelessItem_AndTheFirstHeroStays()
    {
        var bare = Traceless(L(0));
        Assert.False(bare.HasTrace);
        Assert.False(bare.HasUnreadTrace);
        Assert.Same(bare, bare.WithTraceRead());

        var maren = new HeroId("hero_0001");
        var carried = bare.WithHeroTrace(maren);
        var trace = carried.Trace!.Value;
        Assert.Equal(ItemTraceKind.Hero, trace.Kind);
        Assert.Equal(maren, trace.Hero);
        Assert.False(trace.IsRead);
        Assert.False(bare.HasTrace); // değişmez

        Assert.Same(carried, carried.WithHeroTrace(new HeroId("hero_0002"))); // ilk kahramanın izi kalır
        Assert.Equal(maren, carried.WithTraceRead().WithHeroTrace(new HeroId("hero_0002")).Trace!.Value.Hero);
    }

    /// <summary>
    /// İzsiz eşya: bugünkü kurallarda Tamu'dan düşen her eşya ata izi taşır, bu yüzden izsiz eşya yalnızca iç
    /// üretim yoluyla kurulur (kural ileride izsiz bir kaynak gelirse diye test ediliyor).
    /// </summary>
    internal static ItemInstance Traceless(Layer layer, ulong id = 0xC0FFEE) =>
        ItemInstance.Create(new ItemInstanceId(id), layer.Id, null, ItemSlot.Ring, Rarity.Common, new List<RolledAffix>(), null, null);

    [Fact]
    public void Heirloom_MarkAndSuccessionTraceChange()
    {
        var item = Generator.Generate(L(1), new XorShift128Plus(8)).WithTraceRead();
        Assert.False(item.IsHeirloom);

        var kept = item.AsHeirloom();
        Assert.True(kept.IsHeirloom);
        Assert.Equal(item.Trace, kept.Trace); // Redescent: iz değişmez
        Assert.Same(kept, kept.AsHeirloom());

        var passed = item.ForSuccession(previousErlikGeneration: 3);
        Assert.True(passed.IsHeirloom);
        var trace = passed.Trace!.Value; // Succession: izi önceki Erlik olur (izi değiştiren tek kural)
        Assert.Equal(ItemTraceKind.Ancestor, trace.Kind);
        Assert.Equal(3, trace.ErlikGeneration);
        Assert.Null(trace.Ancestor);
        Assert.False(trace.IsRead);
        Assert.Equal(item.Id, passed.Id);
        Assert.Equal(item.Affixes, passed.Affixes);
        Assert.Throws<ArgumentOutOfRangeException>(() => item.ForSuccession(-1));
    }

    [Fact]
    public void Journeyman_SkipsSetPiecesHeirloomsEpicsAndUnreadTraces()
    {
        var common = Find(i => i.Rarity == Rarity.Common).WithTraceRead();
        Assert.True(common.JourneymanMayMelt(Rarity.Rare));
        Assert.False(common.JourneymanMayMelt(Rarity.Common)); // seçilen nadirliğin altında değil
        Assert.False(Find(i => i.Rarity == Rarity.Common).JourneymanMayMelt(Rarity.Rare)); // okunmamış iz
        Assert.False(common.AsHeirloom().JourneymanMayMelt(Rarity.Rare));
        Assert.False(Find(i => i.Rarity == Rarity.Epic).WithTraceRead().JourneymanMayMelt(Rarity.Ancestral));
        Assert.False(Find(i => i.IsSetPiece).WithTraceRead().JourneymanMayMelt((Rarity)5));
    }

    // ---- Set parçaları ----

    [Fact]
    public void SetCatalog_GroupsPiecesByTheLayersAncestor()
    {
        var sets = Generator.Sets;
        Assert.Equal(new[] { "set_0001", "set_0002", "set_0003" }, sets.Sets.Select(s => s.Id.Value));
        Assert.Equal(new[] { "item_0001", "item_0002", "item_0003" }, sets.GetSet(new SetId("set_0001")).Pieces.Select(p => p.Id.Value));
        Assert.Single(sets.GetSet(new SetId("set_0002")).Pieces);
        Assert.Empty(sets.ForLayer(L(2)).Pieces);
        Assert.Equal(new GlossaryId("soz_0001"), sets.ForLayer(L(0)).Ancestor.Id);
        Assert.Same(L(0), sets.ForLayer(L(0)).Layer);
        Assert.All(sets.Sets.SelectMany(s => s.Pieces), p => Assert.Equal(Rarity.Ancestral, p.Rarity));
    }

    [Fact]
    public void SetWornBy_NeedsEveryPiece_OnOneHero()
    {
        var g = Generator;
        var rng = new XorShift128Plus(7);
        var pieces = new Dictionary<string, ItemInstance>();
        ItemInstance? plain = null;
        for (var i = 0; i < 100_000 && (pieces.Count < 4 || plain == null); i++)
        {
            var item = g.Generate(L(i % 2), rng);
            if (item.IsSetPiece)
            {
                pieces.TryAdd(item.BaseItem!.Id.Value, item);
            }
            else if (item.Slot == ItemSlot.Ring)
            {
                plain ??= item;
            }
        }

        var set1 = g.Sets.GetSet(new SetId("set_0001"));
        var full = new[] { pieces["item_0001"], pieces["item_0002"], pieces["item_0003"] };
        Assert.True(set1.IsWornBy(full));
        Assert.Equal(new[] { "set_0001" }, g.Sets.WornBy(full).Select(s => s.Id.Value));
        // Eksik parça ya da yüzük yuvasında başka setin parçası: tam değil.
        Assert.False(set1.IsWornBy(full.Take(2)));
        Assert.False(set1.IsWornBy(new[] { pieces["item_0001"], pieces["item_0002"], plain! }));
        var mixed = new[] { pieces["item_0001"], pieces["item_0002"], pieces["item_0004"] };
        Assert.Equal(new[] { "set_0002" }, g.Sets.WornBy(mixed).Select(s => s.Id.Value)); // set_0002'nin tek parçası
        // Parçası olmayan set hiçbir kuşamla giyilmiş sayılmaz.
        Assert.False(g.Sets.GetSet(new SetId("set_0003")).IsWornBy(full));
    }

    [Fact]
    public void AncestralDrops_AreSetPiecesOfTheLayersSet()
    {
        var g = Generator;
        var rng = new XorShift128Plus(11);
        var seen = 0;
        for (var i = 0; i < 30_000; i++)
        {
            var item = g.Generate(L(0), rng);
            Assert.Equal(item.Rarity == Rarity.Ancestral, item.IsSetPiece);
            if (item.IsSetPiece)
            {
                seen++;
                Assert.Equal(new SetId("set_0001"), item.SetId);
                Assert.Equal(item.SetId, item.BaseItem!.SetId);
                Assert.Equal(item.BaseItem.Slot, item.Slot);
            }
        }

        Assert.True(seen > 0);
    }

    [Fact]
    public void SetCollection_TracksDroppedPieces_AndCompletion()
    {
        var sets = Generator.Sets;
        var first = sets.GetSet(new SetId("set_0001"));
        var single = sets.GetSet(new SetId("set_0002"));
        var empty = sets.GetSet(new SetId("set_0003"));

        var c0 = SetCollection.Empty;
        var c1 = c0.WithPiece(first.Id, new ItemId("item_0002"));
        var c2 = c1.WithPiece(first.Id, new ItemId("item_0001")).WithPiece(first.Id, new ItemId("item_0002"));
        Assert.Equal(0, c0.Count); // değişmez
        Assert.Equal(1, c1.Count);
        Assert.Equal(2, c2.Count); // aynı parça iki kez sayılmaz
        Assert.Same(c2, c2.WithPiece(first.Id, new ItemId("item_0001")));
        Assert.Equal(new[] { "item_0001", "item_0002" }, c2.DroppedPieces(first.Id).Select(p => p.Value));
        Assert.False(c2.IsComplete(first));

        var c3 = c2.WithPiece(first.Id, new ItemId("item_0003"));
        Assert.True(c3.IsComplete(first));
        Assert.False(c3.IsComplete(single));
        Assert.True(c3.WithPiece(single.Id, new ItemId("item_0004")).IsComplete(single));
        Assert.False(c3.IsComplete(empty)); // içerikte parçası olmayan set tamamlanmaz
    }

    [Fact]
    public void SetCollection_FromGeneratedDrops_CompletesTheFirstSet()
    {
        var g = Generator;
        var rng = new XorShift128Plus(12);
        var collection = SetCollection.Empty;
        var first = g.Sets.ForLayer(L(0));
        var drops = 0;
        while (!collection.IsComplete(first))
        {
            var item = g.Generate(L(0), rng);
            var next = collection.WithDrop(item);
            if (!item.IsSetPiece)
            {
                Assert.Same(collection, next);
            }

            collection = next;
            drops++;
            Assert.True(drops < 1_000_000);
        }

        Assert.Equal(3, collection.DroppedPieces(first.Id).Count);
    }

    [Fact]
    public void SetCatalog_RejectsInconsistentContent()
    {
        var e = Assert.Throws<ContentPackException>(() => SetCatalog.FromContent(Mutated(j => j["tables"]!["esyalar"]![0]!["nadirlik"] = "nadir")));
        Assert.Contains("Ancestral", e.Message);
        e = Assert.Throws<ContentPackException>(() => SetCatalog.FromContent(Mutated(j => j["tables"]!["esyalar"]![0]!["set_id"] = "set_0099")));
        Assert.Contains("hiçbir boss'un seti değil", e.Message);
        e = Assert.Throws<ContentPackException>(() => SetCatalog.FromContent(Mutated(j => j["tables"]!["bosslar"]![1]!["set_id"] = "set_0001")));
        Assert.Contains("başka bir boss'un da seti", e.Message);
    }

    [Fact]
    public void RealContent_BuildsAGenerator()
    {
        var real = ContentPack.Load(File.ReadAllBytes(Path.Combine(Repo.Root, ContentPackTests.UnityCopy)));
        var g = new ItemGenerator(real);
        var rng = new XorShift128Plus(3);
        foreach (var layer in real.Layers)
        {
            var item = g.Generate(layer, rng);
            Assert.Equal(layer.Boss.Glossary.Id, item.Trace!.Value.Ancestor);
        }
    }

    [Fact]
    public void Generate_RejectsALayerFromAnotherPack()
    {
        var other = ContentPack.Load(TestJson.Value);
        Assert.Throws<ArgumentException>(() => Generator.Generate(other.Layers[0], new XorShift128Plus(1)));
    }

    // ---- Yardımcılar ----

    internal static string Describe(ItemInstance i) =>
        string.Join("|",
            i.Id.ToString(), i.Rarity.ToString(), i.Slot.ToString(), i.BaseItem?.Id.Value ?? "-", i.SetId?.Value ?? "-",
            i.Trace?.Ancestor?.Value ?? "-", string.Join(",", i.Affixes.Select(a => $"{a.Affix.Id.Value}={a.Value.Raw}")));

    private static string HashOf(ItemGenerator g, XorShift128Plus rng, int count)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < count; i++)
        {
            sb.Append(Describe(g.Generate(g.Sets.Sets[i % 3].Layer, rng))).Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    private static int[] Count(Layer layer, int n)
    {
        var g = Generator;
        var rng = new XorShift128Plus(2026);
        var counts = new int[5];
        for (var i = 0; i < n; i++)
        {
            counts[(int)g.Generate(layer, rng).Rarity]++;
        }

        return counts;
    }

    /// <summary>
    /// |gözlenen − beklenen| ≤ 6σ, tamsayılarla: (gözlenen·T − n·w)² ≤ 36·n·w·(T − w). RNG sabit seed'li olduğu için
    /// sonuç her çalıştırmada aynıdır; sınır, dağılımın gerçekten ağırlıklara uyduğunu gösterecek kadar dardır.
    /// </summary>
    private static void AssertWithinSixSigma(long n, long w, long total, long observed, string name)
    {
        var diff = observed * total - n * w;
        Assert.True(diff * diff <= 36 * n * w * (total - w),
            $"{name}: {observed} gözlendi, beklenen {n * w / (double)total:F1}");
    }

    private static ItemInstance Find(Func<ItemInstance, bool> predicate)
    {
        var g = Generator;
        var rng = new XorShift128Plus(31);
        for (var i = 0; i < 100_000; i++)
        {
            var item = g.Generate(L(i % 2), rng);
            if (predicate(item))
            {
                return item;
            }
        }

        throw new InvalidOperationException("Uygun eşya bulunamadı.");
    }

    private static ContentPack Mutated(Action<JsonNode> change)
    {
        var node = JsonNode.Parse(TestJson.Value)!;
        change(node);
        return ContentPack.Load(node.ToJsonString());
    }
}
