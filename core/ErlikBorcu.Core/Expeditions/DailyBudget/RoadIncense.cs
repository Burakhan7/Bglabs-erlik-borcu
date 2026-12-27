namespace ErlikBorcu.Core.Expeditions.DailyBudget
{
    /// <summary>
    /// Tütsü kuralının sorulduğu etkinlik: sıradan kuyruk seferi, kendi yuvasındaki derin sefer (F1-08) ya da boss
    /// savaşı (F1-09; sefer değildir ama tütsü kuralı aynı yerden okunur).
    /// </summary>
    public enum ExpeditionKind
    {
        Ordinary = 0,
        Deep = 1,
        BossBattle = 2,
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

        /// <summary>Tütsü boss savaşında geçersizdir (kanon: boss savaşları parayı tanımaz).</summary>
        BossBattle = 4,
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
        /// Etkinlik türüne göre tütsü kapalı mı. Derin seferde (F1-08) ve boss savaşında (F1-09) geçersizdir. Kat 3, 6,
        /// 8, 9 kapıları da kanonda kapalıdır; o kontrol kat kapısı görevinde buraya eklenecek.
        /// </summary>
        public static IncenseClosedReason ClosedReasonFor(ExpeditionKind kind) => kind switch
        {
            ExpeditionKind.Deep => IncenseClosedReason.DeepExpedition,
            ExpeditionKind.BossBattle => IncenseClosedReason.BossBattle,
            _ => IncenseClosedReason.None,
        };
    }
}
