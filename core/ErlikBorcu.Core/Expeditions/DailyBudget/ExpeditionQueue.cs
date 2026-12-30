using System;

namespace ErlikBorcu.Core.Expeditions.DailyBudget
{
    /// <summary>
    /// Bir sıradan sefer kuyruğu: süren sefer, kuyruğun günlük yol bütçesi ve çevrimdışı sınır. Değişmezdir; her
    /// işlem yeni bir örnek döner. Zaman sunucu saatidir: Unix UTC saniye, dakikaya aşağı yuvarlanır.
    ///
    /// <list type="bullet">
    /// <item><b>Günlük yol bütçesi:</b> kuyruğun her oyun gününde (04:00 TR'den 04:00 TR'ye) 1 440 dakikalık sefer
    /// zamanı vardır. Gerçek zaman ve Yol Tütsüsü aynı bütçeden harcar; bütçe dolunca kuyruk gün dönümüne kadar
    /// bekler ve F1-06 simülasyonu bütçeyi aşan dakikayı hesaplamaz.</item>
    /// <item><b>Çevrimdışı sınır:</b> oyuncunun son dönüşünden (<see cref="Visit"/>) sonra kuyruk en fazla 12 saat
    /// (Kuyu Kandili açıksa 24 saat) gerçek zamanla ilerler. Sınır yüzünden geçmeyen dakikalar bütçede
    /// kullanılmadan durur; oyuncu dönünce tütsüyle geri kazanılabilir.</item>
    /// </list>
    /// </summary>
    public sealed class ExpeditionQueue
    {
        /// <summary>Kanon: kuyruk başına günde 24 saatlik sefer zamanı.</summary>
        public const int DailyBudgetMinutes = GameDay.MinutesPerDay;

        /// <summary>Kanon: temel çevrimdışı sınır 12 saat.</summary>
        public const int OfflineCapMinutes = 12 * 60;

        /// <summary>Kanon: Kuyu Kandili açıkken çevrimdışı sınır 24 saat.</summary>
        public const int OfflineCapWithLampMinutes = 24 * 60;

        private ExpeditionQueue(ExpeditionState? expedition, DailyCounter budget, long lastTickMinute, long lastVisitMinute)
        {
            Expedition = expedition;
            Budget = budget;
            LastTickMinute = lastTickMinute;
            LastVisitMinute = lastVisitMinute;
        }

        /// <summary>Kuyruktaki sefer (bitmiş olabilir); boş kuyrukta null.</summary>
        public ExpeditionState? Expedition { get; }

        /// <summary>Bugünkü bütçe kullanımı (dakika); gün değişince sıfırdan başlar.</summary>
        public DailyCounter Budget { get; }

        /// <summary>Gerçek zamanın işlendiği son an, mutlak UTC dakika.</summary>
        public long LastTickMinute { get; }

        /// <summary>Oyuncunun son dönüşü, mutlak UTC dakika; çevrimdışı sınır buradan sayılır.</summary>
        public long LastVisitMinute { get; }

        public bool HasRunningExpedition => Expedition != null && !Expedition.IsFinished;

        /// <summary>Boş kuyruk; oyuncu şu an burada (<paramref name="nowUtcSeconds"/> ilk dönüştür).</summary>
        public static ExpeditionQueue Create(long nowUtcSeconds)
        {
            var now = ToMinute(nowUtcSeconds);
            return new ExpeditionQueue(null, DailyCounter.Start(GameDay.FromUtcMinute(now)), now, now);
        }

        /// <summary>
        /// Sunucunun sakladığı durumdan kuyruğu geri kurar: süren (ya da bitip toplanmamış) sefer, bütçe sayacı, son
        /// işlenen an ve son dönüş (mutlak UTC dakika). Bu dört değer kuyruğun bütün durumudur; geri kurulan kuyruk,
        /// aynı değerlere Core'un kendisiyle ulaşılmış kuyrukla aynı davranır.
        /// </summary>
        public static ExpeditionQueue Restore(ExpeditionState? expedition, DailyCounter budget, long lastTickMinute, long lastVisitMinute)
        {
            if (lastVisitMinute < 0 || lastTickMinute < lastVisitMinute)
            {
                throw new ArgumentOutOfRangeException(nameof(lastVisitMinute), "Son dönüş 0 ile son işlenen an arasında olmalı.");
            }

            if (budget.Day.Number > GameDay.FromUtcMinute(lastTickMinute).Number)
            {
                throw new ArgumentException("Bütçe günü son işlenen andan sonra olamaz.", nameof(budget));
            }

            return new ExpeditionQueue(expedition, budget, lastTickMinute, lastVisitMinute);
        }

