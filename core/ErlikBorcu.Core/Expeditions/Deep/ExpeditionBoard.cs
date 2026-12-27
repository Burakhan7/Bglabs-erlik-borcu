using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Items;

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

        /// <summary>Bekleyen bir göm ya da erit kararı var; karar verilene kadar yeni derin sefer başlatılamaz.</summary>
        PendingDeathDecision = 5,

        /// <summary>Takımdaki bir kahraman ölü, göm ya da erit kararı bekliyor; hiçbir sefere konamaz.</summary>
        HeroAwaitingDeathDecision = 6,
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
    /// Bir kolun bütün sefer yuvaları: sıradan kuyruklar ve tek derin sefer yuvası, envanter ve karar bekleyen ölüler.
    /// Değişmezdir. Yuva kurallarının tek yeri burasıdır:
    /// <list type="bullet">
    /// <item>ikinci derin sefer başlatılamaz;</item>
    /// <item>bir kahraman aynı anda iki sefere (derin + sıradan ya da iki kuyruk) konamaz; seferi toplanana kadar o
    /// sefere aittir;</item>
    /// <item>ölmüş, göm ya da erit kararı bekleyen kahraman hiçbir sefere konamaz;</item>
    /// <item>bekleyen bir karar varken yeni derin sefer başlatılamaz; sıradan seferler etkilenmez.</item>
    /// </list>
    /// Derin yuva kuyrukların sayısına ve bütçesine girmez; sıradan kuyruklarla aynı anda yürür.
    /// </summary>
    public sealed class ExpeditionBoard
    {
        public ExpeditionBoard(IEnumerable<ExpeditionQueue> queues, DeepSlot deep)
            : this(queues, deep, Inventory.Empty, Array.Empty<FallenHero>())
        {
        }

        /// <summary>Sunucunun sakladığı durumdan kurar.</summary>
        public ExpeditionBoard(IEnumerable<ExpeditionQueue> queues, DeepSlot deep, Inventory inventory, IEnumerable<FallenHero> pendingDeaths)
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
            Inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            var fallen = new List<FallenHero>();
            foreach (var hero in pendingDeaths ?? throw new ArgumentNullException(nameof(pendingDeaths)))
            {
                fallen.Add(hero ?? throw new ArgumentException("Boş ölü.", nameof(pendingDeaths)));
            }

            PendingDeaths = fallen.AsReadOnly();
        }

        public IReadOnlyList<ExpeditionQueue> Queues { get; }

        public DeepSlot Deep { get; }

        /// <summary>Toplanan ganimet ve kor.</summary>
        public Inventory Inventory { get; }

        /// <summary>Göm ya da erit kararı bekleyen ölüler (toplanma sırasıyla). Karar F2-04'te.</summary>
        public IReadOnlyList<FallenHero> PendingDeaths { get; }

        public bool HasPendingDeathDecision => PendingDeaths.Count > 0;

        /// <summary>Bir kuyruğu değiştirir (geçen zaman, tütsü, toplama: F1-07 işlemleri).</summary>
        public ExpeditionBoard WithQueue(int index, ExpeditionQueue queue)
        {
            var list = new List<ExpeditionQueue>(Queues);
            list[index] = queue ?? throw new ArgumentNullException(nameof(queue));
            return new ExpeditionBoard(list, Deep, Inventory, PendingDeaths);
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

            if (HasPendingDeathDecision)
            {
                return Reject(ExpeditionStartError.PendingDeathDecision, PendingDeaths[0].Id);
            }

            var conflict = Conflict(plan.Team);
            if (conflict.Error != ExpeditionStartError.None)
            {
                return Reject(conflict.Error, conflict.Hero);
            }

            return new ExpeditionStartResult(new ExpeditionBoard(Queues, Deep.Start(plan, nowUtcSeconds), Inventory, PendingDeaths),
                ExpeditionStartError.None, null);
        }

        /// <summary>
        /// Bitmiş derin seferi toplar. Yuva boşalır ve sağ dönenler serbest kalır. Ganimet, kor ve ölenin kuşamı
        /// envantere geçer. Ölen kahraman <see cref="PendingDeaths"/>'e girer: toplama göm ya da erit kararını vermez
        /// (kanon: Kuyu Kandili ganimeti toplar ama gömme kararını vermez) ve yeni derin sefer başlatmaz.
        /// </summary>
        public ExpeditionBoard CollectDeep(long nowUtcSeconds, out DeepExpeditionResult result)
        {
            var slot = Deep.Collect(nowUtcSeconds, out result);
            var inventory = Inventory.Add(result.Expedition.Loot, result.Expedition.Embers).Add(result.FallenEquipment, 0);
            var pending = new List<FallenHero>(PendingDeaths);
            if (result.Fallen != null)
            {
                pending.Add(new FallenHero(result.Fallen, result.Expedition.Plan.Layer));
            }

            return new ExpeditionBoard(Queues, slot, inventory, pending);
        }

        /// <summary>
        /// Bitmiş sıradan seferi toplar (F1-07 <see cref="ExpeditionQueue.Collect"/>); ganimet ve kor envantere geçer,
        /// takım serbest kalır.
        /// </summary>
        public ExpeditionBoard CollectOrdinary(int queueIndex, long nowUtcSeconds, bool wellLamp, out ExpeditionState finished)
        {
            var queue = Queues[queueIndex].Collect(nowUtcSeconds, wellLamp, out finished);
            return new ExpeditionBoard(Queues, Deep, Inventory.Add(finished.Loot, finished.Embers), PendingDeaths).WithQueue(queueIndex, queue);
        }

        /// <summary>Kahraman şu an bir seferde mi (seferi toplanana kadar) ya da göm/erit kararı mı bekliyor.</summary>
        public ExpeditionStartError WhereIs(HeroId hero)
        {
            foreach (var fallen in PendingDeaths)
            {
                if (fallen.Id == hero)
                {
                    return ExpeditionStartError.HeroAwaitingDeathDecision;
                }
            }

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
