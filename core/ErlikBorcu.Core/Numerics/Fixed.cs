using System;

namespace ErlikBorcu.Core.Numerics
{
    /// <summary>
    /// Ondalık sabit noktalı sayı: değer = <see cref="Raw"/> / <see cref="Scale"/>. Ölçek 10^6'dır, yani
    /// 1.0 = 1_000_000. Bütün işlemler tamsayıdır; platformdan bağımsız, bit düzeyinde aynı sonuç verir.
    ///
    /// <para><b>Yuvarlama</b> tek kuraldır ve her yerde aynıdır: en yakına, yarımda sıfırdan uzağa
    /// (2.5 → 3, -2.5 → -3). Çarpma, bölme, oran ve tamsayıya çevirme bunu kullanır; toplama ve çıkarma kesindir.</para>
    ///
    /// <para><b>Taşma</b> sessiz değildir: sonuç aralığa sığmazsa <see cref="OverflowException"/> atılır;
    /// sıfıra bölme <see cref="DivideByZeroException"/> atar. Doygunluk (saturation) yoktur.</para>
    ///
    /// <para>float, double ya da decimal'den dönüşüm yoktur: değerler tamsayıdan ya da ölçekli tamsayıdan
    /// (binde bir, yüzde puanı, pay/payda) gelir.</para>
    /// </summary>
    public readonly struct Fixed : IEquatable<Fixed>, IComparable<Fixed>, IComparable
    {
        /// <summary>Ölçek: 1.0'ın ham değeri. Tek tanım yeri burasıdır; değişirse kayıtlı değerler bozulur.</summary>
        public const long Scale = 1_000_000;

        /// <summary><see cref="Scale"/>'in ondalık basamak sayısı (metin biçimi için).</summary>
        private const int FractionDigits = 6;

        private Fixed(long raw)
        {
            Raw = raw;
        }

        /// <summary>Ham değer (değer × <see cref="Scale"/>).</summary>
        public long Raw { get; }

        public static Fixed Zero => default;

        public static Fixed One => new Fixed(Scale);

        /// <summary>En küçük pozitif adım: 0.000001.</summary>
        public static Fixed Epsilon => new Fixed(1);

        public static Fixed MinValue => new Fixed(long.MinValue);

        public static Fixed MaxValue => new Fixed(long.MaxValue);

        /// <summary>Ham değerden kurar (saklanmış değeri geri okumak için).</summary>
        public static Fixed FromRaw(long raw) => new Fixed(raw);

        /// <summary>Tamsayıdan kurar. Sığmazsa taşma hatası.</summary>
        public static Fixed FromInt(long value) => new Fixed(checked(value * Scale));

        /// <summary>
        /// <paramref name="numerator"/> / <paramref name="denominator"/> oranından kurar; tam bölünmezse
        /// yuvarlama kuralıyla. Ölçekli tamsayılar için: FromRatio(150, 1000) = 0.15.
        /// </summary>
        public static Fixed FromRatio(long numerator, long denominator) =>
            new Fixed(Int128Math.MulDivRound(numerator, Scale, denominator));

        /// <summary>Binde bir biriminden: FromPermille(150) = 0.15.</summary>
        public static Fixed FromPermille(long permille) => FromRatio(permille, 1000);

        /// <summary>Yüzde puanından: FromPercent(15) = 0.15.</summary>
        public static Fixed FromPercent(long percent) => FromRatio(percent, 100);

        /// <summary>Yuvarlama kuralıyla en yakın tamsayı (yarımda sıfırdan uzağa).</summary>
        public long RoundToLong() => Int128Math.MulDivRound(Raw, 1, Scale);

        public static Fixed operator +(Fixed a, Fixed b) => new Fixed(checked(a.Raw + b.Raw));

        public static Fixed operator -(Fixed a, Fixed b) => new Fixed(checked(a.Raw - b.Raw));

        public static Fixed operator -(Fixed a) => new Fixed(checked(-a.Raw));

        /// <summary>a × b, yuvarlama kuralıyla. Ara çarpım 128 bittir; yalnızca sonuç sığmazsa taşar.</summary>
        public static Fixed operator *(Fixed a, Fixed b) => new Fixed(Int128Math.MulDivRound(a.Raw, b.Raw, Scale));

        /// <summary>a ÷ b, yuvarlama kuralıyla.</summary>
        public static Fixed operator /(Fixed a, Fixed b) => new Fixed(Int128Math.MulDivRound(a.Raw, Scale, b.Raw));

        /// <summary>Tamsayıyla çarpma; kesindir.</summary>
        public static Fixed operator *(Fixed a, long b) => new Fixed(checked(a.Raw * b));

        /// <summary>Tamsayıyla çarpma; kesindir.</summary>
        public static Fixed operator *(long a, Fixed b) => new Fixed(checked(a * b.Raw));

        /// <summary>Tamsayıya bölme, yuvarlama kuralıyla.</summary>
        public static Fixed operator /(Fixed a, long b) => new Fixed(Int128Math.MulDivRound(a.Raw, 1, b));

        public static bool operator ==(Fixed a, Fixed b) => a.Raw == b.Raw;

        public static bool operator !=(Fixed a, Fixed b) => a.Raw != b.Raw;

        public static bool operator <(Fixed a, Fixed b) => a.Raw < b.Raw;

        public static bool operator >(Fixed a, Fixed b) => a.Raw > b.Raw;

        public static bool operator <=(Fixed a, Fixed b) => a.Raw <= b.Raw;

        public static bool operator >=(Fixed a, Fixed b) => a.Raw >= b.Raw;

        public static Fixed Min(Fixed a, Fixed b) => a.Raw <= b.Raw ? a : b;

        public static Fixed Max(Fixed a, Fixed b) => a.Raw >= b.Raw ? a : b;

        /// <summary><paramref name="value"/>'yu [min, max] aralığına sıkıştırır. min > max ise hata.</summary>
        public static Fixed Clamp(Fixed value, Fixed min, Fixed max)
        {
            if (min.Raw > max.Raw)
            {
                throw new ArgumentException("min, max'tan büyük olamaz.", nameof(min));
            }

            return value.Raw < min.Raw ? min : value.Raw > max.Raw ? max : value;
        }

        /// <summary>Mutlak değer. <see cref="MinValue"/> için taşma hatası.</summary>
        public static Fixed Abs(Fixed value) => value.Raw < 0 ? -value : value;

        public int Sign => Raw > 0 ? 1 : Raw < 0 ? -1 : 0;

        public bool Equals(Fixed other) => Raw == other.Raw;

        public override bool Equals(object? obj) => obj is Fixed other && Equals(other);

        public override int GetHashCode() => Raw.GetHashCode();

        public int CompareTo(Fixed other) => Raw.CompareTo(other.Raw);

        public int CompareTo(object? obj)
        {
            if (obj is null)
            {
                return 1;
            }

            if (obj is Fixed other)
            {
                return CompareTo(other);
            }

            throw new ArgumentException("Fixed bekleniyordu.", nameof(obj));
        }

        /// <summary>Kültürden bağımsız, tam altı ondalık basamak: "-12.345600".</summary>
        public override string ToString()
        {
            var negative = Raw < 0;
            var magnitude = negative ? unchecked(0UL - (ulong)Raw) : (ulong)Raw;
            var whole = magnitude / Scale;
            var fraction = magnitude % Scale;
            return (negative ? "-" : string.Empty) + whole.ToString(System.Globalization.CultureInfo.InvariantCulture) + "." +
                   fraction.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(FractionDigits, '0');
        }
    }
}
