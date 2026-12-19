using System;

namespace ErlikBorcu.Core
{
    /// <summary>
    /// Tohumdan (seed) üretilen, her platformda bit bit aynı sonucu veren rastgele sayı üreteci.
    /// System.Random'ın algoritması .NET sürümleri arasında değişebildiği için çekirdek bunu kullanır.
    /// Algoritma: SplitMix64. Yalnızca tamsayı aritmetiği kullanır (float/double yok).
    /// </summary>
    public sealed class DeterministicRandom
    {
        private ulong _state;

        public DeterministicRandom(ulong seed)
        {
            _state = seed;
        }

        /// <summary>Üretecin şu anki durumu; kaydedip <see cref="FromState"/> ile kaldığı yerden sürdürülebilir.</summary>
        public ulong State => _state;

        public static DeterministicRandom FromState(ulong state) => new DeterministicRandom(state);

        /// <summary>Sonraki 64 bitlik değer.</summary>
        public ulong NextUInt64()
        {
            unchecked
            {
                _state += 0x9E3779B97F4A7C15UL;
                ulong z = _state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>[minInclusive, maxExclusive) aralığında, sapmasız (rejection sampling) tamsayı.</summary>
        public int Next(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "maxExclusive, minInclusive'den büyük olmalı.");
            }

            ulong range = (ulong)((long)maxExclusive - minInclusive);
            // range'in katı olan en büyük sınırın üstündeki değerleri at: modulo sapmasını önler.
            ulong limit = ulong.MaxValue - (ulong.MaxValue % range);
            ulong value;
            do
            {
                value = NextUInt64();
            }
            while (value >= limit);

            return (int)((long)minInclusive + (long)(value % range));
        }
    }
}
