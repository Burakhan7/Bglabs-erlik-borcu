using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Items
{
    /// <summary>
    /// Tamu'dan düşen eşyayı üretir. Seed türetmez: verilen RNG'yi (seed ağacındaki bir yaprak, ör.
    /// <c>SeferSeed.Minute(d).CreateRandom()</c> ya da <c>DeepSeed.Minute(d).CreateRandom()</c>) kullanır.
    /// Aynı RNG durumu birebir aynı eşyayı verir.
    ///
    /// <para>Çekiş sırası (tools/reference/item_generation_ref.py ile aynı; değişirse kayıtlı eşyalar bozulur):</para>
    /// <list type="number">
    /// <item>kimlik = NextULong()</item>
    /// <item>nadirlik: r = NextInt(toplam ağırlık), kata göre ağırlık tablosunda birikimli seçim</item>
    /// <item>Ancestral ise: katın setinden parça = NextInt(parça sayısı); sette parça yoksa nadirlik Epic olur (çekiş yok)</item>
    /// <item>Epic ise: katın atasına ait elle yazılmış Epic eşya varsa = NextInt(aday sayısı); yoksa genel Epic</item>
    /// <item>yuva: taban eşyanınki; yoksa NextInt(3) (Weapon, Armor, Ring)</item>
    /// <item>her affix için: r = NextInt(kalan ağırlık), seçilen havuzdan çıkar; değer = NextLongInclusive(min.Raw, max.Raw)</item>
    /// </list>
    /// </summary>
    public sealed class ItemGenerator
    {
        private static readonly ItemSlot[] Slots = AffixPools.Slots;

        private readonly ContentPack _pack;
        private readonly AffixPools _affixes;
        private readonly Dictionary<GlossaryId, List<Item>> _epicByAncestor = new Dictionary<GlossaryId, List<Item>>();

        public ItemGenerator(ContentPack pack)
        {
            _pack = pack ?? throw new ArgumentNullException(nameof(pack));
            Sets = SetCatalog.FromContent(pack);
            _affixes = new AffixPools(pack);

            // pack.Items kimliğe göre sıralı: adaylar da sıralı kalır.
            foreach (var item in pack.Items)
            {
                if (item.Rarity == Rarity.Epic && !item.SetId.HasValue && item.TraceAncestor != null)
                {
                    if (!_epicByAncestor.TryGetValue(item.TraceAncestor.Id, out var list))
                    {
                        list = new List<Item>();
                        _epicByAncestor.Add(item.TraceAncestor.Id, list);
                    }

                    list.Add(item);
                }
            }
        }

        public SetCatalog Sets { get; }

        /// <summary><paramref name="layer"/>'da düşen bir eşya üretir; <paramref name="rng"/> ilerler.</summary>
        public ItemInstance Generate(Layer layer, XorShift128Plus rng)
        {
            Check(layer, rng);
            var id = new ItemInstanceId(rng.NextULong());
            var rarity = PickRarity(layer.Order, rng);
            var ancestor = layer.Boss.Glossary;

            Item? baseItem = null;
            if (rarity == Rarity.Ancestral)
            {
                var pieces = Sets.ForLayer(layer).Pieces;
                if (pieces.Count == 0)
                {
                    rarity = Rarity.Epic; // setin parçası içerikte yok (içerik F3-11'de)
                }
                else
                {
                    baseItem = pieces[rng.NextInt(pieces.Count)];
                }
            }

            if (rarity == Rarity.Epic && _epicByAncestor.TryGetValue(ancestor.Id, out var epics))
            {
                baseItem = epics[rng.NextInt(epics.Count)];
            }

            var slot = baseItem?.Slot ?? Slots[rng.NextInt(Slots.Length)];
            var affixes = _affixes.Roll(slot, ItemBalance.AffixCount(rarity), rng);

            return ItemInstance.Create(id, layer.Id, baseItem, slot, rarity, affixes, ItemTrace.FromAncestor(ancestor.Id), baseItem?.SetId);
        }

        /// <summary>
        /// Garanti Common eşya (F3-04, girişin öğretici seferi). Çekiş sırası <see cref="Generate"/>'inkidir, nadirlik çekişi
        /// yoktur: kimlik = NextULong(), yuva = NextInt(3); Common'da affix yok (<see cref="ItemBalance.AffixCount"/>),
        /// taban eşya ve set yok.
        /// </summary>
        public ItemInstance GenerateCommon(Layer layer, XorShift128Plus rng)
        {
            Check(layer, rng);
            var id = new ItemInstanceId(rng.NextULong());
            var slot = Slots[rng.NextInt(Slots.Length)];
            var affixes = _affixes.Roll(slot, ItemBalance.AffixCount(Rarity.Common), rng);
            return ItemInstance.Create(id, layer.Id, null, slot, Rarity.Common, affixes, ItemTrace.FromAncestor(layer.Boss.Glossary.Id), null);
        }

        private void Check(Layer layer, XorShift128Plus rng)
        {
            if (layer == null)
            {
                throw new ArgumentNullException(nameof(layer));
            }

            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            if (!_pack.TryGetLayer(layer.Id, out var own) || !ReferenceEquals(own, layer))
            {
                throw new ArgumentException($"{layer.Id} bu içerik paketinin katı değil.", nameof(layer));
            }
        }

        private static Rarity PickRarity(int layerOrder, XorShift128Plus rng)
        {
            var weights = ItemBalance.RarityWeights(layerOrder);
            var total = 0;
            foreach (var w in weights)
            {
                total = checked(total + w);
            }

            var r = rng.NextInt(total);
            for (var i = 0; i < weights.Count; i++)
            {
                if (r < weights[i])
                {
                    return (Rarity)i;
                }

                r -= weights[i];
            }

            throw new InvalidOperationException("Nadirlik ağırlıkları tutarsız.");
        }
    }
}
