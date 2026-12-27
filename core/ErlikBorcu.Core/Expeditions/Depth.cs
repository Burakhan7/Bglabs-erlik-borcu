using System;
using ErlikBorcu.Core.Numerics;

namespace ErlikBorcu.Core.Expeditions
{
    /// <summary>
    /// Kat ilerlemesi: derinlik yüzdesi, onbinde bir tamsayı olarak (0-10000; 10000 = %100). Yüzde 100'de boss
    /// kapısı açılır ve derinlik bunu geçmez. Tamsayı olduğu için birikim yuvarlama hatası taşımaz.
    /// </summary>
    public readonly struct Depth : IEquatable<Depth>, IComparable<Depth>
    {
        public static readonly Depth Zero = default;

        public static readonly Depth Full = new Depth(ExpeditionBalance.FullDepth);

        private Depth(int basisPoints)
        {
            BasisPoints = basisPoints;
        }

        /// <summary>Onbinde bir: 2550 = %25.50.</summary>
        public int BasisPoints { get; }

        /// <summary>Yüzde olarak (0-100).</summary>
        public Fixed Percent => Fixed.FromRatio(BasisPoints, 100);

        /// <summary>Boss kapısı açık mı.</summary>
        public bool IsFull => BasisPoints >= ExpeditionBalance.FullDepth;

        public static Depth FromBasisPoints(int basisPoints)
        {
            if (basisPoints < 0 || basisPoints > ExpeditionBalance.FullDepth)
            {
                throw new ArgumentOutOfRangeException(nameof(basisPoints), "Derinlik 0-10000 (onbinde bir) olmalı.");
            }

            return new Depth(basisPoints);
        }

        public static Depth FromPercent(int percent) => FromBasisPoints(checked(percent * 100));

        /// <summary>Artış eklenir; %100'de durur.</summary>
        public Depth Advance(long basisPoints)
        {
            if (basisPoints < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(basisPoints));
            }

            var room = ExpeditionBalance.FullDepth - BasisPoints;
            return new Depth(BasisPoints + (int)Math.Min(room, basisPoints));
        }

        public bool Equals(Depth other) => BasisPoints == other.BasisPoints;

        public override bool Equals(object? obj) => obj is Depth other && Equals(other);

        public override int GetHashCode() => BasisPoints;

        public int CompareTo(Depth other) => BasisPoints.CompareTo(other.BasisPoints);

        public override string ToString() => $"%{Percent}";

        public static bool operator ==(Depth a, Depth b) => a.Equals(b);

        public static bool operator !=(Depth a, Depth b) => !a.Equals(b);
    }
}
