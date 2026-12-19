using ErlikBorcu.Core;

namespace ErlikBorcu.Core.Tests;

public class DeterministicRandomTests
{
    [Fact]
    public void SameSeed_ProducesSameSequence()
    {
        var a = new DeterministicRandom(42);
        var b = new DeterministicRandom(42);

        for (var i = 0; i < 1000; i++)
        {
            Assert.Equal(a.NextUInt64(), b.NextUInt64());
        }
    }

    [Fact]
    public void Output_MatchesSplitMix64ReferenceValues()
    {
        // SplitMix64 referans çıktısı (seed = 0). Bu değerler değişirse kayıtlı oyunlar/tekrarlar bozulur.
        var rng = new DeterministicRandom(0);

        Assert.Equal(0xE220A8397B1DCDAFUL, rng.NextUInt64());
        Assert.Equal(0x6E789E6AA1B965F4UL, rng.NextUInt64());
        Assert.Equal(0x06C45D188009454FUL, rng.NextUInt64());
    }

    [Fact]
    public void FromState_ResumesExactly()
    {
        var original = new DeterministicRandom(7);
        original.NextUInt64();
        original.NextUInt64();

        var resumed = DeterministicRandom.FromState(original.State);

        Assert.Equal(original.Next(0, 100), resumed.Next(0, 100));
    }

    [Theory]
    [InlineData(0, 6)]
    [InlineData(-10, 10)]
    [InlineData(int.MinValue, int.MaxValue)]
    public void Next_StaysWithinRange(int min, int max)
    {
        var rng = new DeterministicRandom(123);

        for (var i = 0; i < 10_000; i++)
        {
            var value = rng.Next(min, max);
            Assert.InRange(value, min, max - 1);
        }
    }

    [Fact]
    public void Next_RejectsEmptyRange()
    {
        var rng = new DeterministicRandom(1);

        Assert.Throws<ArgumentOutOfRangeException>(() => rng.Next(5, 5));
    }
}
