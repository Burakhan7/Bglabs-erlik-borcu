using ErlikBorcu.Core.Anvil;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Domain.Accounts;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;
using ErlikBorcu.Domain.Game.Rules;
using ErlikBorcu.Domain.Seeds;
using Hero = ErlikBorcu.Domain.Game.Hero;

namespace ErlikBorcu.Infrastructure.Tests.Sync;

/// <summary>
/// Envanter eylemleri (veritabanısız, sahte saat): kuşan, çıkar, erit, reroll; tam set ve aşırı reroll Karalığı;
/// seferdeki kahramanın kuşamı. Uç noktalar Api.Tests › InventoryApiTests'te.
/// </summary>
public class InventoryActionsTests
{
    private static readonly DateTimeOffset T0 = SyncScenario.DayStart.AddMinutes(10);

    private static ContentPack Pack => SyncScenario.Pack;

    private static string Layer => SyncScenario.FirstLayer;

    private static GameState NewGame(ulong kol = 77, long embers = 100_000)
    {
        var state = new GameState(new Account(Guid.NewGuid(), T0, RootSeeds.KolFromStored(kol)), new GameRecords());
        state.Sync(Pack, T0, SyncScenario.Heir);
        if (embers > 0)
        {
            ResourceRules.GainEmbers(state.Generation!, embers, EmberSource.Expedition);
        }
        return state;
    }

    /// <summary>Üreticiden koşula uyan ilk eşya (sabit seed: aynı çağrı her zaman aynı eşyayı, aynı instance_id'yi verir).</summary>
    private static ItemInstance Generate(Func<ItemInstance, bool> wanted, ulong seed = 1)
    {
        var generator = new ItemGenerator(Pack);
        var rng = new XorShift128Plus(seed);
        for (var i = 0; i < 200_000; i++)
        {
            var item = generator.Generate(Pack.Layers[i % 2], rng);
            if (wanted(item))
            {
                return item;
            }
        }

        throw new InvalidOperationException("Eşya bulunamadı.");
    }

    private static InventoryItem Add(GameState s, ItemInstance item)
    {
        var stored = new InventoryItem(Guid.NewGuid(), s.Account.Id, s.Generation!.Id, item, T0);
        s.Items.Add(stored);
        return stored;
    }

    private static InventoryItem AddRare(GameState s, ItemSlot slot = ItemSlot.Weapon, ulong seed = 1) =>
        Add(s, Generate(i => i.Rarity == Rarity.Rare && i.Slot == slot && !i.IsSetPiece, seed));

    private static InventoryItem AddPiece(GameState s, string baseItem) =>
        Add(s, Generate(i => i.IsSetPiece && i.BaseItem!.Id.Value == baseItem));

    private static Hero HeroAt(GameState s, int i) => s.Heroes[i];

    private static string Affixes(InventoryItem i) => string.Join(",", i.Affixes.Select(a => $"{a.AffixId}={a.ValueRaw}"));

    // ---- Kuşan / çıkar ----

    [Fact]
    public void Equip_PutsTheItemInItsSlot_PreviousReturnsToInventory()
    {
        var s = NewGame();
        var hero = HeroAt(s, 0);
        var first = AddRare(s, seed: 1);
        var second = AddRare(s, seed: 2);

        Assert.True(s.Equip(Pack, first.Id, hero.Id, ItemSlot.Weapon, T0).Accepted);
        Assert.True(s.Equip(Pack, second.Id, hero.Id, ItemSlot.Weapon, T0).Accepted);

        Assert.Null(first.EquippedHeroId);
        Assert.Equal(hero.Id, second.EquippedHeroId);
    }

    [Fact]
    public void Equip_TakesTheItemFromAnotherHero()
    {
        var s = NewGame();
        var item = AddRare(s);
        Assert.True(s.Equip(Pack, item.Id, HeroAt(s, 0).Id, ItemSlot.Weapon, T0).Accepted);
        Assert.True(s.Equip(Pack, item.Id, HeroAt(s, 1).Id, ItemSlot.Weapon, T0).Accepted);
        Assert.Equal(HeroAt(s, 1).Id, item.EquippedHeroId);
    }

