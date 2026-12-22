using System.Reflection;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Tests;

public class SeedHierarchyTests
{
    private static readonly AccountSeed Account = new(20261222);

    [Fact]
    public void KnownVectors_FiveLevels()
    {
        // Bağımsız Python referansından. Değişirse kayıtlı oyunların seed'leri değişir.
        var lineage = Account.Lineage(1);
        var descent = lineage.Descent(2);
        var expedition = descent.Expedition(3);
        var reroll = expedition.Reroll(4);

        Assert.Equal(0xDAB2AD8E40CEC2B8UL, lineage.Value);
        Assert.Equal(0x1364748A6B5C164EUL, descent.Value);
        Assert.Equal(0x404131914FCE33CDUL, expedition.Value);
        Assert.Equal(0x7060085E70EE8D28UL, reroll.Value);
    }

    [Fact]
    public void SamePath_GivesSameSeed()
    {
        Assert.Equal(
            Account.Lineage(1).Descent(2).Expedition(3).Reroll(4),
            new AccountSeed(20261222).Lineage(1).Descent(2).Expedition(3).Reroll(4));
    }

    [Fact]
    public void Siblings_AreAllDifferent_AtEveryLevel()
    {
        var lineage = Account.Lineage(0);
        var descent = lineage.Descent(0);
        var expedition = descent.Expedition(0);

        Assert.Equal(1000, Enumerable.Range(0, 1000).Select(i => Account.Lineage((ulong)i).Value).Distinct().Count());
        Assert.Equal(1000, Enumerable.Range(0, 1000).Select(i => lineage.Descent((ulong)i).Value).Distinct().Count());
        Assert.Equal(1000, Enumerable.Range(0, 1000).Select(i => descent.Expedition((ulong)i).Value).Distinct().Count());
        Assert.Equal(1000, Enumerable.Range(0, 1000).Select(i => expedition.Reroll((ulong)i).Value).Distinct().Count());
    }

    [Fact]
    public void Siblings_DoNotAffectEachOther()
    {
        var expedition = Account.Lineage(0).Descent(0).Expedition(0);
        var secondBefore = expedition.Reroll(1).CreateRandom().NextULong();

        var first = expedition.Reroll(0).CreateRandom();
        for (var i = 0; i < 1000; i++)
        {
            first.NextULong();
        }

        Assert.Equal(secondBefore, expedition.Reroll(1).CreateRandom().NextULong());
    }

    [Fact]
    public void SameParentAndIndex_OnDifferentLevels_GiveDifferentSeeds()
    {
        // Aynı sayısal üst seed ve aynı kimlik, düzey etiketi farklı olduğu için farklı seed verir.
        const ulong parent = 777;
        var values = new[]
        {
            new AccountSeed(parent).Lineage(5).Value,
            new LineageSeed(parent).Descent(5).Value,
            new DescentSeed(parent).Expedition(5).Value,
            new ExpeditionSeed(parent).Reroll(5).Value,
        };

        Assert.Equal(values.Length, values.Distinct().Count());
    }

    [Fact]
    public void ChildSeed_DiffersFromParent_AndGivesADifferentSequence()
    {
        var lineage = Account.Lineage(0);
        Assert.NotEqual(Account.Value, lineage.Value);
        Assert.NotEqual(Account.CreateRandom().NextULong(), lineage.CreateRandom().NextULong());
    }

    [Theory]
    [InlineData(typeof(AccountSeed), typeof(LineageSeed))]
    [InlineData(typeof(LineageSeed), typeof(DescentSeed))]
    [InlineData(typeof(DescentSeed), typeof(ExpeditionSeed))]
    [InlineData(typeof(ExpeditionSeed), typeof(RerollSeed))]
    [InlineData(typeof(RerollSeed), null)]
    public void EachLevel_CanDeriveOnlyTheNextLevel(Type level, Type? next)
    {
        // Yanlış düzeyde türetme derlenmez: her türde yalnızca bir alt düzeye giden metot vardır.
        var seedTypes = new[] { typeof(AccountSeed), typeof(LineageSeed), typeof(DescentSeed), typeof(ExpeditionSeed), typeof(RerollSeed) };
        var derived = level.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => seedTypes.Contains(m.ReturnType))
            .Select(m => m.ReturnType)
            .ToArray();

        Assert.Equal(next == null ? Array.Empty<Type>() : new[] { next }, derived);
    }
}
