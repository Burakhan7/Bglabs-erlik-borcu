using ErlikBorcu.Core.Numerics;

namespace ErlikBorcu.Core.Tests;

public class FixedTests
{
    private static Fixed R(long raw) => Fixed.FromRaw(raw);

    private static Fixed I(long value) => Fixed.FromInt(value);

    [Fact]
    public void Scale_IsOneMillion_AndOneIsScale()
    {
        Assert.Equal(1_000_000L, Fixed.Scale);
        Assert.Equal(Fixed.Scale, Fixed.One.Raw);
        Assert.Equal(0L, Fixed.Zero.Raw);
        Assert.Equal(1L, Fixed.Epsilon.Raw);
    }

    // ---- Dönüşümler ----

    [Fact]
    public void FromInt_AndScaledIntegers()
    {
        Assert.Equal(7_000_000L, I(7).Raw);
        Assert.Equal(-3_000_000L, I(-3).Raw);
        Assert.Equal(150_000L, Fixed.FromPermille(150).Raw);
        Assert.Equal(150_000L, Fixed.FromPercent(15).Raw);
        Assert.Equal(-1_000L, Fixed.FromPermille(-1).Raw);
        Assert.Equal(2_500_000L, Fixed.FromRatio(5, 2).Raw);
        Assert.Equal(333_333L, Fixed.FromRatio(1, 3).Raw);
        Assert.Equal(666_667L, Fixed.FromRatio(2, 3).Raw);
        Assert.Equal(-666_667L, Fixed.FromRatio(-2, 3).Raw);
        Assert.Equal(-666_667L, Fixed.FromRatio(2, -3).Raw);
        Assert.Equal(666_667L, Fixed.FromRatio(-2, -3).Raw);
    }

    [Theory]
    [InlineData(2_500_000L, 3L)]
    [InlineData(-2_500_000L, -3L)]
    [InlineData(2_499_999L, 2L)]
    [InlineData(-2_499_999L, -2L)]
    [InlineData(1_500_000L, 2L)]
    [InlineData(-1_500_001L, -2L)]
    [InlineData(499_999L, 0L)]
    [InlineData(-500_000L, -1L)]
    [InlineData(0L, 0L)]
    public void RoundToLong_HalfAwayFromZero(long raw, long expected)
    {
        Assert.Equal(expected, R(raw).RoundToLong());
    }

    [Fact]
    public void RoundToLong_WorksAtTheEdges()
    {
        Assert.Equal(long.MaxValue / Fixed.Scale + 1, Fixed.MaxValue.RoundToLong()); // .775807 yukarı
        Assert.Equal(long.MinValue / Fixed.Scale - 1, Fixed.MinValue.RoundToLong());
    }

    // ---- Aritmetik ve yuvarlama ----

    [Fact]
    public void AddSub_AreExact()
    {
        Assert.Equal(R(3_500_001), R(1_000_001) + R(2_500_000));
        Assert.Equal(R(-1_499_999), R(1_000_001) - R(2_500_000));
        Assert.Equal(R(-5), -R(5));
    }

    [Theory]
    [InlineData(2_500_000L, 1_500_000L, 3_750_000L)]     // 2.5 × 1.5 = 3.75
    [InlineData(-2_500_000L, 1_500_000L, -3_750_000L)]
    [InlineData(1L, 500_000L, 1L)]                        // 0.0000005 → yarım, sıfırdan uzağa
    [InlineData(-1L, 500_000L, -1L)]
    [InlineData(1L, 499_999L, 0L)]
    [InlineData(-7_000_001L, 3L, -21L)]                   // -21.000003e-6 → -21e-6
    public void Multiply_RoundsHalfAwayFromZero(long a, long b, long expected)
    {
        Assert.Equal(expected, (R(a) * R(b)).Raw);
        Assert.Equal(expected, (R(b) * R(a)).Raw);
    }

    [Theory]
    [InlineData(1_000_000L, 3_000_000L, 333_333L)]        // 1/3
    [InlineData(2_000_000L, 3_000_000L, 666_667L)]        // 2/3
    [InlineData(-2_000_000L, 3_000_000L, -666_667L)]
    [InlineData(2_000_000L, -3_000_000L, -666_667L)]
    [InlineData(5L, 10_000_000L, 1L)]                     // 0.0000005 → 0.000001
    [InlineData(-5L, 10_000_000L, -1L)]
    [InlineData(7L, 2_000_000L, 4L)]                      // 3.5e-6 → 4e-6
    public void Divide_RoundsHalfAwayFromZero(long a, long b, long expected)
    {
        Assert.Equal(expected, (R(a) / R(b)).Raw);
    }

    [Fact]
    public void IntegerOperands()
    {
        Assert.Equal(R(7_500_000), R(2_500_000) * 3);
        Assert.Equal(R(7_500_000), 3 * R(2_500_000));
        Assert.Equal(R(833_333), R(2_500_000) / 3);
        Assert.Equal(R(-833_333), R(-2_500_000) / 3);
        Assert.Equal(R(2), R(5) / 3);   // 1.67 → 2
        Assert.Equal(R(-2), R(-5) / 3);
    }

    [Fact]
    public void Multiply_UsesA128BitIntermediate()
    {
        // 3 037 000 499.975 × 3 = 9 111 001 499.925: ham çarpım (≈ 9.1e21) 64 bite sığmaz ama sonuç sığar.
        var a = R(3_037_000_499_975_000L);
        var product = a * R(3_000_000);
        Assert.Equal(9_111_001_499_925_000L, product.Raw);
    }

