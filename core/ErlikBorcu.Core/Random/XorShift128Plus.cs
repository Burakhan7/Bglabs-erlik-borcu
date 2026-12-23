using System;

namespace ErlikBorcu.Core.Random
{
    /// <summary>
    /// xorshift128+ (Vigna 2014, a=23, b=18, c=5). Her platformda bit bit aynı diziyi verir; yalnızca
    /// tamsayı aritmetiği kullanır. System.Random kullanılmaz: algoritması .NET sürümleri arasında değişebilir.
    ///
    /// En düşük bitler en zayıf bitlerdir; bu yüzden küçük değerler her zaman üst bitlerden alınır.
    /// Örnek iş parçacıkları arasında paylaşılmaz.
    /// </summary>
    public sealed class XorShift128Plus
    {
        private ulong _s0;
        private ulong _s1;

        /// <summary>Tohumdan iki SplitMix64 adımıyla durum türetir; sıfır durum oluşmaz.</summary>
        public XorShift128Plus(ulong seed)
        {
            ulong state = seed;
            _s0 = SplitMix64.Next(ref state);
            _s1 = SplitMix64.Next(ref state);
            if ((_s0 | _s1) == 0)
            {
                _s1 = SplitMix64.Gamma;
            }
        }

        private XorShift128Plus(RandomState state)
        {
            _s0 = state.S0;
            _s1 = state.S1;
        }

        /// <summary>Şu anki durum; <see cref="FromState"/> ile kaldığı yerden sürdürülür.</summary>
        public RandomState State => new RandomState(_s0, _s1);

        /// <exception cref="ArgumentException">Durumun iki yarısı da sıfırsa: üreteç yalnızca sıfır üretirdi.</exception>
        public static XorShift128Plus FromState(RandomState state)
        {
            if ((state.S0 | state.S1) == 0)
            {
                throw new ArgumentException("xorshift128+ durumu tamamen sıfır olamaz.", nameof(state));
            }

            return new XorShift128Plus(state);
        }

        /// <summary>Sonraki 64 bitlik değer.</summary>
        public ulong NextULong()
        {
            unchecked
            {
                ulong s1 = _s0;
                ulong s0 = _s1;
                ulong result = s0 + s1;
                _s0 = s0;
                s1 ^= s1 << 23;
                _s1 = s1 ^ s0 ^ (s1 >> 18) ^ (s0 >> 5);
                return result;
            }
        }

        /// <summary>Sonraki 32 bitlik değer (64 bitlik çıktının üst yarısı).</summary>
        public uint NextUInt() => (uint)(NextULong() >> 32);

        /// <summary>[0, maxExclusive) aralığında, modulo yanlılığı olmayan tamsayı.</summary>
        public int NextInt(int maxExclusive) => NextInt(0, maxExclusive);

        /// <summary>
        /// [minInclusive, maxExclusive) aralığında, modulo yanlılığı olmayan tamsayı. Aralığın katına
        /// sığmayan değerler atılır ve yeniden çekilir (reddetme yöntemi); bu yüzden bir çağrı birden fazla
        /// çekiş harcayabilir.
        /// </summary>
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "maxExclusive, minInclusive'den büyük olmalı.");
            }

            ulong range = (ulong)((long)maxExclusive - minInclusive);
            return (int)(minInclusive + (long)NextBelow(range));
        }

        /// <summary>
        /// <b>Kapalı</b> aralıkta, [minInclusive, maxInclusive], modulo yanlılığı olmayan tamsayı; iki uç da
        /// çıkabilir. Aralık 64 bitin tamamıysa tek çekiş doğrudan kullanılır. Reddetme yöntemi
        /// <see cref="NextInt(int, int)"/> ile aynıdır.
        /// </summary>
        public long NextLongInclusive(long minInclusive, long maxInclusive)
        {
            if (maxInclusive < minInclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(maxInclusive), "maxInclusive, minInclusive'den küçük olamaz.");
            }

            unchecked
            {
                ulong range = (ulong)(maxInclusive - minInclusive) + 1UL;
                return range == 0 ? (long)NextULong() : (long)((ulong)minInclusive + NextBelow(range));
            }
        }

        /// <summary>Yazı tura: en üst bit.</summary>
        public bool NextBool() => (NextULong() >> 63) != 0;

        /// <summary>
        /// <paramref name="numerator"/>/<paramref name="denominator"/> olasılıkla true. Sonuç belli olsa da
        /// (pay 0 ya da pay = payda) her zaman çekiş yapılır; böylece çağrı dizisi sonuçtan bağımsız kalır.
        /// </summary>
        public bool Chance(int numerator, int denominator)
        {
            if (denominator <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(denominator), "payda pozitif olmalı.");
            }

            if (numerator < 0 || numerator > denominator)
            {
                throw new ArgumentOutOfRangeException(nameof(numerator), "pay 0 ile payda arasında olmalı.");
            }

            return NextBelow((ulong)denominator) < (ulong)numerator;
        }

        /// <summary>[0, range) aralığında sapmasız değer; range > 0.</summary>
        private ulong NextBelow(ulong range)
        {
            // range'in katı olan en büyük sınırın üstündeki değerler atılır.
            ulong limit = ulong.MaxValue - (ulong.MaxValue % range);
            ulong value;
            do
            {
                value = NextULong();
            }
            while (value >= limit);

            return value % range;
        }
    }
}
