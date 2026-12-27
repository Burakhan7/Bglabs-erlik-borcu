using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Stats;

namespace ErlikBorcu.Core.Items
{
    /// <summary>
    /// Bir eşya örneğinin kimliği. Üretici bunu verilen RNG'nin ilk çekişinden alır: aynı RNG durumu aynı
    /// kimliği verir. F1-05'teki reroll_seed = H(kol, REROLL, item_id, reroll_sayısı) bu değeri kullanır.
    /// </summary>
    public readonly struct ItemInstanceId : IEquatable<ItemInstanceId>, IComparable<ItemInstanceId>
    {
        public ItemInstanceId(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        public bool Equals(ItemInstanceId other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is ItemInstanceId other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public int CompareTo(ItemInstanceId other) => Value.CompareTo(other.Value);

        public override string ToString() => Value.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);

        public static bool operator ==(ItemInstanceId a, ItemInstanceId b) => a.Equals(b);

        public static bool operator !=(ItemInstanceId a, ItemInstanceId b) => !a.Equals(b);
    }

    /// <summary>İzin türü: eşya bir atanın ya da bir kahramanın elinden geçmiştir.</summary>
    public enum ItemTraceKind
    {
        Ancestor = 0,
        Hero = 1,
    }

    /// <summary>
    /// Bir iz: eşyanın kimin elinden geçtiği. Ata izi ya Tamu'daki bir atadır (sözlük kaydı) ya da bu soyun
    /// önceki bir Erlik'idir (kuşak numarası; Succession'da geçen Heirloom). Kahraman izi kahramanın kimliğidir.
    /// Yeni iz okunmamıştır.
    /// </summary>
    public readonly struct ItemTrace : IEquatable<ItemTrace>
    {
        private ItemTrace(ItemTraceKind kind, GlossaryId? ancestor, int? erlikGeneration, HeroId? hero, bool isRead)
        {
            Kind = kind;
            Ancestor = ancestor;
            ErlikGeneration = erlikGeneration;
            Hero = hero;
            IsRead = isRead;
        }

        public ItemTraceKind Kind { get; }

        /// <summary>Tamu atası (sözlükte tür: ata); öteki izlerde null.</summary>
        public GlossaryId? Ancestor { get; }

        /// <summary>Önceki Erlik'in kuşak numarası; öteki izlerde null.</summary>
        public int? ErlikGeneration { get; }

        public HeroId? Hero { get; }

        public bool IsRead { get; }

        public static ItemTrace FromAncestor(GlossaryId ancestor) => new ItemTrace(ItemTraceKind.Ancestor, ancestor, null, null, false);

        public static ItemTrace FromPreviousErlik(int generation)
        {
            if (generation < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(generation), "Kuşak numarası negatif olamaz.");
            }

            return new ItemTrace(ItemTraceKind.Ancestor, null, generation, null, false);
        }

        public static ItemTrace FromHero(HeroId hero) => new ItemTrace(ItemTraceKind.Hero, null, null, hero, false);

        public ItemTrace AsRead() => new ItemTrace(Kind, Ancestor, ErlikGeneration, Hero, true);

        /// <summary>Aynı kişi mi (okunma durumu yok sayılır).</summary>
        public bool SameOwner(ItemTrace other) =>
            Kind == other.Kind && Nullable.Equals(Ancestor, other.Ancestor) &&
            ErlikGeneration == other.ErlikGeneration && Nullable.Equals(Hero, other.Hero);

        public bool Equals(ItemTrace other) => SameOwner(other) && IsRead == other.IsRead;

        public override bool Equals(object? obj) => obj is ItemTrace other && Equals(other);

        public override int GetHashCode() => ((int)Kind * 31 + (Ancestor?.GetHashCode() ?? 0)) * 31 + (Hero?.GetHashCode() ?? 0) + (ErlikGeneration ?? -1);

        public override string ToString()
        {
            var owner = Ancestor?.ToString() ?? (ErlikGeneration.HasValue ? $"erlik#{ErlikGeneration}" : Hero?.ToString());
            return $"{Kind}:{owner}{(IsRead ? "" : "*")}";
        }
    }

