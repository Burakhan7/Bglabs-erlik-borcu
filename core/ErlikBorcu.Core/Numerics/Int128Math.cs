using System;

namespace ErlikBorcu.Core.Numerics
{
    /// <summary>
    /// 128 bitlik ara sonuçla tamsayı çarp-böl. netstandard2.1'de Int128 olmadığı için elle yazılmıştır;
    /// yalnızca ulong toplama, kaydırma ve karşılaştırma kullanır, bu yüzden her platformda aynıdır.
    /// </summary>
    internal static class Int128Math
    {
        /// <summary>
        /// round(a × b / d); yarımda sıfırdan uzağa. Sonuç long'a sığmazsa <see cref="OverflowException"/>,
        /// d = 0 ise <see cref="DivideByZeroException"/>.
        /// </summary>
        internal static long MulDivRound(long a, long b, long d)
        {
            if (d == 0)
            {
                throw new DivideByZeroException();
            }

            var negative = (a < 0) ^ (b < 0) ^ (d < 0);
            var ua = Magnitude(a);
            var ub = Magnitude(b);
            var ud = Magnitude(d);

            Multiply(ua, ub, out var high, out var low);

            // Bölüm 64 bite sığmıyorsa sonuç zaten long'a sığmaz.
            if (high >= ud)
            {
                throw new OverflowException();
            }

            var quotient = Divide(high, low, ud, out var remainder);

            // Yarımda sıfırdan uzağa: kalan, bölenin yarısına eşit ya da büyükse büyüklüğü bir artır.
            if (remainder >= ud - remainder)
            {
                if (quotient == ulong.MaxValue)
                {
                    throw new OverflowException();
                }

                quotient++;
            }

            if (negative)
            {
                if (quotient > 1UL << 63)
                {
                    throw new OverflowException();
                }

                return unchecked((long)(0UL - quotient));
            }

            if (quotient > long.MaxValue)
            {
                throw new OverflowException();
            }

            return (long)quotient;
        }

        private static ulong Magnitude(long value) => value < 0 ? unchecked(0UL - (ulong)value) : (ulong)value;

        /// <summary>64 × 64 → 128 bit çarpım (high:low).</summary>
        private static void Multiply(ulong a, ulong b, out ulong high, out ulong low)
        {
            unchecked
            {
                ulong aLo = a & 0xFFFFFFFFUL, aHi = a >> 32;
                ulong bLo = b & 0xFFFFFFFFUL, bHi = b >> 32;

                ulong ll = aLo * bLo;
                ulong lh = aLo * bHi;
                ulong hl = aHi * bLo;
                ulong hh = aHi * bHi;

                ulong middle = (ll >> 32) + (lh & 0xFFFFFFFFUL) + (hl & 0xFFFFFFFFUL);
                low = (middle << 32) | (ll & 0xFFFFFFFFUL);
                high = hh + (lh >> 32) + (hl >> 32) + (middle >> 32);
            }
        }

        /// <summary>(high:low) / divisor; high &lt; divisor olmalı, böylece bölüm 64 bite sığar.</summary>
        private static ulong Divide(ulong high, ulong low, ulong divisor, out ulong remainder)
        {
            unchecked
            {
                ulong rem = high;
                ulong quotient = 0;
                for (var i = 63; i >= 0; i--)
                {
                    // rem < divisor her adımda korunur; kaydırmada taşan bit, gerçek değerin divisor'dan
                    // büyük olduğu anlamına gelir.
                    var carry = (rem >> 63) != 0;
                    rem = (rem << 1) | ((low >> i) & 1UL);
                    quotient <<= 1;
                    if (carry || rem >= divisor)
                    {
                        rem -= divisor;
                        quotient |= 1UL;
                    }
                }

                remainder = rem;
                return quotient;
            }
        }
    }
}
