using System;
using ErlikBorcu.Core.Numerics;

namespace ErlikBorcu.Core.Trust
{
    /// <summary>Kahraman güvenini değiştiren olaylar. Deltalar yer tutucudur (<see cref="HeroTrustBalance"/>).</summary>
    public enum HeroTrustEvent
    {
        /// <summary>Konak'taki dinlenme sahnesi (kanon: dinlenme bir güven sahnesidir).</summary>
        RestScene = 0,

        /// <summary>Derin seferden önce Erlik kahramana gerçeği söyledi.</summary>
        ToldTruth = 1,

        /// <summary>Derin seferden önce Erlik kahramana yalan söyledi.</summary>
        ToldLie = 2,

        /// <summary>Kahraman boss savaşını kazanan takımdaydı.</summary>
        BossVictory = 3,
    }

    /// <summary>
    /// Kahraman güveni: 0-5 tamsayı, kahraman başına (kanon). Güven arttıkça hikâye satırları açılır ve kahraman daha iyi
    /// savaşır. Değişmezdir.
    /// </summary>
    public readonly struct HeroTrust : IEquatable<HeroTrust>
    {
        public const int Min = 0;

        public const int Max = 5;

        public HeroTrust(int value)
        {
            if (value < Min || value > Max)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Kahraman güveni 0 ile 5 arasında olmalı.");
            }

            Value = value;
        }

        public static HeroTrust None => default;

        public int Value { get; }

        public bool IsFull => Value == Max;

        /// <summary>Açılmış güven satırı sayısı: hikâyeli kahramanın 5 güven satırından güven kadarı.</summary>
        public int UnlockedStoryLines => Value;

        /// <summary>Savaşta her stata uygulanan çarpan (F1-06 seferi ve F1-09 boss savaşı); güven 0'da 1.0.</summary>
        public Fixed StatMultiplier => HeroTrustBalance.StatMultiplier(Value);

        /// <summary>Olayın deltasını uygular, 0-5'e sıkıştırır.</summary>
        public HeroTrust Apply(HeroTrustEvent trustEvent) =>
            new HeroTrust(Math.Max(Min, Math.Min(Max, Value + HeroTrustBalance.Delta(trustEvent))));

        public bool Equals(HeroTrust other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is HeroTrust other && Equals(other);

        public override int GetHashCode() => Value;

        public override string ToString() => $"güven {Value}";

        public static bool operator ==(HeroTrust left, HeroTrust right) => left.Equals(right);

        public static bool operator !=(HeroTrust left, HeroTrust right) => !left.Equals(right);
    }

    /// <summary>
    /// Kahraman güveninin denge tabloları. Kanon değer vermiyor; hepsi yer tutucudur (denge değeri, F1-12'de
    /// ayarlanacak). Kanondan gelenler: güven 0-5 ve güven 0'da savaş çarpanı 1.0.
    /// </summary>
    public static class HeroTrustBalance
    {
        /// <summary>Olay → güven deltası.</summary>
        public static int Delta(HeroTrustEvent trustEvent) => trustEvent switch
        {
            HeroTrustEvent.RestScene => 1,
            HeroTrustEvent.ToldTruth => 1,
            HeroTrustEvent.ToldLie => -1,
            HeroTrustEvent.BossVictory => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(trustEvent), trustEvent, "Bilinmeyen güven olayı."),
        };

        /// <summary>Güven → stat çarpanı (yüzde): 0 → 100, her güven +2.</summary>
        private static readonly int[] MultiplierPercent = { 100, 102, 104, 106, 108, 110 };

        public static Fixed StatMultiplier(int trust)
        {
            if (trust < HeroTrust.Min || trust > HeroTrust.Max)
            {
                throw new ArgumentOutOfRangeException(nameof(trust));
            }

            return Fixed.FromPercent(MultiplierPercent[trust]);
        }
    }
}