        /// <summary>O günün kalan bütçesi (dakika).</summary>
        public long BudgetRemaining(long nowUtcSeconds) =>
            Budget.RemainingOn(GameDay.FromUtcSeconds(CheckTime(nowUtcSeconds)), DailyBudgetMinutes);

        public static int OfflineCap(bool wellLamp) => wellLamp ? OfflineCapWithLampMinutes : OfflineCapMinutes;

        /// <summary>
        /// Gerçek zamanı <paramref name="nowUtcSeconds"/>'a kadar işler (oyuncu dönmeden). Seferin ilerlediği dakika
        /// sayısı üç sınırın en küçüğüdür: geçen gerçek zaman (son dönüşten en fazla 12 ya da 24 saate kadar), o
        /// günün kalan bütçesi ve seferin kalan süresi. Gün dönümünü aşan aralık günlere bölünür; her gün kendi
        /// bütçesinden harcar.
        /// </summary>
        /// <param name="wellLamp">Kuyu Kandili açık mı (abonelik mantığı F8-05'te).</param>
        public ExpeditionQueue Advance(long nowUtcSeconds, bool wellLamp)
        {
            var now = ToMinute(CheckTime(nowUtcSeconds));
            if (now < LastTickMinute)
            {
                throw new ArgumentException("Zaman geri gidemez: sunucu saati son işlenen andan önce.", nameof(nowUtcSeconds));
            }

            var windowEnd = Math.Min(now, checked(LastVisitMinute + OfflineCap(wellLamp)));
            var budget = Budget;
            var expedition = Expedition;
            var cursor = LastTickMinute;
            while (cursor < windowEnd)
            {
                var day = GameDay.FromUtcMinute(cursor);
                var segmentEnd = Math.Min(windowEnd, day.Next.StartUtcMinute);
                var run = Math.Min(segmentEnd - cursor, budget.RemainingOn(day, DailyBudgetMinutes));
                if (expedition != null)
                {
                    run = Math.Min(run, expedition.Plan.EffectiveMinutes - expedition.MinutesElapsed);
                }
                else
                {
                    run = 0;
                }

                if (run > 0)
                {
                    expedition = expedition!.Advance((int)run);
                }

                budget = budget.Add(day, run);
                cursor = segmentEnd;
            }

            budget = budget.Add(GameDay.FromUtcMinute(now), 0); // gün değiştiyse sayaç bugüne geçer
            return new ExpeditionQueue(expedition, budget, Math.Max(now, LastTickMinute), LastVisitMinute);
        }

        /// <summary>Oyuncu döner (uygulamayı açar): önce geçen zaman işlenir, sonra çevrimdışı sınır yeniden başlar.</summary>
        public ExpeditionQueue Visit(long nowUtcSeconds, bool wellLamp)
        {
            var advanced = Advance(nowUtcSeconds, wellLamp);
            return new ExpeditionQueue(advanced.Expedition, advanced.Budget, advanced.LastTickMinute, advanced.LastTickMinute);
        }

        /// <summary>Kuyrukta yeni bir sıradan sefer başlatır (oyuncu buradadır). Kuyrukta süren sefer varsa hata.</summary>
        public ExpeditionQueue Start(ExpeditionPlan plan, long nowUtcSeconds, bool wellLamp)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            var visited = Visit(nowUtcSeconds, wellLamp);
            if (visited.HasRunningExpedition)
            {
                throw new InvalidOperationException("Kuyrukta süren bir sefer var.");
            }

            return new ExpeditionQueue(plan.Start(), visited.Budget, visited.LastTickMinute, visited.LastVisitMinute);
        }

