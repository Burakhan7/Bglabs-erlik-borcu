using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Tests;

/// <summary>Girişin öğretici seferi (F3-04): tek kormos, garanti Common eşya, seed ağacının intro dalı.</summary>
public class TutorialExpeditionTests
{
    private static readonly Lazy<ContentPack> Pack = new(() => ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath)));

    private static ContentPack P => Pack.Value;

    [Fact]
    public void ReferenceVector_CommonItem_FromTheIntroBranch()
    {
        // tools/reference/item_generation_ref.py'nin son üç satırı: kol 20261222, kuşak 1..3, intro = H(gen, INTRO).
        var expected = new[]
        {
            "64e7208053c35bc7|Common|Weapon|-|-|soz_0001|",
            "173bf7b010f207a7|Common|Ring|-|-|soz_0001|",
            "1a25f84f0f0a17ea|Common|Ring|-|-|soz_0001|",
        };
        var kol = new KolSeed(20261222);
        for (var gen = 1; gen <= 3; gen++)
        {
            var item = new ItemGenerator(P).GenerateCommon(P.Layers[0], kol.Gen((ulong)gen).Intro().CreateRandom());
            Assert.Equal(expected[gen - 1], ItemGeneratorTests.Describe(item));
        }
    }

    [Fact]
    public void Run_IsOneKormos_OnTheFirstLayer_WithAGuaranteedCommonItem()
    {
        var seed = new KolSeed(20261222).Gen(1).Intro();
        var result = TutorialExpedition.Run(P, seed);

        Assert.Equal(P.Layers.OrderBy(l => l.Order).First().Id, result.Layer.Id);
        Assert.Equal(1, result.Kills);
        Assert.Equal(ExpeditionBalance.EmbersPerKill(result.Layer.Order), result.Embers);
        Assert.Equal(Rarity.Common, result.Item.Rarity);
        Assert.Empty(result.Item.Affixes);
        Assert.Null(result.Item.BaseItem);
        Assert.Equal("64e7208053c35bc7|Common|Weapon|-|-|soz_0001|", ItemGeneratorTests.Describe(result.Item));
    }

    [Fact]
    public void Run_SameSeed_SameResult_EveryGenerationItsOwn()
    {
        var kol = new KolSeed(5);
        var a = TutorialExpedition.Run(P, kol.Gen(1).Intro());
        var b = TutorialExpedition.Run(P, kol.Gen(1).Intro());
        Assert.Equal(ItemGeneratorTests.Describe(a.Item), ItemGeneratorTests.Describe(b.Item));
        Assert.NotEqual(a.Item.Id, TutorialExpedition.Run(P, kol.Gen(2).Intro()).Item.Id);
    }

    [Fact]
    public void ThousandSeeds_AreAlwaysCommon_NeverADefeat()
    {
        for (ulong i = 0; i < 1000; i++)
        {
            var result = TutorialExpedition.Run(P, new IntroSeed(i));
            Assert.Equal(Rarity.Common, result.Item.Rarity);
            Assert.Equal(TutorialExpedition.Kills, result.Kills);
            Assert.True(result.Embers > 0);
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(59, false)]
    [InlineData(60, true)]
    [InlineData(3600, true)]
    public void IsFinished_AfterTheDuration(long elapsed, bool finished)
    {
        Assert.Equal(60, TutorialExpedition.DurationSeconds);
        Assert.Equal(finished, TutorialExpedition.IsFinished(1_000_000, 1_000_000 + elapsed));
    }
}
