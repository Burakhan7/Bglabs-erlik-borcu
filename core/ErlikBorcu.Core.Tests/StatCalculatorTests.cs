using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Stats;

namespace ErlikBorcu.Core.Tests;

public class StatCalculatorTests
{
    private const StatType Dmg = StatType.Damage;

    private static Fixed I(long v) => Fixed.FromInt(v);

    private static Fixed Q(long n, long d) => Fixed.FromRatio(n, d);

    private static StatModifier Flat(Fixed v) => StatModifier.Flat(Dmg, v);

    private static StatModifier Pct(long percent) => StatModifier.Percent(Dmg, Fixed.FromPercent(percent));

    private static StatModifier Mul(Fixed v) => StatModifier.Multiplier(Dmg, v);

    // ---- Elle hesaplanmış örnekler: düz → yüzde → çarpan ----

    [Fact]
    public void HandExample1_FlatThenPercentThenMultipliers()
    {
        // (100 + 20 + 5) = 125
        // 125 × (1 + 0.10 + 0.15) = 156.25
        // 156.25 × 1.1 = 171.875;  171.875 × 1.5 = 257.8125
        var mods = new[] { Mul(Q(3, 2)), Pct(10), Flat(I(20)), Mul(Q(11, 10)), Pct(15), Flat(I(5)) };
        Assert.Equal(Fixed.FromRaw(257_812_500), StatCalculator.Compute(Dmg, I(100), mods));
    }

    [Fact]
    public void HandExample2_RoundingAtEveryMultiplierStep()
    {
        // Çarpanlar küçükten büyüğe: 1/7 = 0.142857, 1/3 = 0.333333, 3.
        // 7 × 0.142857 = 0.999999
        // 0.999999 × 0.333333 = 0.333332666667 → 0.333333 (yuvarlama)
        // 0.333333 × 3 = 0.999999      (kesin hesap 1 olurdu: her adım yuvarlanır)
        var mods = new[] { Mul(Q(1, 3)), Mul(I(3)), Mul(Q(1, 7)) };
        Assert.Equal(Fixed.FromRaw(999_999), StatCalculator.Compute(Dmg, I(7), mods));
    }

    [Fact]
    public void HandExample3_NegativeValues()
    {
        // (-10 + -5) = -15;  -15 × (1 + 0.5) = -22.5;  -22.5 × 0.9 = -20.25
        var mods = new[] { Mul(Q(9, 10)), Flat(I(-5)), Pct(50) };
        Assert.Equal(Fixed.FromRaw(-20_250_000), StatCalculator.Compute(Dmg, I(-10), mods));
    }

    [Fact]
    public void HandExample4_PercentsAreSummedNotCompounded()
    {
        // 200 × (1 + 0.5 + 0.5) = 400   (bileşik olsaydı 200 × 1.5 × 1.5 = 450)
        var mods = new[] { Pct(50), Pct(50) };
        Assert.Equal(I(400), StatCalculator.Compute(Dmg, I(200), mods));
    }

    [Fact]
    public void HandExample5_PercentRoundedOnce()
    {
        // (33.3 + 0.333333) = 33.633333;  × 0.75 = 25.22499975 → 25.225000
        var mods = new[] { Flat(Q(1, 3)), Pct(-25) };
        Assert.Equal(Fixed.FromRaw(25_225_000), StatCalculator.Compute(Dmg, Q(333, 10), mods));
    }

    [Fact]
    public void NoModifiers_ReturnsBase()
    {
        Assert.Equal(Q(123, 7), StatCalculator.Compute(Dmg, Q(123, 7), Array.Empty<StatModifier>()));
    }

    [Fact]
    public void OtherStats_AreIgnored()
    {
        var mods = new[]
        {
            Flat(I(10)),
            StatModifier.Flat(StatType.Speed, I(1000)),
            StatModifier.Multiplier(StatType.Toughness, I(0)),
        };
        Assert.Equal(I(15), StatCalculator.Compute(Dmg, I(5), mods));
        Assert.Equal(I(1001), StatCalculator.Compute(StatType.Speed, I(1), mods));
        Assert.Equal(Fixed.Zero, StatCalculator.Compute(StatType.Toughness, I(50), mods));
    }

    // ---- Python referans vektörleri ----

    [Fact]
    public void ReferenceVectors()
    {
        Assert.Equal(257_812_500L, StatCalculator.Compute(Dmg, I(100),
            new[] { Flat(I(20)), Flat(I(5)), Pct(10), Pct(15), Mul(Q(3, 2)), Mul(Q(11, 10)) }).Raw);
        Assert.Equal(39_238_903L, StatCalculator.Compute(Dmg, Q(333, 10),
            new[] { Flat(Q(1, 3)), Pct(-25), Mul(Q(7, 3)), Mul(Q(2, 3)) }).Raw);
        Assert.Equal(999_999L, StatCalculator.Compute(Dmg, I(7),
            new[] { Mul(Q(1, 3)), Mul(Q(3, 1)), Mul(Q(1, 7)) }).Raw);
        Assert.Equal(-20_250_000L, StatCalculator.Compute(Dmg, I(-10),
            new[] { Flat(I(-5)), Pct(50), Mul(Q(9, 10)) }).Raw);
    }

