using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Tests;

public class XorShift128PlusTests
{
    // Bağımsız bir Python referans uygulamasından (xorshift128+, a=23 b=18 c=5; SplitMix64 ile tohumlama).
    // Bu değerler değişirse kayıtlı oyunlar ve yeniden oynatmalar bozulur; IL2CPP karşılaştırması da bunlara dayanır.
    private const ulong VectorSeed = 20261222;

    private static readonly ulong[] VectorFirst10 =
    {
        0x42980BBFBC004C52UL, 0xED2517027185F399UL, 0xC78DCA150E7D8294UL, 0x5350AB654DE5D247UL,
        0xE04AF69B08CB9395UL, 0x53CDCBCEEC878B0DUL, 0xBDD9DB611B346784UL, 0x86D4EE8729078D76UL,
        0xFCA39C149C42F4CDUL, 0x34B48E00A9F12A7DUL,
    };

    [Fact]
    public void KnownVectors_First10Values()
    {
        var rng = new XorShift128Plus(VectorSeed);
        Assert.Equal(VectorFirst10, Enumerable.Range(0, 10).Select(_ => rng.NextULong()).ToArray());
    }

    [Fact]
    public void KnownVectors_SeededState()
    {
        Assert.Equal(new RandomState(0x8268EAD166FF3571UL, 0xC02F20EE550116E1UL), new XorShift128Plus(VectorSeed).State);
    }

    [Fact]
    public void KnownVectors_SeedZero_UsedByUnitySmokeTest()
    {
        // client/Assets/Scripts/CoreSmokeTest.cs aynı değerleri bekler.
        var rng = new XorShift128Plus(0);
        Assert.Equal(0x509946A41CD733A3UL, rng.NextULong());
        Assert.Equal(0x020EE24BB357EE47UL, rng.NextULong());
        Assert.Equal(0x5FB8E9CD63BB975EUL, rng.NextULong());
    }

    [Fact]
    public void SameSeed_ProducesSameSequence_First1000()
    {
        var a = new XorShift128Plus(42);
        var b = new XorShift128Plus(42);
        for (var i = 0; i < 1000; i++)
        {
            Assert.Equal(a.NextULong(), b.NextULong());
        }
    }

    [Fact]
    public void DifferentSeeds_ProduceDifferentSequences()
    {
        var a = new XorShift128Plus(42);
        var b = new XorShift128Plus(43);
        Assert.NotEqual(Enumerable.Range(0, 10).Select(_ => a.NextULong()), Enumerable.Range(0, 10).Select(_ => b.NextULong()));
    }

    [Fact]
    public void SaveAndRestoreState_ContinuesExactly()
    {
        var rng = new XorShift128Plus(7);
        for (var i = 0; i < 37; i++)
        {
            rng.NextInt(0, 1000);
        }

        var saved = rng.State;
        var expected = Enumerable.Range(0, 100).Select(_ => rng.NextULong()).ToArray();
        var restored = XorShift128Plus.FromState(saved);

        Assert.Equal(expected, Enumerable.Range(0, 100).Select(_ => restored.NextULong()).ToArray());
    }

    [Fact]
    public void FromState_RejectsAllZeroState()
    {
        Assert.Throws<ArgumentException>(() => XorShift128Plus.FromState(new RandomState(0, 0)));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(0, 6)]
    [InlineData(-3, 4)]
    public void NextInt_Distribution_EveryBucketWithinOnePercent(int min, int max)
    {
        const int draws = 1_000_000;
        var rng = new XorShift128Plus(123);
        var buckets = new int[max - min];
        for (var i = 0; i < draws; i++)
        {
            buckets[rng.NextInt(min, max) - min]++;
        }

        var expected = (double)draws / buckets.Length;
        Assert.All(buckets, count => Assert.InRange(count, expected * 0.99, expected * 1.01));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 6)]
    [InlineData(-10, 10)]
    [InlineData(int.MinValue, int.MaxValue)]
    public void NextInt_StaysWithinRange(int min, int max)
    {
        var rng = new XorShift128Plus(5);
        for (var i = 0; i < 10_000; i++)
        {
            Assert.InRange(rng.NextInt(min, max), min, max - 1);
        }
    }

    [Fact]
    public void NextInt_RejectsEmptyRange()
    {
        var rng = new XorShift128Plus(1);
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt(5, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt(0));
    }

    [Fact]
    public void NextLongInclusive_HitsBothEndsOfTheClosedInterval()
    {
        var rng = new XorShift128Plus(4);
        var seen = new bool[7];
        for (var i = 0; i < 10_000; i++)
        {
            var v = rng.NextLongInclusive(-3, 3);
            Assert.InRange(v, -3, 3);
            seen[v + 3] = true;
        }

        Assert.All(seen, Assert.True);
    }

    [Fact]
    public void NextLongInclusive_SinglePointAndFullRange()
    {
        var rng = new XorShift128Plus(4);
        var copy = XorShift128Plus.FromState(rng.State);

        Assert.Equal(42, rng.NextLongInclusive(42, 42));
        copy.NextULong(); // tek noktalı aralık da bir çekiş harcar (NextInt gibi): çağrı sayısı değerden bağımsız
        Assert.Equal((long)copy.NextULong(), rng.NextLongInclusive(long.MinValue, long.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextLongInclusive(1, 0));
    }

    [Fact]
    public void NextLongInclusive_IsNextBelowOfTheRangeSize()
    {
        // min + NextBelow(max − min + 1): reddetme yöntemi NextInt ile aynı; Python referansı bunu kopyalar.
        var a = new XorShift128Plus(9);
        var b = new XorShift128Plus(9);
        for (var i = 0; i < 1000; i++)
        {
            Assert.Equal(30_000 + b.NextInt(0, 50_001), a.NextLongInclusive(30_000, 80_000));
        }
    }

    [Fact]
    public void NextUInt_IsUpperHalfOfNextULong()
    {
        var a = new XorShift128Plus(9);
        var b = new XorShift128Plus(9);
        Assert.Equal((uint)(a.NextULong() >> 32), b.NextUInt());
    }

    [Fact]
    public void NextBool_IsRoughlyHalf()
    {
        var rng = new XorShift128Plus(11);
        var trues = Enumerable.Range(0, 1_000_000).Count(_ => rng.NextBool());
        Assert.InRange(trues, 495_000, 505_000);
    }

    [Fact]
    public void Chance_MatchesRatio()
    {
        var rng = new XorShift128Plus(13);
        var hits = Enumerable.Range(0, 1_000_000).Count(_ => rng.Chance(1, 3));
        Assert.InRange(hits, 333_333 * 0.99, 333_333 * 1.01);
    }

    [Fact]
    public void Chance_EdgeCases_AreFixed_AndStillConsumeADraw()
    {
        var rng = new XorShift128Plus(17);
        var before = rng.State;

        Assert.False(rng.Chance(0, 5));
        Assert.NotEqual(before, rng.State);
        Assert.True(rng.Chance(5, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.Chance(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.Chance(6, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.Chance(-1, 5));
    }

    [Fact]
    public void PublicApi_HasNoFloatingPointMembers()
    {
        var members = typeof(XorShift128Plus).GetMethods().Where(m => m.DeclaringType == typeof(XorShift128Plus));
        Assert.DoesNotContain(members, m => m.ReturnType == typeof(double) || m.ReturnType == typeof(float));
    }
}
