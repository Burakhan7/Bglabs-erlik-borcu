using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions.DailyBudget;

namespace ErlikBorcu.Core.Expeditions.Deep
{
    /// <summary>Sefer başlatmanın reddedilme sebebi.</summary>
    public enum ExpeditionStartError
    {
        None = 0,

        /// <summary>Derin sefer yuvası dolu (sefer sürüyor ya da bitip toplanmamış). İkinci derin sefer yoktur.</summary>
        DeepSlotOccupied = 1,

        /// <summary>Takımdaki bir kahraman şu an derin seferde.</summary>
        HeroOnDeepExpedition = 2,

        /// <summary>Takımdaki bir kahraman şu an bir sıradan kuyrukta.</summary>
        HeroOnOrdinaryExpedition = 3,

        /// <summary>Seçilen sıradan kuyrukta zaten bir sefer var.</summary>
        QueueBusy = 4,
    }

    /// <summary>Başlatma sonucu: kabul edildiyse yeni pano, reddedildiyse sebep ve (varsa) çakışan kahraman.</summary>
    public sealed class ExpeditionStartResult
    {
        internal ExpeditionStartResult(ExpeditionBoard board, ExpeditionStartError error, HeroId? conflictingHero)
        {
            Board = board;
            Error = error;
            ConflictingHero = conflictingHero;
        }

        /// <summary>Reddedildiyse pano değişmez.</summary>
        public ExpeditionBoard Board { get; }

        public ExpeditionStartError Error { get; }

        public HeroId? ConflictingHero { get; }

        public bool Accepted => Error == ExpeditionStartError.None;
    }

    /// <summary>
    /// Bir kolun bütün sefer yuvaları: sıradan kuyruklar ve tek derin sefer yuvası. Değişmezdir. Yuva kurallarının tek
    /// yeri burasıdır: ikinci derin sefer başlatılamaz, bir kahraman aynı anda iki sefere (derin + sıradan ya da iki
    /// kuyruk) konamaz. Kahraman, seferi toplanana kadar o sefere aittir. Derin yuva kuyrukların sayısına ve
    /// bütçesine girmez; sıradan kuyruklarla aynı anda yürür.
    /// </summary>
    public sealed class ExpeditionBoard
    {
        public ExpeditionBoard(IEnumerable<ExpeditionQueue> queues, DeepSlot deep)
        {
            if (queues == null)
            {
                throw new ArgumentNullException(nameof(queues));
            }

            var list = new List<ExpeditionQueue>();
            foreach (var queue in queues)
            {
                list.Add(queue ?? throw new ArgumentException("Boş kuyruk.", nameof(queues)));
            }

            Queues = list.AsReadOnly();
            Deep = deep ?? throw new ArgumentNullException(nameof(deep));
        }

        public IReadOnlyList<ExpeditionQueue> Queues { get; }

        public DeepSlot Deep { get; }

        /// <summary>Bir kuyruğu değiştirir (geçen zaman, tütsü, toplama: F1-07 işlemleri).</summary>
        public ExpeditionBoard WithQueue(int index, ExpeditionQueue queue)
        {
            var list = new List<ExpeditionQueue>(Queues);
            list[index] = queue ?? throw new ArgumentNullException(nameof(queue));
            return new ExpeditionBoard(list, Deep);
        }

        /// <summary>Sıradan kuyrukta sefer başlatır (oyuncu buradadır).</summary>
        public ExpeditionStartResult StartOrdinary(int queueIndex, ExpeditionPlan plan, long nowUtcSeconds, bool wellLamp)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            if (queueIndex < 0 || queueIndex >= Queues.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(queueIndex));
            }

            var queue = Queues[queueIndex].Visit(nowUtcSeconds, wellLamp);
            if (queue.Expedition != null)
            {
                return Reject(ExpeditionStartError.QueueBusy, null);
            }

            var conflict = Conflict(plan.Team);
            if (conflict.Error != ExpeditionStartError.None)
            {
                return Reject(conflict.Error, conflict.Hero);
            }

            return new ExpeditionStartResult(WithQueue(queueIndex, queue.Start(plan, nowUtcSeconds, wellLamp)), ExpeditionStartError.None, null);
        }

        /// <summary>Derin seferi elle başlatır. Yuva doluysa ya da bir kahraman başka bir seferdeyse reddedilir.</summary>
        public ExpeditionStartResult StartDeep(DeepExpeditionPlan plan, long nowUtcSeconds)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }

            if (Deep.IsOccupied)
            {
                return Reject(ExpeditionStartError.DeepSlotOccupied, null);
            }

            var conflict = Conflict(plan.Team);
            if (conflict.Error != ExpeditionStartError.None)
            {
                return Reject(conflict.Error, conflict.Hero);
            }

            return new ExpeditionStartResult(new ExpeditionBoard(Queues, Deep.Start(plan, nowUtcSeconds)), ExpeditionStartError.None, null);
        }

        /// <summary>Bitmiş derin seferi toplar; yuva boşalır, yeni derin sefer kendiliğinden başlamaz.</summary>
        public ExpeditionBoard CollectDeep(long nowUtcSeconds, out DeepExpeditionResult result) =>
            new ExpeditionBoard(Queues, Deep.Collect(nowUtcSeconds, out result));

        /// <summary>Kahraman şu an bir seferde mi (seferi toplanana kadar).</summary>
        public ExpeditionStartError WhereIs(HeroId hero)
        {
            if (Deep.Plan != null && Contains(Deep.Plan.Team, hero))
            {
                return ExpeditionStartError.HeroOnDeepExpedition;
            }

            foreach (var queue in Queues)
            {
                if (queue.Expedition != null && Contains(queue.Expedition.Plan.Team, hero))
                {
                    return ExpeditionStartError.HeroOnOrdinaryExpedition;
                }
            }

            return ExpeditionStartError.None;
        }

        private (ExpeditionStartError Error, HeroId? Hero) Conflict(IReadOnlyList<ExpeditionMember> team)
        {
            foreach (var member in team)
            {
                var where = WhereIs(member.Hero);
                if (where != ExpeditionStartError.None)
                {
                    return (where, member.Hero);
                }
            }

            return (ExpeditionStartError.None, null);
        }

        private static bool Contains(IReadOnlyList<ExpeditionMember> team, HeroId hero)
        {
            foreach (var member in team)
            {
                if (member.Hero == hero)
                {
                    return true;
                }
            }

            return false;
        }

        private ExpeditionStartResult Reject(ExpeditionStartError error, HeroId? hero) => new ExpeditionStartResult(this, error, hero);
    }
}