    // ---- Sıradan bağımsızlık ----

    [Fact]
    public void AllPermutations_GiveTheSameResult()
    {
        var mods = new[] { Mul(I(3)), Flat(Q(1, 3)), Mul(Q(1, 7)), Pct(-25), Mul(Q(1, 3)), Flat(I(4)), Pct(12) };
        var expected = StatCalculator.Compute(Dmg, Q(333, 10), mods);

        var count = 0;
        foreach (var permutation in Permutations(mods))
        {
            Assert.Equal(expected, StatCalculator.Compute(Dmg, Q(333, 10), permutation));
            count++;
        }

        Assert.Equal(5040, count);
    }

    [Fact]
    public void RandomShuffles_OfALargeSet_GiveTheSameResult()
    {
        var rng = new XorShift128Plus(42);
        var mods = new List<StatModifier>();
        for (var i = 0; i < 40; i++)
        {
            var value = Fixed.FromRaw(rng.NextInt(1, 2_000_000));
            mods.Add(new StatModifier((StatType)rng.NextInt(3), (ModifierKind)rng.NextInt(3), value));
        }

        var expected = new[] { StatType.Damage, StatType.Toughness, StatType.Speed }
            .Select(s => StatCalculator.Compute(s, I(50), mods))
            .ToArray();

        for (var round = 0; round < 200; round++)
        {
            // Fisher–Yates, deterministik RNG ile.
            for (var i = mods.Count - 1; i > 0; i--)
            {
                var j = rng.NextInt(i + 1);
                (mods[i], mods[j]) = (mods[j], mods[i]);
            }

            Assert.Equal(expected[0], StatCalculator.Compute(StatType.Damage, I(50), mods));
            Assert.Equal(expected[1], StatCalculator.Compute(StatType.Toughness, I(50), mods));
            Assert.Equal(expected[2], StatCalculator.Compute(StatType.Speed, I(50), mods));
        }
    }

    [Fact]
    public void NaiveArrivalOrder_WouldDiffer_SoTheCanonicalOrderMatters()
    {
        // Geliş sırasıyla çarpılsaydı: 7 × 3 = 21; × 0.142857 = 2.999997; × 0.333333 = 0.999998.
        // Hesaplayıcı çarpanları sıraladığı için iki sıra da 0.999999 verir.
        var naive = I(7) * I(3) * Q(1, 7) * Q(1, 3);
        Assert.Equal(Fixed.FromRaw(999_998), naive);

        Assert.Equal(Fixed.FromRaw(999_999), StatCalculator.Compute(Dmg, I(7), new[] { Mul(I(3)), Mul(Q(1, 7)), Mul(Q(1, 3)) }));
        Assert.Equal(Fixed.FromRaw(999_999), StatCalculator.Compute(Dmg, I(7), new[] { Mul(Q(1, 3)), Mul(Q(1, 7)), Mul(I(3)) }));
    }

    [Fact]
    public void Overflow_Propagates()
    {
        Assert.Throws<OverflowException>(() =>
            StatCalculator.Compute(Dmg, Fixed.MaxValue, new[] { Mul(I(2)) }));
    }

    [Fact]
    public void EnumValues_AreStable()
    {
        // Kayıtlı veride kullanılabilir: sayılar değişmez, yeni değer sona eklenir.
        Assert.Equal(new[] { 0, 1, 2 }, Enum.GetValues(typeof(StatType)).Cast<int>().ToArray());
        Assert.Equal(new[] { "Damage", "Toughness", "Speed" }, Enum.GetNames(typeof(StatType)));
        Assert.Equal(new[] { 0, 1, 2 }, Enum.GetValues(typeof(ModifierKind)).Cast<int>().ToArray());
        Assert.Equal(new[] { "Flat", "Percent", "Multiplier" }, Enum.GetNames(typeof(ModifierKind)));
    }

    private static IEnumerable<StatModifier[]> Permutations(StatModifier[] items)
    {
        if (items.Length <= 1)
        {
            yield return items;
            yield break;
        }

        for (var i = 0; i < items.Length; i++)
        {
            var rest = items.Where((_, k) => k != i).ToArray();
            foreach (var tail in Permutations(rest))
            {
                yield return new[] { items[i] }.Concat(tail).ToArray();
            }
        }
    }
}