    /// <summary>Eşyaya düşmüş bir affix ve çekilen değeri.</summary>
    public readonly struct RolledAffix : IEquatable<RolledAffix>
    {
        /// <summary>İçerikteki affix değerleri yüzde puanıdır; stat katkısı bu yüzden Percent'tir.</summary>
        public const ModifierKind Kind = ModifierKind.Percent;

        internal RolledAffix(Affix affix, Fixed value)
        {
            Affix = affix;
            Value = value;
        }

        public Affix Affix { get; }

        /// <summary>[Affix.ValueMin, Affix.ValueMax] kapalı aralığında.</summary>
        public Fixed Value { get; }

        public StatModifier ToModifier() => new StatModifier(Affix.Stat, Kind, Value);

        public bool Equals(RolledAffix other) => Affix.Id == other.Affix.Id && Value == other.Value;

        public override bool Equals(object? obj) => obj is RolledAffix other && Equals(other);

        public override int GetHashCode() => Affix.Id.GetHashCode() * 31 + Value.GetHashCode();

        public override string ToString() => $"{Affix.Id}={Value}";
    }

    /// <summary>
    /// Üretilmiş, değişmez eşya örneği. Değiştiren her işlem yeni bir örnek döner.
    /// </summary>
    public sealed class ItemInstance
    {
        private ItemInstance(ItemInstanceId id, LayerId sourceLayer, Item? baseItem, ItemSlot slot, Rarity rarity,
            IReadOnlyList<RolledAffix> affixes, IReadOnlyList<ItemTrace> traces, SetId? setId, bool isHeirloom, int rerollCount)
        {
            Id = id;
            SourceLayer = sourceLayer;
            BaseItem = baseItem;
            Slot = slot;
            Rarity = rarity;
            Affixes = affixes;
            Traces = traces;
            SetId = setId;
            IsHeirloom = isHeirloom;
            RerollCount = rerollCount;
        }

        public ItemInstanceId Id { get; }

        /// <summary>Düştüğü kat.</summary>
        public LayerId SourceLayer { get; }

        /// <summary>Elle yazılmış eşya (set parçası ya da Epic lore eşyası); üretilmiş sıradan eşyada null.</summary>
        public Item? BaseItem { get; }

        public ItemSlot Slot { get; }

        public Rarity Rarity { get; }

        /// <summary>Çekiliş sırasıyla; aynı affix iki kez yoktur.</summary>
        public IReadOnlyList<RolledAffix> Affixes { get; }

        /// <summary>Eskiden yeniye izler; ilki eşyanın düştüğü katın atasıdır.</summary>
        public IReadOnlyList<ItemTrace> Traces { get; }

        /// <summary>Ata setinin kimliği; set parçası değilse null.</summary>
        public SetId? SetId { get; }

        public bool IsHeirloom { get; }

        /// <summary>
        /// Bu eşyaya şimdiye kadar yapılmış reroll sayısı; yeni eşyada 0, her reroll'da +1. Bir sonraki reroll'un
        /// RNG'si bu değerle türetilir: reroll_seed = H(kol_seed, REROLL, item_id, RerollCount).
        /// </summary>
        public int RerollCount { get; }

        /// <summary>Ata seti parçası mı (giyme etkisi F1-10'da).</summary>
        public bool IsSetPiece => SetId.HasValue;

