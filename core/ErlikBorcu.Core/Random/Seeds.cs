using System;

namespace ErlikBorcu.Core.Random
{
    /// <summary>
    /// Seed hiyerarşisi: hesap → kuşak → iniş → sefer → reroll. Her düzeyin kendi türü vardır ve bir alt
    /// seed yalnızca bir üst düzeyin türünden türetilebilir; yanlış düzeyde türetme derlenmez.
    ///
    /// Türetme: alt = Mix(Mix(üst ^ düzey etiketi) ^ alt kimlik). Mix birebir olduğu için aynı üst seed'in
    /// farklı kimlikli çocukları her zaman farklıdır; kardeşler birbirinin dizisini etkilemez, çünkü her
    /// biri yalnızca üst seed'den ve kendi kimliğinden hesaplanır. Düzey etiketi, aynı sayının farklı
    /// düzeylerde aynı seed'i vermesini önler.
    ///
    /// Etiketler ya da formül değişirse kayıtlı oyunlar ve yeniden oynatmalar bozulur.
    /// </summary>
    internal static class SeedDerivation
    {
        // 8 baytlık ASCII etiketler, büyük uçtan: "LINEAGE_", "DESCENT_", "EXPEDITN", "REROLL__".
        internal const ulong Lineage = 0x4C494E454147455FUL;
        internal const ulong Descent = 0x44455343454E545FUL;
        internal const ulong Expedition = 0x455850454449544EUL;
        internal const ulong Reroll = 0x5245524F4C4C5F5FUL;

        internal static ulong Derive(ulong parent, ulong levelTag, ulong childId) =>
            SplitMix64.Mix(SplitMix64.Mix(parent ^ levelTag) ^ childId);
    }


    /// <summary>Hesabın kök seed'i. Sunucu hesap açılırken bir kez üretir ve saklar.</summary>
    public readonly struct AccountSeed : IEquatable<AccountSeed>
    {
        public AccountSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        /// <param name="lineageIndex">Kuşağın sırası (0'dan).</param>
        public LineageSeed Lineage(ulong lineageIndex) =>
            new LineageSeed(SeedDerivation.Derive(Value, SeedDerivation.Lineage, lineageIndex));

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(AccountSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is AccountSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"AccountSeed({Value:X16})";

        public static bool operator ==(AccountSeed left, AccountSeed right) => left.Equals(right);

        public static bool operator !=(AccountSeed left, AccountSeed right) => !left.Equals(right);
    }

    /// <summary>Bir kuşağın (Erlik'in bir mirasçısının) seed'i.</summary>
    public readonly struct LineageSeed : IEquatable<LineageSeed>
    {
        public LineageSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        /// <param name="descentIndex">Bu kuşaktaki inişin sırası (0'dan).</param>
        public DescentSeed Descent(ulong descentIndex) =>
            new DescentSeed(SeedDerivation.Derive(Value, SeedDerivation.Descent, descentIndex));

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(LineageSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is LineageSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"LineageSeed({Value:X16})";

        public static bool operator ==(LineageSeed left, LineageSeed right) => left.Equals(right);

        public static bool operator !=(LineageSeed left, LineageSeed right) => !left.Equals(right);
    }

    /// <summary>Tamu'ya bir inişin seed'i.</summary>
    public readonly struct DescentSeed : IEquatable<DescentSeed>
    {
        public DescentSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        /// <param name="expeditionIndex">Bu inişteki seferin sırası (0'dan).</param>
        public ExpeditionSeed Expedition(ulong expeditionIndex) =>
            new ExpeditionSeed(SeedDerivation.Derive(Value, SeedDerivation.Expedition, expeditionIndex));

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(DescentSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is DescentSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"DescentSeed({Value:X16})";

        public static bool operator ==(DescentSeed left, DescentSeed right) => left.Equals(right);

        public static bool operator !=(DescentSeed left, DescentSeed right) => !left.Equals(right);
    }

    /// <summary>Bir seferin seed'i.</summary>
    public readonly struct ExpeditionSeed : IEquatable<ExpeditionSeed>
    {
        public ExpeditionSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        /// <param name="rerollIndex">Bu seferdeki reroll'un sırası (0'dan).</param>
        public RerollSeed Reroll(ulong rerollIndex) =>
            new RerollSeed(SeedDerivation.Derive(Value, SeedDerivation.Reroll, rerollIndex));

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(ExpeditionSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is ExpeditionSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"ExpeditionSeed({Value:X16})";

        public static bool operator ==(ExpeditionSeed left, ExpeditionSeed right) => left.Equals(right);

        public static bool operator !=(ExpeditionSeed left, ExpeditionSeed right) => !left.Equals(right);
    }

    /// <summary>Bir reroll'un ("kaderi dövmek") seed'i. Hiyerarşinin son düzeyi.</summary>
    public readonly struct RerollSeed : IEquatable<RerollSeed>
    {
        public RerollSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(RerollSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is RerollSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"RerollSeed({Value:X16})";

        public static bool operator ==(RerollSeed left, RerollSeed right) => left.Equals(right);

        public static bool operator !=(RerollSeed left, RerollSeed right) => !left.Equals(right);
    }
}
