using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;

namespace ErlikBorcu.Core.Items
{
    /// <summary>
    /// Bir katın atasına ait Ata seti. Set, boss'un <c>set_id</c>'sidir; parçaları esyalar.csv'de o
    /// <c>set_id</c>'yi taşıyan eşyalardır ve hepsi Ancestral nadirliktedir.
    /// </summary>
    public sealed class AncestorSet
    {
        internal AncestorSet(SetId id, Boss boss, IReadOnlyList<Item> pieces)
        {
            Id = id;
            Boss = boss;
            Pieces = pieces;
        }

        public SetId Id { get; }

        public Boss Boss { get; }

        public Layer Layer => Boss.Layer;

        /// <summary>Setin atası (sözlükte tür: ata).</summary>
        public GlossaryEntry Ancestor => Boss.Glossary;

        /// <summary>Parçalar, kimliğe göre sıralı. İçerikte henüz parçası olmayan sette boş.</summary>
        public IReadOnlyList<Item> Pieces { get; }

        /// <summary>
        /// Bir kahramanın kuşamı bu setin bütün parçalarını taşıyor mu (Kurgu İncili, Karalık tablosu: "Bir atanın tam
        /// setini giymek"). Parçası olmayan set giyilmiş sayılmaz. Kuşam bir kahramanındır (yuva başına bir eşya).
        /// </summary>
        public bool IsWornBy(IEnumerable<ItemInstance> equipment)
        {
            if (equipment == null)
            {
                throw new ArgumentNullException(nameof(equipment));
            }

            if (Pieces.Count == 0)
            {
                return false;
            }

            var worn = new HashSet<ItemId>();
            foreach (var item in equipment)
            {
                if (item != null && item.BaseItem != null && item.SetId.HasValue && item.SetId.Value.Equals(Id))
                {
                    worn.Add(item.BaseItem.Id);
                }
            }

            foreach (var piece in Pieces)
            {
                if (!worn.Contains(piece.Id))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>İçerik paketindeki Ata setleri.</summary>
    public sealed class SetCatalog
    {
        private readonly Dictionary<SetId, AncestorSet> _sets;

        private SetCatalog(Dictionary<SetId, AncestorSet> sets, IReadOnlyList<AncestorSet> ordered)
        {
            _sets = sets;
            Sets = ordered;
        }

        /// <summary>Setler, kimliğe göre sıralı.</summary>
        public IReadOnlyList<AncestorSet> Sets { get; }

        /// <summary>
        /// Setleri içerikten kurar. Bir parçanın <c>set_id</c>'si hiçbir boss'un seti değilse, bir set iki boss'a
        /// aitse ya da bir parça Ancestral değilse <see cref="ContentPackException"/>.
        /// </summary>
        public static SetCatalog FromContent(ContentPack pack)
        {
            if (pack == null)
            {
                throw new ArgumentNullException(nameof(pack));
            }

            var pieces = new Dictionary<SetId, List<Item>>();
            var sets = new Dictionary<SetId, AncestorSet>();
            foreach (var boss in pack.Bosses)
            {
                if (pieces.ContainsKey(boss.SetId))
                {
                    throw new ContentPackException($"bosslar ({boss.Id}), 'set_id': {boss.SetId} başka bir boss'un da seti.");
                }

                pieces.Add(boss.SetId, new List<Item>());
            }

            foreach (var item in pack.Items)
            {
                if (!item.SetId.HasValue)
                {
                    continue;
                }

                if (!pieces.TryGetValue(item.SetId.Value, out var list))
                {
                    throw new ContentPackException($"esyalar ({item.Id}), 'set_id': {item.SetId} hiçbir boss'un seti değil.");
                }

                if (item.Rarity != Rarity.Ancestral)
                {
                    throw new ContentPackException($"esyalar ({item.Id}), 'nadirlik': set parçası Ancestral (ata) olmalı.");
                }

                list.Add(item); // pack.Items kimliğe göre sıralı: parçalar da sıralı kalır.
            }

            var ordered = new List<AncestorSet>();
            foreach (var boss in pack.Bosses)
            {
                var set = new AncestorSet(boss.SetId, boss, pieces[boss.SetId].AsReadOnly());
                sets.Add(set.Id, set);
                ordered.Add(set);
            }

            ordered.Sort((a, b) => a.Id.CompareTo(b.Id));
            return new SetCatalog(sets, ordered.AsReadOnly());
        }

        public AncestorSet GetSet(SetId id)
        {
            if (_sets.TryGetValue(id, out var set))
            {
                return set;
            }

            throw new KeyNotFoundException($"Ata seti yok: {id}");
        }

        public bool TryGetSet(SetId id, out AncestorSet set) => _sets.TryGetValue(id, out set!);

        /// <summary>Kuşamın tamamını taşıdığı setler, kimliğe göre sıralı (<see cref="AncestorSet.IsWornBy"/>).</summary>
        public IReadOnlyList<AncestorSet> WornBy(IEnumerable<ItemInstance> equipment)
        {
            if (equipment == null)
            {
                throw new ArgumentNullException(nameof(equipment));
            }

            var items = new List<ItemInstance>(equipment);
            var worn = new List<AncestorSet>();
            foreach (var set in Sets)
            {
                if (set.IsWornBy(items))
                {
                    worn.Add(set);
                }
            }

            return worn.AsReadOnly();
        }

        /// <summary>Katın atasının seti.</summary>
        public AncestorSet ForLayer(Layer layer) => GetSet(layer.Boss.SetId);
    }

    /// <summary>
    /// Hangi set parçalarının en az bir kez düştüğü. Değişmezdir: ekleme yeni bir koleksiyon döner.
    /// "Set tamamlandı" Black Maiden adının koşuludur; adı açma mantığı F1-10/F3'te.
    /// </summary>
    public sealed class SetCollection
    {
        /// <summary>(set, parça) çiftleri; sete, sonra parçaya göre sıralı.</summary>
        private readonly (SetId Set, ItemId Piece)[] _dropped;

        private SetCollection((SetId, ItemId)[] dropped)
        {
            _dropped = dropped;
        }

        public static SetCollection Empty { get; } = new SetCollection(Array.Empty<(SetId, ItemId)>());

        public int Count => _dropped.Length;

        /// <summary>Düşen eşya bir set parçasıysa kaydeder; değilse ya da zaten kayıtlıysa aynı koleksiyonu döner.</summary>
        public SetCollection WithDrop(ItemInstance item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            return item.SetId.HasValue && item.BaseItem != null ? WithPiece(item.SetId.Value, item.BaseItem.Id) : this;
        }

        public SetCollection WithPiece(SetId set, ItemId piece)
        {
            var index = Find(set, piece);
            if (index >= 0)
            {
                return this;
            }

            var insert = ~index;
            var next = new (SetId, ItemId)[_dropped.Length + 1];
            Array.Copy(_dropped, 0, next, 0, insert);
            next[insert] = (set, piece);
            Array.Copy(_dropped, insert, next, insert + 1, _dropped.Length - insert);
            return new SetCollection(next);
        }

        public bool HasDropped(SetId set, ItemId piece) => Find(set, piece) >= 0;

        /// <summary>Bu setten düşmüş parçalar, kimliğe göre sıralı.</summary>
        public IReadOnlyList<ItemId> DroppedPieces(SetId set)
        {
            var result = new List<ItemId>();
            foreach (var (s, piece) in _dropped)
            {
                if (s == set)
                {
                    result.Add(piece);
                }
            }

            return result.AsReadOnly();
        }

        /// <summary>Setin bütün parçaları en az bir kez düştü mü. İçerikte parçası olmayan set tamamlanmış sayılmaz.</summary>
        public bool IsComplete(AncestorSet set)
        {
            if (set == null)
            {
                throw new ArgumentNullException(nameof(set));
            }

            if (set.Pieces.Count == 0)
            {
                return false;
            }

            foreach (var piece in set.Pieces)
            {
                if (!HasDropped(set.Id, piece.Id))
                {
                    return false;
                }
            }

            return true;
        }

        private int Find(SetId set, ItemId piece)
        {
            int lo = 0, hi = _dropped.Length - 1;
            while (lo <= hi)
            {
                var mid = (lo + hi) >> 1;
                var c = Compare(_dropped[mid], (set, piece));
                if (c == 0)
                {
                    return mid;
                }

                if (c < 0)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            return ~lo;
        }

        private static int Compare((SetId Set, ItemId Piece) a, (SetId Set, ItemId Piece) b)
        {
            var c = a.Set.CompareTo(b.Set);
            return c != 0 ? c : a.Piece.CompareTo(b.Piece);
        }
    }
}