    [Fact]
    public void DivideByZero_Throws()
    {
        Assert.Throws<DivideByZeroException>(() => R(1) / Fixed.Zero);
        Assert.Throws<DivideByZeroException>(() => R(1) / 0L);
        Assert.Throws<DivideByZeroException>(() => Fixed.FromRatio(1, 0));
    }

    // ---- Taşma ----

    [Fact]
    public void Overflow_Throws_NeverWrapsSilently()
    {
        Assert.Throws<OverflowException>(() => Fixed.MaxValue + Fixed.Epsilon);
        Assert.Throws<OverflowException>(() => Fixed.MinValue - Fixed.Epsilon);
        Assert.Throws<OverflowException>(() => -Fixed.MinValue);
        Assert.Throws<OverflowException>(() => Fixed.Abs(Fixed.MinValue));
        Assert.Throws<OverflowException>(() => Fixed.MaxValue * I(2));
        Assert.Throws<OverflowException>(() => Fixed.MinValue * I(2));
        Assert.Throws<OverflowException>(() => Fixed.MinValue * I(-1));
        Assert.Throws<OverflowException>(() => Fixed.MaxValue * Fixed.MaxValue);
        Assert.Throws<OverflowException>(() => Fixed.MaxValue / Fixed.FromRatio(1, 2));
        Assert.Throws<OverflowException>(() => Fixed.MaxValue / Fixed.Epsilon);
        Assert.Throws<OverflowException>(() => Fixed.MaxValue * 2L);
        Assert.Throws<OverflowException>(() => Fixed.FromInt(long.MaxValue / Fixed.Scale + 1));
        Assert.Throws<OverflowException>(() => Fixed.FromInt(long.MinValue / Fixed.Scale - 1));
        Assert.Throws<OverflowException>(() => Fixed.FromRatio(long.MaxValue, 1));
    }

    [Fact]
    public void Boundaries_ThatFit_DoNotThrow()
    {
        Assert.Equal(Fixed.MaxValue, Fixed.MaxValue * Fixed.One);
        Assert.Equal(Fixed.MinValue, Fixed.MinValue * Fixed.One);
        Assert.Equal(Fixed.MinValue, Fixed.MinValue / Fixed.One);
        Assert.Equal(-Fixed.MaxValue, Fixed.MaxValue * -Fixed.One);
        Assert.Equal(Fixed.MinValue, R(long.MinValue / 2) * I(2));
        Assert.Equal(long.MaxValue / Fixed.Scale * Fixed.Scale, Fixed.FromInt(long.MaxValue / Fixed.Scale).Raw);
        Assert.Equal(long.MinValue / Fixed.Scale * Fixed.Scale, Fixed.FromInt(long.MinValue / Fixed.Scale).Raw);
        Assert.Equal(R(long.MaxValue / 2 + 1), Fixed.MaxValue / 2L); // .5 yukarı
        Assert.Equal(Fixed.MinValue + Fixed.MaxValue, -Fixed.Epsilon);
    }

    // ---- Karşılaştırma, Min/Max/Clamp, eşitlik ----

    [Fact]
    public void Comparison_MinMaxClamp()
    {
        var a = R(-5);
        var b = R(7);

        Assert.True(a < b && b > a && a <= R(-5) && b >= R(7) && a <= b && a != b);
        Assert.False(a > b || b < a || a >= b || b <= a || a == b);
        Assert.Equal(-1, a.CompareTo(b));
        Assert.Equal(1, b.CompareTo(a));
        Assert.Equal(0, a.CompareTo(R(-5)));
        Assert.Equal(1, a.CompareTo(null));
        Assert.Throws<ArgumentException>(() => a.CompareTo((object)5L));

        Assert.Equal(a, Fixed.Min(a, b));
        Assert.Equal(b, Fixed.Max(a, b));
        Assert.Equal(R(0), Fixed.Clamp(R(0), a, b));
        Assert.Equal(a, Fixed.Clamp(R(-100), a, b));
        Assert.Equal(b, Fixed.Clamp(R(100), a, b));
        Assert.Throws<ArgumentException>(() => Fixed.Clamp(R(0), b, a));

        Assert.Equal(R(5), Fixed.Abs(a));
        Assert.Equal(-1, a.Sign);
        Assert.Equal(0, Fixed.Zero.Sign);
        Assert.Equal(1, b.Sign);
    }

    [Fact]
    public void Equality_AndHash()
    {
        Assert.Equal(Fixed.FromPercent(15), Fixed.FromPermille(150));
        Assert.True(Fixed.FromPercent(15).Equals((object)Fixed.FromRaw(150_000)));
        Assert.False(Fixed.One.Equals((object)1L));
        Assert.Equal(Fixed.FromPercent(15).GetHashCode(), Fixed.FromRaw(150_000).GetHashCode());
        Assert.Equal(2, new HashSet<Fixed> { R(1), R(1), R(2) }.Count);

        var sorted = new List<Fixed> { R(3), R(-1), R(2) };
        sorted.Sort();
        Assert.Equal(new[] { R(-1), R(2), R(3) }, sorted);
    }

    [Theory]
    [InlineData(0L, "0.000000")]
    [InlineData(1_500_000L, "1.500000")]
    [InlineData(-1_500_000L, "-1.500000")]
    [InlineData(-1L, "-0.000001")]
    [InlineData(long.MaxValue, "9223372036854.775807")]
    [InlineData(long.MinValue, "-9223372036854.775808")]
    public void ToString_IsInvariantWithSixDigits(long raw, string expected)
    {
        Assert.Equal(expected, R(raw).ToString());
    }
}
