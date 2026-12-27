using System;

namespace ErlikBorcu.Core.Lineage
{
    /// <summary>
    /// Karalık kademesi. Eşikler sonların eşikleriyle aynıdır (kanon) ve geri dönülebilir: kademe yalnızca o anki
    /// değerden hesaplanır. İstemciye çıkan tek Karalık bilgisi budur.
    /// </summary>
    public enum BlackeningTier
    {
        /// <summary>0-25.</summary>
        Er = 0,

        /// <summary>26-60.</summary>
        Erlik = 1,

        /// <summary>61-85.</summary>
        Master = 2,

        /// <summary>86-100.</summary>
        Abyss = 3,
    }

    /// <summary>Karga'nın hitabı. Metinler içerik paketinin işidir.</summary>
    public enum CrowAddress
    {
        /// <summary>"Er".</summary>
        Er = 0,

        /// <summary>"Erlik".</summary>
        Erlik = 1,

        /// <summary>"Master".</summary>
        Master = 2,

        /// <summary>"Master", daha alçak sesle.</summary>
        MasterLowVoice = 3,
    }

    /// <summary>Aynadaki yüz.</summary>
    public enum MirrorFace
    {
        /// <summary>Er'in kendi yüzü.</summary>
        OwnFace = 0,

        /// <summary>Göz altlarında örs isi.</summary>
        AnvilSoot = 1,

        /// <summary>Babasının yüz çizgileri.</summary>
        FathersLines = 2,

        /// <summary>Tanınmayan yüz (Kat 9'da İlk Erlik olduğu anlaşılır).</summary>
        UnknownFace = 3,
    }

    /// <summary>Kademe fonksiyonları. Sayıdan kademeye geçiş <c>internal</c>; dışarıya yalnızca kademe çıkar.</summary>
    public static class BlackeningTiers
    {
        /// <summary>Kademelerin üst sınırları (dahil): 25, 60, 85, 100.</summary>
        internal static BlackeningTier TierOf(int value)
        {
            if (value < Blackening.MinValue || value > Blackening.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            return value <= 25 ? BlackeningTier.Er
                : value <= 60 ? BlackeningTier.Erlik
                : value <= 85 ? BlackeningTier.Master
                : BlackeningTier.Abyss;
        }

        public static CrowAddress AddressOf(BlackeningTier tier) => tier switch
        {
            BlackeningTier.Er => CrowAddress.Er,
            BlackeningTier.Erlik => CrowAddress.Erlik,
            BlackeningTier.Master => CrowAddress.Master,
            BlackeningTier.Abyss => CrowAddress.MasterLowVoice,
            _ => throw new ArgumentOutOfRangeException(nameof(tier)),
        };

        public static MirrorFace MirrorOf(BlackeningTier tier) => tier switch
        {
            BlackeningTier.Er => MirrorFace.OwnFace,
            BlackeningTier.Erlik => MirrorFace.AnvilSoot,
            BlackeningTier.Master => MirrorFace.FathersLines,
            BlackeningTier.Abyss => MirrorFace.UnknownFace,
            _ => throw new ArgumentOutOfRangeException(nameof(tier)),
        };
    }
}
