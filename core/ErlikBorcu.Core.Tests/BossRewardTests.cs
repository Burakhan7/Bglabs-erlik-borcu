using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Tests;

public class BossRewardTests
{
    private static readonly Lazy<ContentPack> Pack = new(() => ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath)));

    private static ContentPack P => Pack.Value;

    private static readonly DescentSeed Descent = new KolSeed(20261230).Gen(1).Descent(0);

    [Fact]
    public void LootLeaf_IsASiblingOfTheBossLeaf_NotDerivableFromIt()
    {
        var boss = Descent.Boss(1, 0);
        var loot = Descent.BossLoot(1, 0);

        Assert.Equal(SeedHash.H(Descent.Value, SeedTag.BossLoot, 1, 0), loot.Value);
        Assert.NotEqual(boss.Value, loot.Value);
        // Aynı parametrelerle her oturum ve her kat kendi yaprağını alır.
        Assert.NotEqual(loot, Descent.BossLoot(1, 1));
        Assert.NotEqual(loot, Descent.BossLoot(2, 0));
        // boss_seed'den hiçbir etiketle ganimet yaprağına inilmez (yaprak descent'in çocuğudur).
        foreach (var tag in Enum.GetValues<SeedTag>())
        {
            Assert.NotEqual(loot.Value, SeedHash.H(boss.Value, tag, 1, 0));
            Assert.NotEqual(loot.Value, SeedHash.H(boss.Value, tag, 0));
        }
    }

    [Fact]
    public void Victory_IsDeterministic_PerLootLeaf()
    {
        var layer = P.Layers[0];
        var a = BossReward.Victory(P, layer, Descent.BossLoot(1, 0), Fixed.One);
        var b = BossReward.Victory(P, layer, Descent.BossLoot(1, 0), Fixed.One);
        var other = BossReward.Victory(P, layer, Descent.BossLoot(1, 1), Fixed.One);

        Assert.True(a.Loot.Count == BattleBalance.VictoryLootItems, "ganimet sayısı");
        Assert.Equal(a.Loot.Select(i => i.Id), b.Loot.Select(i => i.Id));
        Assert.Equal(a.Loot.Select(i => i.Affixes.Count), b.Loot.Select(i => i.Affixes.Count));
        Assert.NotEqual(a.Loot.Select(i => i.Id), other.Loot.Select(i => i.Id));
        Assert.All(a.Loot, i => Assert.Equal(layer.Id, i.SourceLayer));
    }

    [Fact]
    public void Victory_Embers_AreLayerTimesBase_TimesMultiplier()
    {
        var layer = P.Layers[0];
        Assert.Equal(BattleBalance.VictoryEmbersPerLayer * layer.Order,
            BossReward.Victory(P, layer, Descent.BossLoot(1, 0), Fixed.One).Embers);

        // Kat 3 reddi cezası (×0,85) zafer koruna da işler.
        var refused = EmberGain.Multiplier(0, floor3RefusalActive: true);
        Assert.Equal(85 * layer.Order, BossReward.Victory(P, layer, Descent.BossLoot(1, 0), refused).Embers);
        Assert.Throws<ArgumentOutOfRangeException>(() => BossReward.Victory(P, layer, Descent.BossLoot(1, 0), Fixed.Zero));
    }

    [Fact]
    public void Difficulty_IsOneForNow_EvenAfterFloor3Refusal()
    {
        Assert.Equal(Fixed.One, BattleBalance.Difficulty(1, floor3Refused: false));
        Assert.Equal(Fixed.One, BattleBalance.Difficulty(3, floor3Refused: true));
        Assert.Throws<ArgumentOutOfRangeException>(() => BattleBalance.Difficulty(0, false));
    }

    [Fact]
    public void OnlyGoldblack_HasABattleDefinition()
    {
        Assert.True(BattleBalance.HasDefinition(P.Bosses[0]));
        Assert.All(P.Bosses.Skip(1), b =>
        {
            Assert.False(BattleBalance.HasDefinition(b));
            Assert.Throws<NotSupportedException>(() => BattleBalance.For(b));
        });
    }
}
