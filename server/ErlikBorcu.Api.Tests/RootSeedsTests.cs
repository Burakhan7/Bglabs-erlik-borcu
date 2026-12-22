using ErlikBorcu.Core.Random;
using ErlikBorcu.Domain.Seeds;

namespace ErlikBorcu.Api.Tests;

public class RootSeedsTests
{
    [Fact]
    public void NewKol_IsRandom()
    {
        var values = Enumerable.Range(0, 100).Select(_ => RootSeeds.ToStored(RootSeeds.NewKol())).ToArray();
        Assert.Equal(values.Length, values.Distinct().Count());
    }

    [Fact]
    public void Kol_RoundTripsThroughStorage_AndKeepsTheTree()
    {
        var kol = RootSeeds.NewKol();
        var restored = RootSeeds.KolFromStored(RootSeeds.ToStored(kol));

        Assert.Equal(kol, restored);
        Assert.Equal(kol.Reroll(1, 2), restored.Reroll(1, 2));
        Assert.Equal(kol.Gen(0).Descent(0).Sefer(3).Minute(4), restored.Gen(0).Descent(0).Sefer(3).Minute(4));
    }

    [Fact]
    public void KolFromStored_MatchesCoreVectors()
    {
        // Core'daki test vektörüyle aynı: sunucunun kurduğu kök, Core'un hesapladığı ağacı verir.
        var kol = RootSeeds.KolFromStored(20261222);
        Assert.Equal(0x0A43276292454E10UL, kol.Reroll(10, 11).Value);
        Assert.Equal(SeedHash.H(20261222, SeedTag.Gen, 1), kol.Gen(1).Value);
    }

    [Fact]
    public void Season_RoundTripsThroughStorage()
    {
        var season = RootSeeds.NewSeason();
        var restored = RootSeeds.SeasonFromStored(RootSeeds.ToStored(season));

        Assert.Equal(season, restored);
        Assert.Equal(season.Pvp(9), restored.Pvp(9));
    }
}
