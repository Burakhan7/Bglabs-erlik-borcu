namespace ErlikBorcu.Core.Expeditions.DailyBudget
{
    /// <summary>
    /// Günlük sayaçların sınırları (kanon: hepsi aynı 04:00 TR sıfırlamasını paylaşır, <see cref="GameDay"/>). Reklam ve
    /// Kandil F8'de bağlanır; sunucuda sayaç yapısı bu sınırlarla şimdiden durur.
    /// </summary>
    public static class DailyLimits
    {
        /// <summary>Kanon: günde en fazla 3 reklam.</summary>
        public const int Ads = 3;

        /// <summary>Yer tutucu: Kuyu Kandili'nin günlük tütsüsü (kanonda "günlük tütsü"; sayı F8'de kesinleşir).</summary>
        public const int LampIncense = 1;

        /// <summary>Kanon: her gün kapıya bir şablon kahraman gelir.</summary>
        public const int DailyHero = 1;
    }
}
