using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;

namespace ErlikBorcu.Core.Ledger
{
    /// <summary>
    /// Ledger of Debt'in ata anısı kuralı (Kurgu İncili › Ledger of Debt, F3-07): izli bir eşya eritilince, izindeki
    /// atanın henüz yazılmamış anılarından sırası (anilar.sira) en küçük olanı sayfa olur. Anıları tükenen atanın izli
    /// eşyası yalnızca Paid satırı yazar. Kural deterministiktir: yalnızca içerik ve defterde yazılı anılar belirler.
    /// <para>
    /// Yalnızca Tamu atasının izi anı açar. Önceki bir Erlik'in izi (Succession'da geçen Heirloom) ve kahraman izi açmaz:
    /// onların sayfaları (kahraman son sözü, Molten Ancestor…) sonraki görevlerin sayfa türleridir.
    /// </para>
    /// </summary>
    public static class LedgerMemories
    {
        /// <summary>Eşyanın izindeki Tamu atası; anı açmayan izde ya da izsiz eşyada null.</summary>
        public static GlossaryId? AncestorOf(ItemInstance item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            return item.Trace is ItemTrace trace && trace.Kind == ItemTraceKind.Ancestor ? trace.Ancestor : null;
        }

        /// <summary>
        /// Atanın sıradaki anısı: <paramref name="written"/>'da olmayanların en küçük sıralısı. Tükendiyse ya da atanın
        /// anısı yoksa null.
        /// </summary>
        public static Memory? Next(ContentPack pack, GlossaryId ancestor, IEnumerable<MemoryId> written)
        {
            if (pack == null)
            {
                throw new ArgumentNullException(nameof(pack));
            }

            if (written == null)
            {
                throw new ArgumentNullException(nameof(written));
            }

            var done = new HashSet<MemoryId>(written);
            foreach (var memory in pack.MemoriesOf(ancestor))
            {
                if (!done.Contains(memory.Id))
                {
                    return memory;
                }
            }

            return null;
        }

        /// <summary>Eşya eritilince yazılacak anı (<see cref="AncestorOf"/> ve <see cref="Next"/>); yoksa null.</summary>
        public static Memory? OnMelt(ContentPack pack, ItemInstance item, IEnumerable<MemoryId> written) =>
            AncestorOf(item) is GlossaryId ancestor ? Next(pack, ancestor, written) : null;
    }
}
