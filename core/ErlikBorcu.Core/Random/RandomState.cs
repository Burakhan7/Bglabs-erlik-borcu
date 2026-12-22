using System;

namespace ErlikBorcu.Core.Random
{
    /// <summary>
    /// <see cref="XorShift128Plus"/>'ın tam durumu. Kaydedilip <see cref="XorShift128Plus.FromState"/>
    /// ile geri yüklendiğinde dizi kaldığı yerden aynen sürer (kayıt ve yeniden oynatma için).
    /// </summary>
    public readonly struct RandomState : IEquatable<RandomState>
    {
        public RandomState(ulong s0, ulong s1)
        {
            S0 = s0;
            S1 = s1;
        }

        public ulong S0 { get; }

        public ulong S1 { get; }

        public bool Equals(RandomState other) => S0 == other.S0 && S1 == other.S1;

        public override bool Equals(object? obj) => obj is RandomState other && Equals(other);

        public override int GetHashCode() => (S0 ^ (S1 * SplitMix64.Gamma)).GetHashCode();

        public override string ToString() => $"{S0:X16}:{S1:X16}";

        public static bool operator ==(RandomState left, RandomState right) => left.Equals(right);

        public static bool operator !=(RandomState left, RandomState right) => !left.Equals(right);
    }
}