        public bool HasUnreadTrace
        {
            get
            {
                foreach (var trace in Traces)
                {
                    if (!trace.IsRead)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public ItemTrace LatestTrace => Traces[Traces.Count - 1];

        internal static ItemInstance Create(ItemInstanceId id, LayerId sourceLayer, Item? baseItem, ItemSlot slot, Rarity rarity,
            List<RolledAffix> affixes, ItemTrace origin, SetId? setId) =>
            new ItemInstance(id, sourceLayer, baseItem, slot, rarity, affixes.AsReadOnly(), Array.AsReadOnly(new[] { origin }), setId, false, 0);

        /// <summary>
        /// Kahraman eşyayı taşıdığında izi eklenir (okunmamış). Son iz zaten bu kahramanınsa eşya değişmez.
        /// Sefer mantığı F1-06'da bağlanır.
        /// </summary>
        public ItemInstance WithHeroTrace(HeroId hero)
        {
            var trace = ItemTrace.FromHero(hero);
            if (LatestTrace.SameOwner(trace))
            {
                return this;
            }

            var traces = new List<ItemTrace>(Traces) { trace };
            return new ItemInstance(Id, SourceLayer, BaseItem, Slot, Rarity, Affixes, traces.AsReadOnly(), SetId, IsHeirloom, RerollCount);
        }

        /// <summary>Bütün izler okunmuş olur.</summary>
        public ItemInstance WithTracesRead()
        {
            if (!HasUnreadTrace)
            {
                return this;
            }

            var traces = new List<ItemTrace>(Traces.Count);
            foreach (var trace in Traces)
            {
                traces.Add(trace.AsRead());
            }

            return new ItemInstance(Id, SourceLayer, BaseItem, Slot, Rarity, Affixes, traces.AsReadOnly(), SetId, IsHeirloom, RerollCount);
        }

        /// <summary>Heirloom işareti (Redescent'te kalacak eşya). Sayı sınırı (en fazla 3) sunucuda, F2'de.</summary>
        public ItemInstance AsHeirloom() =>
            IsHeirloom ? this : new ItemInstance(Id, SourceLayer, BaseItem, Slot, Rarity, Affixes, Traces, SetId, true, RerollCount);

        /// <summary>
        /// Succession'da geçen Heirloom: işaretlenir ve izi önceki Erlik olur. Eski izler silinir, yeni iz
        /// okunmamıştır. Tek Heirloom sınırı sunucuda, F2'de.
        /// </summary>
        public ItemInstance ForSuccession(int previousErlikGeneration) =>
            new ItemInstance(Id, SourceLayer, BaseItem, Slot, Rarity, Affixes,
                Array.AsReadOnly(new[] { ItemTrace.FromPreviousErlik(previousErlikGeneration) }), SetId, true, RerollCount);

        /// <summary>Reroll sonucu: affix'ler değişir, sayaç +1; kimlik, nadirlik, taban eşya ve izler aynı kalır.</summary>
        internal ItemInstance WithRerolledAffixes(List<RolledAffix> affixes) =>
            new ItemInstance(Id, SourceLayer, BaseItem, Slot, Rarity, affixes.AsReadOnly(), Traces, SetId, IsHeirloom, checked(RerollCount + 1));

        /// <summary>Eşyanın stat katkısı, F1-02 değiştiricileri olarak (StatCalculator'a verilir).</summary>
        public IReadOnlyList<StatModifier> ToModifiers()
        {
            var modifiers = new StatModifier[Affixes.Count];
            for (var i = 0; i < modifiers.Length; i++)
            {
                modifiers[i] = Affixes[i].ToModifier();
            }

            return Array.AsReadOnly(modifiers);
        }

        /// <summary>
        /// Anvil Journeyman bu eşyayı eritebilir mi: oyuncunun seçtiği nadirliğin altında olmalı, ve Ata seti
        /// parçası, Heirloom, Epic ya da okunmamış izli olmamalı (Kurgu İncili, Örs Kalfası).
        /// </summary>
        public bool JourneymanMayMelt(Rarity meltBelow) =>
            Rarity < meltBelow && !IsSetPiece && !IsHeirloom && Rarity != Rarity.Epic && !HasUnreadTrace;
    }
}
