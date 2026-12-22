using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Tests;

public class SplitMix64Tests
{
    [Fact]
    public void Next_MatchesReferenceValues()
    {
        // SplitMix64 referans çıktısı (durum = 0). Önceki DeterministicRandom ile aynı değerler.
        ulong state = 0;
        Assert.Equal(0xE220A8397B1DCDAFUL, SplitMix64.Next(ref state));
        Assert.Equal(0x6E789E6AA1B965F4UL, SplitMix64.Next(ref state));
        Assert.Equal(0x06C45D188009454FUL, SplitMix64.Next(ref state));
    }

    [Fact]
    public void Mix_IsTheOutputForAGivenState()
    {
        ulong state = 12345;
        Assert.Equal(SplitMix64.Mix(12345), SplitMix64.Next(ref state));
    }
}
