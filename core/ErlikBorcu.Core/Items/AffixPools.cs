using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Items
{
    /// <summary>
    /// Yuvaya göre affix havuzları ve affix çekişi. Eşya üretimi (F1-04) ve reroll (F1-05) aynı çekişi kullanır:
    /// her affix için r = NextInt(kalan ağırlık), seçilen havuzdan çıkar, değer = NextLongInclusive(min.Raw, max.Raw).
    /// </summary>
    internal sealed class AffixPools
    {
        internal static readonly ItemSlot[] Slots = { ItemSlot.Weapon, ItemSlot.Armor, ItemSlot.Ring };

        private readonly Dictionary<ItemSlot, List<Affix>> _bySlot = new Dictionary<ItemSlot, List<Affix>>();

        internal AffixPools(ContentPack pack)
        {
            foreach (var slot in Slots)
            {
                _bySlot.Add(slot, new List<Affix>());
            }

            // pack.Affixes kimliğe göre sıralı: havuzlar da sıralı kalır.
            foreach (var affix in pack.Affixes)
            {
                if (affix.RarityWeight <= 0)
                {
                    continue; // ağırlığı 0 olan affix çıkmaz
                }

                foreach (var slot in affix.AllowedSlots)
                {
                    _bySlot[slot].Add(affix);
                }
            }
        }

        /// <summary>Yuvanın havuzundan, <paramref name="excluded"/> dışındaki affix sayısı.</summary>
        internal int Available(ItemSlot slot, ICollection<AffixId> excluded)
        {
            var count = 0;
            foreach (var affix in _bySlot[slot])
            {
                if (!excluded.Contains(affix.Id))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// En fazla <paramref name="count"/> affix çeker; havuz küçükse havuz kadar. <paramref name="excluded"/>
        /// havuza hiç girmez (reroll'da kilitli affix'ler).
        /// </summary>
        internal List<RolledAffix> Roll(ItemSlot slot, int count, XorShift128Plus rng, ICollection<AffixId>? excluded = null)
        {
            var pool = new List<Affix>(_bySlot[slot].Count);
            foreach (var affix in _bySlot[slot])
            {
                if (excluded == null || !excluded.Contains(affix.Id))
                {
                    pool.Add(affix);
                }
            }

            var rolled = new List<RolledAffix>(Math.Max(0, count));
            while (rolled.Count < count && pool.Count > 0)
            {
                var total = 0;
                foreach (var affix in pool)
                {
                    total = checked(total + affix.RarityWeight);
                }

                var r = rng.NextInt(total);
                var index = 0;
                while (r >= pool[index].RarityWeight)
                {
                    r -= pool[index].RarityWeight;
                    index++;
                }

                var chosen = pool[index];
                pool.RemoveAt(index); // aynı affix iki kez çıkmaz
                var raw = rng.NextLongInclusive(chosen.ValueMin.Raw, chosen.ValueMax.Raw);
                rolled.Add(new RolledAffix(chosen, Fixed.FromRaw(raw)));
            }

            return rolled;
        }
    }
}