    [Fact]
    public void Equip_Rejections()
    {
        var s = NewGame();
        var item = AddRare(s);
        var hero = HeroAt(s, 0).Id;

        Assert.Equal(GameActionError.WrongSlot, s.Equip(Pack, item.Id, hero, ItemSlot.Ring, T0).Error);
        Assert.Equal(GameActionError.UnknownItem, s.Equip(Pack, Guid.NewGuid(), hero, ItemSlot.Weapon, T0).Error);
        Assert.Equal(GameActionError.UnknownHero, s.Equip(Pack, item.Id, Guid.NewGuid(), ItemSlot.Weapon, T0).Error);
        Assert.Null(item.EquippedHeroId);

        Assert.Equal(GameActionError.NotEquipped, s.Unequip(Pack, item.Id, T0).Error);
        Assert.True(s.Equip(Pack, item.Id, hero, ItemSlot.Weapon, T0).Accepted);
        Assert.True(s.Unequip(Pack, item.Id, T0).Accepted);
        Assert.Null(item.EquippedHeroId);
    }

    [Fact]
    public void HeroOnAnExpedition_CannotChangeGear()
    {
        var s = NewGame();
        var (onOrdinary, onDeep, free) = (HeroAt(s, 0), HeroAt(s, 1), new Hero(Guid.NewGuid(), s.Account.Id, s.Generation!.Id, "hero_0099",
            "Serbest", HeroClass.Wolf, isStory: false, T0));
        s.Heroes.Add(free);
        var worn = AddRare(s, seed: 1);
        var deepWorn = AddRare(s, ItemSlot.Armor, seed: 3);
        var loose = AddRare(s, seed: 2);
        Assert.True(s.Equip(Pack, worn.Id, onOrdinary.Id, ItemSlot.Weapon, T0).Accepted);
        Assert.True(s.Equip(Pack, deepWorn.Id, onDeep.Id, ItemSlot.Armor, T0).Accepted);
        Assert.True(s.StartOrdinary(Pack, 0, new[] { onOrdinary.Id }, Layer, 600, T0).Accepted);
        Assert.True(s.StartDeep(Pack, new[] { onDeep.Id }, Layer, DeepTelling.Truth, T0).Accepted);
        var before = (Affixes(worn), worn.RerollCount, s.Generation.Embers);

        var equip = s.Equip(Pack, loose.Id, onOrdinary.Id, ItemSlot.Weapon, T0);
        Assert.Equal((GameActionError.HeroOnOrdinaryExpedition, onOrdinary.Id), (equip.Error, equip.ConflictingHero));
        Assert.Equal(GameActionError.HeroOnDeepExpedition, s.Equip(Pack, loose.Id, onDeep.Id, ItemSlot.Weapon, T0).Error);
        // Seferdeki kahramanın eşyası başkasına da verilemez, çıkarılamaz, reroll edilemez, eritilemez.
        Assert.Equal(GameActionError.HeroOnOrdinaryExpedition, s.Equip(Pack, worn.Id, free.Id, ItemSlot.Weapon, T0).Error);
        Assert.Equal(GameActionError.HeroOnOrdinaryExpedition, s.Unequip(Pack, worn.Id, T0).Error);
        Assert.Equal(GameActionError.HeroOnDeepExpedition, s.Unequip(Pack, deepWorn.Id, T0).Error);
        Assert.Equal(GameActionError.HeroOnOrdinaryExpedition, s.Reroll(Pack, worn.Id, T0).Error);
        Assert.Equal(GameActionError.ItemEquipped, s.Melt(Pack, worn.Id, T0).Error);
        Assert.Equal(before, (Affixes(worn), worn.RerollCount, s.Generation.Embers));
        Assert.Equal(onOrdinary.Id, worn.EquippedHeroId);

        // Dönüş toplanınca kuşam yeniden serbest.
        Assert.True(s.Collect(Pack, CollectKind.Ordinary, 0, T0.AddMinutes(600)).Accepted);
        Assert.True(s.Unequip(Pack, worn.Id, T0.AddMinutes(600)).Accepted);
    }

    // ---- Tam set ----

