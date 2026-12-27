using System;
using System.Collections.Generic;

namespace ErlikBorcu.Core.Items
{
    /// <summary>
    /// Kolun envanteri: eşyalar ve kor. Değişmezdir. Seferden toplanan ganimet ve kor buraya geçer. Kalıcı saklama
    /// sunucunun işidir; sunucu durumu yüklerken bu kurucuyu kullanır.
    /// </summary>
    public sealed class Inventory
    {
        public static readonly Inventory Empty = new Inventory(Array.Empty<ItemInstance>(), 0);

        public Inventory(IEnumerable<ItemInstance> items, long embers)
        {
            if (items == null)
            {
                throw new ArgumentNullException(nameof(items));
            }

            if (embers < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(embers), "Kor negatif olamaz.");
            }

            var list = new List<ItemInstance>();
            foreach (var item in items)
            {
                list.Add(item ?? throw new ArgumentException("Boş eşya.", nameof(items)));
            }

            Items = list.AsReadOnly();
            Embers = embers;
        }

        public IReadOnlyList<ItemInstance> Items { get; }

        public long Embers { get; }

        /// <summary>Eşyaları sona ekler ve koru artırır.</summary>
        public Inventory Add(IEnumerable<ItemInstance> items, long embers)
        {
            if (embers < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(embers), "Kor negatif olamaz.");
            }

            var list = new List<ItemInstance>(Items);
            list.AddRange(items ?? throw new ArgumentNullException(nameof(items)));
            return new Inventory(list, checked(Embers + embers));
        }
    }
}
