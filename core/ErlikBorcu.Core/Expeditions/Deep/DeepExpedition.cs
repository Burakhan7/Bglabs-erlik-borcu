using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Expeditions.Deep
{
    /// <summary>Derin seferin kanon değerleri (yer tutucu değil). Tek tanım yeri burasıdır.</summary>
    public static class DeepRules
    {
        /// <summary>Kanon: bir derin sefer 2 saat sürer. Hiçbir şey kısaltmaz.</summary>
        public const int DurationMinutes = 120;

        /// <summary>Kanon: sefer başına tek zar, %6 (binde 60) şansla takımdan bir kahraman ölür.</summary>
        public const int DeathChancePermille = 60;

        /// <summary>
        /// Kanon: derin sefer 3 kat ganimet verir. Öldürme başına loot şansı ve kor bu çarpanla çarpılır; öldürme
        /// sayısı sıradan seferle aynıdır.
        /// </summary>
        public const int LootMultiplier = 3;
    }

    /// <summary>Derin seferden sonra bekleyen oyuncu kararı.</summary>
    public enum DeepPendingDecision
    {
        None = 0,

        /// <summary>Ölen kahraman gömülecek mi eritilecek mi (karar ve Karalık F1-10 / F2-04'te).</summary>
        BuryOrMelt = 1,
    }

    /// <summary>
    /// Derin seferin değişmez planı. F1-06 simülasyonunu kullanır: süre 120 dakika, dakika RNG'si
    /// H(deep_seed, MINUTE, dakika), loot şansı ve kor 3 kat. Ölüm zarı ve kurban plan kurulurken belirlenir
    /// (sefer seed'inden, dakikalardan bağımsız) ama yalnızca sonuçta (<see cref="DeepSlot.Collect"/>) görünür.
    /// </summary>
    public sealed class DeepExpeditionPlan
    {
        public DeepExpeditionPlan(ContentPack pack, Layer layer, IEnumerable<ExpeditionMember> team, Depth startDepth,
            DeepSeed seed, Fixed emberMultiplier)
        {
            Seed = seed;
            Expedition = new ExpeditionPlan(pack, layer, team, DeepRules.DurationMinutes, startDepth, seed.Value, emberMultiplier,
                DeepRules.LootMultiplier);

            // Tek zar: H(deep, DEATH, 0). Takım büyüklüğü, güç, yenilgi ve yaralılık girmez.
            Dies = seed.CreateDeathRandom().Chance(DeepRules.DeathChancePermille, 1000);
            if (Dies)
            {
                // Kurban: H(deep, VICTIM, 0); takım kahraman kimliğine göre sıralı (giriş sırasından bağımsız).
                var ordered = new List<ExpeditionMember>(Expedition.Team);
                ordered.Sort((a, b) => string.CompareOrdinal(a.Hero.Value, b.Hero.Value));
                Victim = ordered[seed.CreateVictimRandom().NextInt(ordered.Count)];
            }
        }

        public DeepSeed Seed { get; }

        /// <summary>F1-06 planı: dakika dakika öldürme, loot, kor ve derinlik.</summary>
        public ExpeditionPlan Expedition { get; }

        public IReadOnlyList<ExpeditionMember> Team => Expedition.Team;

        internal bool Dies { get; }

        internal ExpeditionMember? Victim { get; }
    }

    /// <summary>Toplanan derin seferin sonucu.</summary>
    public sealed class DeepExpeditionResult
    {
        internal DeepExpeditionResult(ExpeditionState expedition, ExpeditionMember? fallen, IReadOnlyList<ItemInstance> fallenEquipment,
            IReadOnlyList<ExpeditionMember> returningTeam)
        {
            Expedition = expedition;
            Fallen = fallen;
            FallenEquipment = fallenEquipment;
            ReturningTeam = returningTeam;
        }

        /// <summary>Seferin son durumu: öldürme, loot, kor, derinlik, yenilgi.</summary>
        public ExpeditionState Expedition { get; }

        /// <summary>Ölen kahraman (seferdeki haliyle); kimse ölmediyse null.</summary>
        public ExpeditionMember? Fallen { get; }

        public bool Died => Fallen != null;

        /// <summary>Ölen kahramanın kuşamı envantere döner (izsiz eşyaya onun izi yazılmış olarak).</summary>
        public IReadOnlyList<ItemInstance> FallenEquipment { get; }

        /// <summary>Sağ dönenler: yenilgide yaralı, değilse iyileşmiş (F1-06 kuralı).</summary>
        public IReadOnlyList<ExpeditionMember> ReturningTeam { get; }

        /// <summary>Kahraman öldüyse göm ya da erit kararı bekler.</summary>
        public DeepPendingDecision PendingDecision => Died ? DeepPendingDecision.BuryOrMelt : DeepPendingDecision.None;
    }

    /// <summary>
    /// Derin seferde ölmüş, göm ya da erit kararı bekleyen kahraman. Kadroda görünür ama hiçbir sefere konamaz.
    /// Kararı yalnızca oyuncu verir (F2-04); toplama vermez.
    /// </summary>
    public sealed class FallenHero
    {
        /// <param name="hero">Kahramanın öldüğü andaki hali.</param>
        /// <param name="layer">Öldüğü kat (gömülen kahramanın taşı, Adı yaz için).</param>
        public FallenHero(ExpeditionMember hero, Layer layer)
        {
            Hero = hero ?? throw new ArgumentNullException(nameof(hero));
            Layer = layer ?? throw new ArgumentNullException(nameof(layer));
        }

        public ExpeditionMember Hero { get; }

        public Layer Layer { get; }

        public HeroId Id => Hero.Hero;

        public DeepPendingDecision Decision => DeepPendingDecision.BuryOrMelt;
    }

    /// <summary>
    /// Derin seferin tek yuvası. Değişmezdir. Aynı anda en fazla bir derin sefer; her biri elle başlatılır, kuyruğa
    /// alınamaz. Yuva sıradan kuyrukların sayısına ve günlük bütçesine girmez, çevrimdışı sınırdan etkilenmez: sefer
    /// başladıktan 120 gerçek dakika sonra biter. Zaman sunucu saatidir (Unix UTC saniye, dakikaya aşağı).
    /// </summary>
    public sealed class DeepSlot
    {
        public static readonly DeepSlot Empty = new DeepSlot(null, 0);

        private DeepSlot(DeepExpeditionPlan? plan, long startMinute)
        {
            Plan = plan;
            StartMinute = startMinute;
        }

        /// <summary>
        /// Sunucunun sakladığı durumdan dolu yuvayı geri kurar: plan (aynı seed ve takımla yeniden kurulur) ve
        /// başlangıç dakikası (mutlak UTC dakika). Boş yuva <see cref="Empty"/>'dir.
        /// </summary>
        public static DeepSlot Restore(DeepExpeditionPlan plan, long startMinute)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            if (startMinute < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(startMinute));
            }

            return new DeepSlot(plan, startMinute);
        }

        /// <summary>Yuvadaki derin sefer (bitmiş ama toplanmamış olabilir); boşsa null.</summary>
        public DeepExpeditionPlan? Plan { get; }

        /// <summary>Başlangıç, mutlak UTC dakika.</summary>
        public long StartMinute { get; }

        public bool IsOccupied => Plan != null;

        /// <summary>
        /// Yuvada sefer başlatır. Yuva doluysa (sefer sürüyor ya da bitip toplanmamış) reddedilir: ikinci derin sefer
        /// yoktur ve toplamak yeni seferi başlatmaz. Kahraman çakışmaları <see cref="ExpeditionBoard"/>'dadır.
        /// </summary>
        internal DeepSlot Start(DeepExpeditionPlan plan, long nowUtcSeconds)
        {
            if (IsOccupied)
            {
                throw new InvalidOperationException("Derin sefer yuvası dolu.");
            }

            return new DeepSlot(plan ?? throw new ArgumentNullException(nameof(plan)), ToMinute(nowUtcSeconds));
        }

        /// <summary>Geçen gerçek dakika (en fazla 120).</summary>
        public int MinutesElapsed(long nowUtcSeconds)
        {
            if (Plan == null)
            {
                return 0;
            }

            var now = ToMinute(nowUtcSeconds);
            if (now < StartMinute)
            {
                throw new ArgumentException("Zaman geri gidemez: derin seferin başlangıcından önce.", nameof(nowUtcSeconds));
            }

            return (int)Math.Min(DeepRules.DurationMinutes, now - StartMinute);
        }

        public bool IsFinished(long nowUtcSeconds) => Plan != null && MinutesElapsed(nowUtcSeconds) >= DeepRules.DurationMinutes;

        /// <summary>Seferin şu anki durumu (dakika dakika ilerletmekle aynı; F1-06).</summary>
        public ExpeditionState State(long nowUtcSeconds)
        {
            if (Plan == null)
            {
                throw new InvalidOperationException("Derin sefer yuvası boş.");
            }

            return Plan.Expedition.Start().Advance(MinutesElapsed(nowUtcSeconds));
        }

        /// <summary>Yol Tütsüsü derin seferde geçersizdir (F1-07'deki tek kural).</summary>
        public IncenseClosedReason IncenseClosedReason => RoadIncense.ClosedReasonFor(ExpeditionKind.Deep);

        /// <summary>Bitmiş seferi toplar; yuva boşalır, yeni sefer kendiliğinden başlamaz.</summary>
        internal DeepSlot Collect(long nowUtcSeconds, out DeepExpeditionResult result)
        {
            if (Plan == null || !IsFinished(nowUtcSeconds))
            {
                throw new InvalidOperationException("Toplanacak bitmiş derin sefer yok.");
            }

            var state = State(nowUtcSeconds);
            var returned = new List<ExpeditionMember>();
            ExpeditionMember? fallen = null;
            IReadOnlyList<ItemInstance> fallenEquipment = Array.AsReadOnly(Array.Empty<ItemInstance>());
            foreach (var member in Plan.Team)
            {
                var back = member.Returned(state.IsDefeated);
                if (Plan.Victim != null && member.Hero == Plan.Victim.Hero)
                {
                    fallen = member;
                    fallenEquipment = back.Equipment;
                }
                else
                {
                    returned.Add(back);
                }
            }

            result = new DeepExpeditionResult(state, fallen, fallenEquipment, returned.AsReadOnly());
            return Empty;
        }

        private static long ToMinute(long utcSeconds)
        {
            if (utcSeconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(utcSeconds), "Sunucu saati Unix UTC saniyedir, negatif olamaz.");
            }

            return utcSeconds / 60;
        }
    }
}
