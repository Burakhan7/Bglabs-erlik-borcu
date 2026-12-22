using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Tests;

/// <summary>
/// tools/reference/fixed_point_ref.py çıktısı. Değerler bilerek sabit yazılıdır; F1-11 aynılarını IL2CPP'de
/// karşılaştırır. Değişirse ya yuvarlama ya ölçek değişmiştir: kayıtlı değerler bozulur.
/// </summary>
public class FixedVectorTests
{
    [Theory]
    [InlineData("mul", 2_500_000L, 1_500_000L, 3_750_000L)]
    [InlineData("mul", -2_500_000L, 1_500_000L, -3_750_000L)]
    [InlineData("mul", 1L, 500_000L, 1L)]
    [InlineData("mul", -1L, 500_000L, -1L)]
    [InlineData("mul", 1L, 499_999L, 0L)]
    [InlineData("mul", 123_456_789L, 987_654_321L, 121_932_631_113L)]
    [InlineData("mul", -7_000_001L, 3L, -21L)]
    [InlineData("div", 1_000_000L, 3_000_000L, 333_333L)]
    [InlineData("div", 2_000_000L, 3_000_000L, 666_667L)]
    [InlineData("div", -2_000_000L, 3_000_000L, -666_667L)]
    [InlineData("div", 5L, 10_000_000L, 1L)]
    [InlineData("div", -5L, 10_000_000L, -1L)]
    [InlineData("div", 7L, 2_000_000L, 4L)]
    [InlineData("div", 123_456_789_012L, 777L, 158_889_046_347_490L)]
    [InlineData("ratio", 2L, 3L, 666_667L)]
    [InlineData("ratio", -1L, 8_000_000L, 0L)]
    [InlineData("ratio", 150L, 1000L, 150_000L)]
    [InlineData("ratio", 1L, 3L, 333_333L)]
    [InlineData("round", 2_500_000L, 0L, 3L)]
    [InlineData("round", -2_500_000L, 0L, -3L)]
    [InlineData("round", 2_499_999L, 0L, 2L)]
    [InlineData("round", -1_500_001L, 0L, -2L)]
    public void ReferenceVectors(string op, long a, long b, long expected)
    {
        var actual = op switch
        {
            "mul" => (Fixed.FromRaw(a) * Fixed.FromRaw(b)).Raw,
            "div" => (Fixed.FromRaw(a) / Fixed.FromRaw(b)).Raw,
            "ratio" => Fixed.FromRatio(a, b).Raw,
            "round" => Fixed.FromRaw(a).RoundToLong(),
            _ => throw new ArgumentException(op),
        };

        Assert.Equal(expected, actual);
    }

    /// <summary>
    /// 10 000 rastgele işlem (toplama, çıkarma, çarpma, bölme); her sonuç SplitMix64 ile bir özete karışır.
    /// Python referansıyla aynı akış: işlenenler ±2^40 ham değer, bölende |b| &lt; 1000 ise ±1000.
    /// </summary>
    [Fact]
    public void ReferenceChain_10000Operations()
    {
        Assert.Equal(0x7B9880CD2594DDBAUL, Chain(20261223, 10000));
    }

    /// <summary>
    /// Tam 64 bit aralığında 10 000 çarpma, bölme ve oran: 128 bitlik ara hesap ve taşma algılama burada
    /// sınanır. Python'da bu akışın ~1 000'i taşma, ~100'ü sıfıra bölmedir; ikisi de özete sabit bir
    /// işaretle girer, yani taşmanın nerede algılandığı da referansla aynı olmalı.
    /// </summary>
    [Fact]
    public void ReferenceChain_FullRange_WithOverflowAndDivideByZero()
    {
        Assert.Equal(0x0BEE1AD372F66C9AUL, ChainWide(20261224, 10000));
    }

    private const ulong OverflowMark = 0x4F564552464C4F57UL; // "OVERFLOW"
    private const ulong DivZeroMark = 0x4449565A45524F00UL;  // "DIVZERO"

    internal static ulong ChainWide(ulong seed, int steps)
    {
        var rng = new XorShift128Plus(seed);
        ulong digest = 0;
        for (var i = 0; i < steps; i++)
        {
            var a = unchecked((long)rng.NextULong()) >> (int)(rng.NextULong() % 64);
            var b = unchecked((long)rng.NextULong()) >> (int)(rng.NextULong() % 64);
            var op = rng.NextULong() % 3;
            ulong r;
            try
            {
                r = unchecked((ulong)(op switch
                {
                    0 => (Fixed.FromRaw(a) * Fixed.FromRaw(b)).Raw,
                    1 => (Fixed.FromRaw(a) / Fixed.FromRaw(b)).Raw,
                    _ => Fixed.FromRatio(a, b).Raw,
                }));
            }
            catch (OverflowException)
            {
                r = OverflowMark;
            }
            catch (DivideByZeroException)
            {
                r = DivZeroMark;
            }

            digest = SplitMix64.Mix(digest ^ r);
        }

        return digest;
    }

    internal static ulong Chain(ulong seed, int steps)
    {
        var rng = new XorShift128Plus(seed);
        ulong digest = 0;
        const ulong span = 1UL << 41;
        const long half = 1L << 40;
        for (var i = 0; i < steps; i++)
        {
            var a = Fixed.FromRaw((long)(rng.NextULong() % span) - half);
            var bRaw = (long)(rng.NextULong() % span) - half;
            var op = rng.NextULong() % 4;
            Fixed r;
            switch (op)
            {
                case 0:
                    r = a + Fixed.FromRaw(bRaw);
                    break;
                case 1:
                    r = a - Fixed.FromRaw(bRaw);
                    break;
                case 2:
                    r = a * Fixed.FromRaw(bRaw);
                    break;
                default:
                    if (bRaw > -1000 && bRaw < 1000)
                    {
                        bRaw = bRaw >= 0 ? 1000 : -1000;
                    }

                    r = a / Fixed.FromRaw(bRaw);
                    break;
            }

            digest = SplitMix64.Mix(digest ^ unchecked((ulong)r.Raw));
        }

        return digest;
    }
}