    [Fact]
    public void FullSet_PlusFive_OncePerSet_AndDoesNotFallWhenRemoved()
    {
        var s = NewGame();
        var pieces = new[] { "item_0001", "item_0002", "item_0003" }.Select(id => AddPiece(s, id)).ToArray();
        var hero = HeroAt(s, 0);

        Assert.True(s.Equip(Pack, pieces[0].Id, hero.Id, pieces[0].Slot, T0).Accepted);
        Assert.True(s.Equip(Pack, pieces[1].Id, hero.Id, pieces[1].Slot, T0).Accepted);
        Assert.Equal(20, s.Karalik!.Value);
        Assert.True(s.Equip(Pack, pieces[2].Id, hero.Id, pieces[2].Slot, T0).Accepted);
        Assert.Equal(25, s.Karalik.Value);

        // Çıkarınca düşmez; yeniden giymek ya da başka kahramana giydirmek ikinci kez yazmaz.
        Assert.True(s.Unequip(Pack, pieces[2].Id, T0).Accepted);
        Assert.Equal(25, s.Karalik.Value);
        Assert.True(s.Equip(Pack, pieces[2].Id, hero.Id, pieces[2].Slot, T0).Accepted);
        foreach (var piece in pieces)
        {
            Assert.True(s.Equip(Pack, piece.Id, HeroAt(s, 1).Id, piece.Slot, T0).Accepted);
        }

        Assert.Equal(25, s.Karalik.Value);
        var entry = Assert.Single(s.Added.OfType<KaralikLogEntry>());
        Assert.Equal((BlackeningEvent.FullAncestorSet, "set_0001"), (entry.Event, entry.Subject));
    }

    [Fact]
    public void FullSet_PiecesSpreadOverTwoHeroes_IsNotWorn()
    {
        var s = NewGame();
        var pieces = new[] { "item_0001", "item_0002", "item_0003" }.Select(id => AddPiece(s, id)).ToArray();
        Assert.True(s.Equip(Pack, pieces[0].Id, HeroAt(s, 0).Id, pieces[0].Slot, T0).Accepted);
        Assert.True(s.Equip(Pack, pieces[1].Id, HeroAt(s, 0).Id, pieces[1].Slot, T0).Accepted);
        Assert.True(s.Equip(Pack, pieces[2].Id, HeroAt(s, 1).Id, pieces[2].Slot, T0).Accepted);
        Assert.Equal(20, s.Karalik!.Value);
    }

    // ---- Eritme ----

    [Fact]
    public void Melt_GivesEmbersAndRemovesTheItem()
    {
        var s = NewGame(embers: 0);
        var item = AddRare(s);
        var expected = new BlackAnvil(Pack).MeltValue(ItemSnapshotCore(item));

        var melted = s.Melt(Pack, item.Id, T0);

        Assert.True(melted.Accepted);
        Assert.Equal((AnvilAction.Melt, item.Id, expected), (melted.Anvil!.Action, melted.Anvil.ItemId, melted.Anvil.EmbersGained));
        Assert.Equal(expected, s.Generation!.Embers);
        Assert.DoesNotContain(item, s.Items);
        Assert.Contains(item, s.Removed);
        Assert.Equal(20, s.Karalik!.Value); // eritmek Karalığı değiştirmez
        Assert.Equal(GameActionError.UnknownItem, s.Melt(Pack, item.Id, T0).Error);
    }

    [Fact]
    public void Melt_EquippedItemIsRejected_HeirloomIsAllowed()
    {
        var s = NewGame();
        var worn = AddRare(s);
        Assert.True(s.Equip(Pack, worn.Id, HeroAt(s, 0).Id, ItemSlot.Weapon, T0).Accepted);
        var rejected = s.Melt(Pack, worn.Id, T0);
        Assert.Equal((GameActionError.ItemEquipped, HeroAt(s, 0).Id), (rejected.Error, rejected.ConflictingHero));

        var core = Generate(i => i.Rarity == Rarity.Epic, seed: 5);
        var heirloom = Add(s, ItemInstance.Restore(core.Id, core.SourceLayer, core.BaseItem, core.Slot, core.Rarity, core.Affixes, core.Trace,
            core.SetId, isHeirloom: true, core.RerollCount));
        Assert.True(heirloom.IsHeirloom);
        Assert.True(s.Melt(Pack, heirloom.Id, T0).Accepted);
    }

