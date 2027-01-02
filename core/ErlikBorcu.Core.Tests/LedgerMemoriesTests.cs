using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Ledger;

namespace ErlikBorcu.Core.Tests;

/// <summary>F3-07: izli eritmenin hangi ata anısını açtığı (Ledger of Debt).</summary>
public class LedgerMemoriesTests
{
    private static readonly Lazy<ContentPack> Pack = new(() => ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath)));

    private static ContentPack P => Pack.Value;

    private static readonly GlossaryId First = new("soz_0001");
    private static readonly GlossaryId Fifth = new("soz_0002");
    private static readonly GlossaryId Ninth = new("soz_0003");

    private static ItemInstance Item(ItemTrace? trace) =>
        ItemInstance.Restore(new ItemInstanceId(7), P.Layers[0].Id, null, ItemSlot.Ring, Rarity.Rare, new List<RolledAffix>(), trace, null,
            false, 0);

    [Fact]
    public void TestPack_MemoriesOf_FollowsTheOrderColumn_NotTheId()
    {
        Assert.Equal(new[] { "ani_0002", "ani_0001" }, P.MemoriesOf(First).Select(m => m.Id.Value));
        Assert.Equal(new[] { "ani_0003" }, P.MemoriesOf(Fifth).Select(m => m.Id.Value));
        Assert.Empty(P.MemoriesOf(Ninth));
        var lords = P.Bosses.ToDictionary(b => b.Glossary.Id);
        Assert.Equal(("Real First", false), (lords[First].RealName, lords[First].NameInvented));
        Assert.Equal(("Made Fifth", true), (lords[Fifth].RealName, lords[Fifth].NameInvented));
        Assert.Null(lords[Ninth].RealName);
    }

    [Fact]
    public void Next_WritesTheMemoriesInOrder_ThenRunsOut()
    {
        var written = new List<MemoryId>();
        for (var i = 0; i < 2; i++)
        {
            written.Add(LedgerMemories.Next(P, First, written)!.Id);
        }

        Assert.Equal(new[] { "ani_0002", "ani_0001" }, written.Select(m => m.Value));
        Assert.Null(LedgerMemories.Next(P, First, written));
        Assert.Null(LedgerMemories.Next(P, Ninth, written));
        // Başka atanın yazılmış anısı sırayı etkilemez.
        Assert.Equal("ani_0003", LedgerMemories.Next(P, Fifth, written)!.Id.Value);
    }

    [Fact]
    public void Next_DependsOnlyOnWhatIsWritten_NotOnItsOrder()
    {
        var a = new[] { new MemoryId("ani_0003"), new MemoryId("ani_0002") };
        Assert.Equal(LedgerMemories.Next(P, First, a)!.Id, LedgerMemories.Next(P, First, a.Reverse())!.Id);
        Assert.Equal("ani_0001", LedgerMemories.Next(P, First, a)!.Id.Value);
        // Yalnızca sonraki yazıldıysa (ör. içerik sırası değişti) boşta kalan en küçük sıra gelir.
        Assert.Equal("ani_0002", LedgerMemories.Next(P, First, new[] { new MemoryId("ani_0001") })!.Id.Value);
    }

    [Fact]
    public void OnlyATamuAncestorsTrace_OpensAMemory()
    {
        Assert.Equal(First, LedgerMemories.AncestorOf(Item(ItemTrace.FromAncestor(First))));
        Assert.Equal(First, LedgerMemories.AncestorOf(Item(ItemTrace.FromAncestor(First).AsRead())));
        Assert.Null(LedgerMemories.AncestorOf(Item(ItemTrace.FromPreviousErlik(1))));
        Assert.Null(LedgerMemories.AncestorOf(Item(ItemTrace.FromHero(new HeroId("hero_0001")))));
        Assert.Null(LedgerMemories.AncestorOf(Item(null)));

        Assert.Equal("ani_0002", LedgerMemories.OnMelt(P, Item(ItemTrace.FromAncestor(First)), Array.Empty<MemoryId>())!.Id.Value);
        Assert.Null(LedgerMemories.OnMelt(P, Item(ItemTrace.FromPreviousErlik(1)), Array.Empty<MemoryId>()));
        Assert.Null(LedgerMemories.OnMelt(P, Item(null), Array.Empty<MemoryId>()));
    }

    [Fact]
    public void RealPack_GoldblacksTracedItem_OpensThreeMemories_ThenOnlyPaid()
    {
        var pack = ContentPack.Load(ContentPackTests.RealPackBytes.Value);
        var goldblack = pack.Layers.Single(l => l.Order == 1).Boss.Glossary.Id;
        var ring = pack.Items.First(i => i.TraceAncestor?.Id == goldblack);
        var item = ItemInstance.Restore(new ItemInstanceId(1), pack.Layers.Single(l => l.Order == 1).Id, ring, ring.Slot, ring.Rarity,
            new List<RolledAffix>(), ItemTrace.FromAncestor(goldblack), ring.SetId, false, 0);
        var written = new List<MemoryId>();
        Memory? next;
        while ((next = LedgerMemories.OnMelt(pack, item, written)) != null)
        {
            written.Add(next.Id);
        }

        Assert.Equal(new[] { 1, 2, 3 }, written.Select(id => pack.GetMemory(id).Order));
    }
}
