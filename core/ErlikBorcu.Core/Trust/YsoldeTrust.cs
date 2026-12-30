using System;

namespace ErlikBorcu.Core.Trust
{
    /// <summary>Ysolde'nin (Ak Kam) güvenini etkileyen olaylar (kanon tablosu).</summary>
    public enum YsoldeTrustEvent
    {
        /// <summary>Kat 7'nin küçük seçiminde Ysolde'yi dinlemek: +2.</summary>
        ListenToYsoldeAtFloor7 = 0,

        /// <summary>Kat 7'de Crow'u dinlemek: güven değişmez, Kat 7 seçimi kapanır.</summary>
        ListenToCrowAtFloor7 = 1,

        /// <summary>Ata Yurdu'ndaki soru sahnesinde Ysolde'nin sorusuna cevap vermek: +1, kuşakta en fazla 2 kez.</summary>
        AnswerQuestion = 2,

        /// <summary>Bir kahraman gömüldü: Ysolde geldikten sonraki her 5 gömmede +1.</summary>
        HeroBuried = 3,

        /// <summary>Bir kahraman eritildi: −1, 0'ın altına düşmez.</summary>
        HeroMelted = 4,
    }

    public enum YsoldeTrustOutcome
    {
        /// <summary>Olay işlendi (güven değişmemiş olabilir: 5 gömme dolmadı ya da sınırda).</summary>
        Applied = 0,

        /// <summary>Kat 7 seçimi bu kuşakta verildi ya da 2 cevap hakkı doldu.</summary>
        AlreadyApplied = 1,

        /// <summary>Ysolde henüz Ata Yurdu'na gelmedi (Kat 4'ten sonra gelir); olay sayılmaz.</summary>
        NotArrived = 2,
    }

    /// <summary>
    /// Ysolde'nin güveni: kahraman güveninden ayrıdır, 0-5, kuşak başına (kanon). Ysolde Kat 4'ten sonra gelince 0'dan
    /// başlar; 5 tam güvendir (Kırık Örs sonu ve bedelin sorulabilmesi buna bağlı). Değişmezdir.
    /// </summary>
    public sealed class YsoldeTrust
    {
        public const int Max = 5;

        /// <summary>Kuşakta en fazla sayılan cevap.</summary>
        public const int MaxAnswersPerGeneration = 2;

        /// <summary>Kaç gömmede bir +1.</summary>
        public const int BurialsPerPoint = 5;

        private YsoldeTrust(bool arrived, int value, int answers, bool floor7Decided, int burials)
        {
            HasArrived = arrived;
            Value = value;
            Answers = answers;
            Floor7Decided = floor7Decided;
            BurialsSinceArrival = burials;
        }

        /// <summary>Kuşak başı: Ysolde henüz gelmedi.</summary>
        public static YsoldeTrust NotYetArrived { get; } = new YsoldeTrust(false, 0, 0, false, 0);

        /// <summary>
        /// Sunucunun sakladığı durumdan geri kurar (kuşak satırındaki Ak Kam alanları). Gelmemiş Ysolde'nin bütün
        /// değerleri sıfırdır.
        /// </summary>
        public static YsoldeTrust Restore(bool arrived, int value, int answers, bool floor7Decided, int burialsSinceArrival)
        {
            if (value < 0 || value > Max || answers < 0 || answers > MaxAnswersPerGeneration || burialsSinceArrival < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Ak Kam durumu sınırların dışında.");
            }

            if (!arrived && (value != 0 || answers != 0 || floor7Decided || burialsSinceArrival != 0))
            {
                throw new ArgumentException("Gelmemiş Ysolde'nin değerleri sıfır olmalı.");
            }

            return arrived ? new YsoldeTrust(true, value, answers, floor7Decided, burialsSinceArrival) : NotYetArrived;
        }

        public bool HasArrived { get; }

        public int Value { get; }

        public bool IsFull => Value == Max;

        public int Answers { get; }

        public bool Floor7Decided { get; }

        /// <summary>Ysolde geldikten sonra gömülen kahraman sayısı.</summary>
        public int BurialsSinceArrival { get; }

        /// <summary>Ysolde Ata Yurdu'na gelir; güven 0'dan başlar. İkinci kez gelmez.</summary>
        public YsoldeTrust Arrive() => HasArrived ? this : new YsoldeTrust(true, 0, 0, false, 0);

        public YsoldeTrust Apply(YsoldeTrustEvent trustEvent, out YsoldeTrustOutcome outcome)
        {
            if (!HasArrived)
            {
                outcome = YsoldeTrustOutcome.NotArrived;
                return this;
            }

            outcome = YsoldeTrustOutcome.Applied;
            switch (trustEvent)
            {
                case YsoldeTrustEvent.ListenToYsoldeAtFloor7:
                case YsoldeTrustEvent.ListenToCrowAtFloor7:
                    if (Floor7Decided)
                    {
                        outcome = YsoldeTrustOutcome.AlreadyApplied;
                        return this;
                    }

                    return new YsoldeTrust(true, Clamp(Value + (trustEvent == YsoldeTrustEvent.ListenToYsoldeAtFloor7 ? 2 : 0)), Answers, true,
                        BurialsSinceArrival);
                case YsoldeTrustEvent.AnswerQuestion:
                    if (Answers >= MaxAnswersPerGeneration)
                    {
                        outcome = YsoldeTrustOutcome.AlreadyApplied;
                        return this;
                    }

                    return new YsoldeTrust(true, Clamp(Value + 1), Answers + 1, Floor7Decided, BurialsSinceArrival);
                case YsoldeTrustEvent.HeroBuried:
                {
                    var burials = checked(BurialsSinceArrival + 1);
                    var gain = burials % BurialsPerPoint == 0 ? 1 : 0;
                    return new YsoldeTrust(true, Clamp(Value + gain), Answers, Floor7Decided, burials);
                }

                case YsoldeTrustEvent.HeroMelted:
                    return new YsoldeTrust(true, Clamp(Value - 1), Answers, Floor7Decided, BurialsSinceArrival);
                default:
                    throw new ArgumentOutOfRangeException(nameof(trustEvent), trustEvent, "Bilinmeyen Ysolde olayı.");
            }
        }

        private static int Clamp(int value) => Math.Max(0, Math.Min(Max, value));

        public override string ToString() => HasArrived ? $"Ysolde güveni {Value}" : "Ysolde gelmedi";
    }
}