    // ---- Reroll ----

    [Fact]
    public void Reroll_FirstSecondThird_AreTheSameEveryRun_AndComeFromTheRerollLeaf()
    {
        string[] Run(ulong kol)
        {
            var s = NewGame(kol);
            var item = AddRare(s);
            return Enumerable.Range(0, 3).Select(_ =>
            {
                Assert.True(s.Reroll(Pack, item.Id, T0).Accepted);
                return Affixes(item);
            }).ToArray();
        }

        var first = Run(4242);
        Assert.Equal(first, Run(4242));
        Assert.Equal(3, first.Distinct().Count());

        // Beklenen: kol → REROLL(instance_id, sayaç), Core'un örsü.
        var core = Generate(i => i.Rarity == Rarity.Rare && i.Slot == ItemSlot.Weapon && !i.IsSetPiece);
        var anvil = new BlackAnvil(Pack);
        var expected = new List<string>();
        for (var n = 0; n < 3; n++)
        {
            core = anvil.Reroll(core, RootSeeds.KolFromStored(4242).Reroll(core.Id.Value, (ulong)core.RerollCount).CreateRandom()).Item;
            expected.Add(string.Join(",", core.Affixes.Select(a => $"{a.Affix.Id.Value}={a.Value.Raw}")));
        }

        Assert.Equal(expected, first);

        // Başka kol_seed, aynı eşya kimliği: başka sonuç.
        Assert.NotEqual(first, Run(4243));
    }

    [Fact]
    public void Reroll_ChargesTheCost_CountsAndCannotRerollCommon()
    {
        var s = NewGame(embers: 100);
        var item = AddRare(s);
        var cost = new BlackAnvil(Pack).RerollCost(ItemSnapshotCore(item));

        var rerolled = s.Reroll(Pack, item.Id, T0);

        Assert.Equal((AnvilAction.Reroll, cost, item), (rerolled.Anvil!.Action, rerolled.Anvil.EmbersSpent, rerolled.Anvil.Result));
        Assert.Equal(100 - cost, s.Generation!.Embers);
        Assert.Equal((1, 1L), (item.RerollCount, s.Stats!.TotalRerolls));

        var common = Add(s, Generate(i => i.Rarity == Rarity.Common));
        Assert.Equal(GameActionError.CannotReroll, s.Reroll(Pack, common.Id, T0).Error);

        var poor = NewGame(embers: 1);
        Assert.Equal(GameActionError.NotEnoughEmbers, poor.Reroll(Pack, AddRare(poor).Id, T0).Error);
        Assert.Equal(1, poor.Generation!.Embers);
    }

    [Fact]
    public void Reroll_21st_AddsOneBlackeningOnce_PerItem()
    {
        var s = NewGame();
        var item = AddRare(s, seed: 1);
        var other = AddRare(s, seed: 2);
        for (var n = 1; n <= 25; n++)
        {
            Assert.True(s.Reroll(Pack, item.Id, T0).Accepted);
            Assert.Equal(n <= 20 ? 20 : 21, s.Karalik!.Value);
        }

        var entry = Assert.Single(s.Added.OfType<KaralikLogEntry>());
        Assert.Equal((BlackeningEvent.ExcessiveReroll, new ItemInstanceId(item.InstanceId).ToString()), (entry.Event, entry.Subject));

        // Başka eşya kendi 21. reroll'unda yine +1 alır.
        for (var n = 1; n <= 21; n++)
        {
            Assert.True(s.Reroll(Pack, other.Id, T0).Accepted);
        }

        Assert.Equal(22, s.Karalik!.Value);
        Assert.Equal(46, s.Stats!.TotalRerolls);

        // Günlük yeniden kurulabiliyor: sonraki Karalık olayı (yalan) çalışır.
        Assert.True(s.StartDeep(Pack, new[] { HeroAt(s, 0).Id }, Layer, DeepTelling.Lie, T0).Accepted);
        Assert.Equal(24, s.Karalik.Value);
    }

    private static ItemInstance ItemSnapshotCore(InventoryItem item) => ItemSnapshot.From(item).ToCore(Pack);
}