        /// <summary>Bitmiş seferi kuyruktan alır (dönüşü toplamak, F2-04); kuyruk boşalır. Sefer bitmemişse hata.</summary>
        public ExpeditionQueue Collect(long nowUtcSeconds, bool wellLamp, out ExpeditionState finished)
        {
            var visited = Visit(nowUtcSeconds, wellLamp);
            if (visited.Expedition == null || !visited.Expedition.IsFinished)
            {
                throw new InvalidOperationException("Kuyrukta toplanacak bitmiş sefer yok.");
            }

            finished = visited.Expedition;
            return new ExpeditionQueue(null, visited.Budget, visited.LastTickMinute, visited.LastVisitMinute);
        }

        /// <summary>
        /// Yol Tütsüsü (oyuncu buradadır): önce geçen zaman işlenir, sonra süren seferin 120 dakikası anında
        /// tamamlanır ve bugünkü bütçeden düşer. Kalan bütçe ya da seferin kalan süresi 120 dakikadan azsa kalanın
        /// tamamı tamamlanır (<see cref="IncenseStatus.Partial"/>). Bütçe doluysa, süren sefer yoksa ya da derin
        /// seferde kapalıdır; kapalı sonuçta kuyruk değişmez ve tütsü harcanmaz.
        /// </summary>
        public IncenseResult UseIncense(long nowUtcSeconds, bool wellLamp)
        {
            var visited = Visit(nowUtcSeconds, wellLamp);
            var reason = RoadIncense.ClosedReasonFor(ExpeditionKind.Ordinary);
            if (reason == IncenseClosedReason.None && !visited.HasRunningExpedition)
            {
                reason = IncenseClosedReason.NoRunningExpedition;
            }

            var today = GameDay.FromUtcMinute(visited.LastTickMinute);
            var remaining = visited.Budget.RemainingOn(today, DailyBudgetMinutes);
            if (reason == IncenseClosedReason.None && remaining <= 0)
            {
                reason = IncenseClosedReason.BudgetExhausted;
            }

            if (reason != IncenseClosedReason.None)
            {
                return new IncenseResult(visited, IncenseStatus.Closed, reason, 0);
            }

            var expedition = visited.Expedition!;
            var minutes = (int)Math.Min(RoadIncense.Minutes, Math.Min(remaining, expedition.Plan.EffectiveMinutes - expedition.MinutesElapsed));
            var queue = new ExpeditionQueue(expedition.Advance(minutes), visited.Budget.Add(today, minutes), visited.LastTickMinute, visited.LastVisitMinute);
            return new IncenseResult(queue, minutes == RoadIncense.Minutes ? IncenseStatus.Completed : IncenseStatus.Partial,
                IncenseClosedReason.None, minutes);
        }

        private static long CheckTime(long utcSeconds)
        {
            if (utcSeconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(utcSeconds), "Sunucu saati Unix UTC saniyedir, negatif olamaz.");
            }

            return utcSeconds;
        }

        private static long ToMinute(long utcSeconds) => CheckTime(utcSeconds) / 60;
    }

    /// <summary>Yol Tütsüsü sonucu: yeni kuyruk, durum, kapalıysa sebep ve tamamlanan dakika.</summary>
    public sealed class IncenseResult
    {
        internal IncenseResult(ExpeditionQueue queue, IncenseStatus status, IncenseClosedReason closedReason, int minutesCompleted)
        {
            Queue = queue;
            Status = status;
            ClosedReason = closedReason;
            MinutesCompleted = minutesCompleted;
        }

        /// <summary>Tütsüden sonraki kuyruk (kapalıysa yalnızca geçen zaman işlenmiş, oyuncu dönmüş halde).</summary>
        public ExpeditionQueue Queue { get; }

        public IncenseStatus Status { get; }

        public IncenseClosedReason ClosedReason { get; }

        /// <summary>Anında tamamlanan ve bütçeden düşen dakika: 120, kısmi ise daha az, kapalıysa 0.</summary>
        public int MinutesCompleted { get; }

        /// <summary>Tütsü harcandı mı (kapalı değilse).</summary>
        public bool Consumed => Status != IncenseStatus.Closed;
    }
}
