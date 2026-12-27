namespace ErlikBorcu.Core.Expeditions.DailyBudget
{
    /// <summary>Sefer türü: sıradan kuyruk seferi ya da kendi yuvasındaki derin sefer (F1-08).</summary>
    public enum ExpeditionKind
    {
        Ordinary = 0,
        Deep = 1,
    }

    /// <summary>Yol Tütsüsü kullanımının sonucu.</summary>
    public enum IncenseStatus
    {
        /// <summary>120 dakikanın tamamı anında tamamlandı.</summary>
        Completed = 0,

        /// <summary>Kalan bütçe ya da süren seferin kalan süresi 120 dakikadan azdı; kalanın tamamı tamamlandı.</summary>
        Partial = 1,

        /// <summary>Kullanılamaz; sebep <see cref="IncenseClosedReason"/>'da. Tütsü harcanmaz.</summary>
        Closed = 2,
    }

    public enum IncenseClosedReason
    {
        None = 0,

        /// <summary>Kuyruğun bugünkü 24 saatlik bütçesi doldu; gün dönümüne (04:00 TR) kadar bekler.</summary>
        BudgetExhausted = 1,

        /// <summary>Kuyrukta süren bir sefer yok ya da sefer bitti.</summary>
        NoRunningExpedition = 2,

        /// <summary>Tütsü derin seferde geçersizdir (kanon).</summary>
        DeepExpedition = 3,
    }

    /// <summary>
    /// Yol Tütsüsü: süren sıradan seferin zamanından 2 saati anında tamamlar; tamamlanan süre kuyruğun günlük
    /// bütçesinden düşer, bu yüzden günlük toplamı artırmaz. Kuyu Kandili'nin ve reklamın tütsüsü de aynı kurala
    /// bağlıdır. Kullanılabileceği yerlerin tek tanımı <see cref="ClosedReasonFor"/>'dır.
    /// </summary>
    public static class RoadIncense
    {
        /// <summary>Bir tütsünün tamamladığı süre (kanon: 2 saat).</summary>
        public const int Minutes = 120;

        /// <summary>
        /// Sefer türüne göre tütsü kapalı mı. Derin seferde geçersizdir (F1-08 bu kontrolü kullanır). Boss savaşı ve
        /// Kat 3, 6, 8, 9 kapıları da kanonda kapalıdır; o kontroller ilgili görevlerde (F1-09, kat kapıları) buraya
        /// eklenecek.
        /// </summary>
        public static IncenseClosedReason ClosedReasonFor(ExpeditionKind kind) =>
            kind == ExpeditionKind.Deep ? IncenseClosedReason.DeepExpedition : IncenseClosedReason.None;
    }
}
