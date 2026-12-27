using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;

namespace ErlikBorcu.Core.Anvil
{
    /// <summary>
    /// Kara Örs'ün kor değerleri. Kanonda sayı yok: bütün değerler yer tutucudur.
    /// <b>Denge değeri, F1-12'de ayarlanacak.</b> Tek tanım yeri burasıdır.
    /// </summary>
    public static class AnvilBalance
    {
        // Denge değeri, F1-12'de ayarlanacak.
        // Eritmenin verdiği kor; satır = eşyanın düştüğü katın sırası (1-9),
        // sütun = nadirlik (Common, Wrought, Rare, Epic, Ancestral).
        // Kat 1 satırı taban değerdir; her kat tabanın %20'si kadar artar (yarımda yukarı yuvarlanmış).
        private static readonly int[][] MeltEmbersByLayer =
        {
            new[] { 2, 5, 12, 30, 75 },
            new[] { 2, 6, 14, 36, 90 },
            new[] { 3, 7, 17, 42, 105 },
            new[] { 3, 8, 19, 48, 120 },
            new[] { 4, 9, 22, 54, 135 },
            new[] { 4, 10, 24, 60, 150 },
            new[] { 4, 11, 26, 66, 165 },
            new[] { 5, 12, 29, 72, 180 },
            new[] { 5, 13, 31, 78, 195 },
        };

        // Denge değeri, F1-12'de ayarlanacak.
        // Bir reroll'un kor bedeli, nadirliğe göre (Common, Wrought, Rare, Epic, Ancestral). Sabit: reroll sayısıyla artmaz.
        // Common'ın affix'i olmadığı için reroll edilemez; bedeli 0 ve kullanılmaz.
        private static readonly int[] RerollCostByRarity = { 0, 4, 10, 25, 50 };

        /// <summary>Kat sırası 1-9 ve nadirliğe göre eritme koru.</summary>
        public static long MeltEmbers(int layerOrder, Rarity rarity)
        {
            if (layerOrder < 1 || layerOrder > MeltEmbersByLayer.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(layerOrder), "Kat sırası 1-9 olmalı.");
            }

            return MeltEmbersByLayer[layerOrder - 1][RarityIndex(rarity)];
        }

        /// <summary>Nadirliğe göre bir reroll'un kor bedeli.</summary>
        public static long RerollCost(Rarity rarity) => RerollCostByRarity[RarityIndex(rarity)];

        /// <summary>Tablonun bir kopyası (README ve testler için): [kat sırası - 1][nadirlik].</summary>
        public static IReadOnlyList<IReadOnlyList<int>> MeltTable()
        {
            var rows = new IReadOnlyList<int>[MeltEmbersByLayer.Length];
            for (var i = 0; i < rows.Length; i++)
            {
                rows[i] = Array.AsReadOnly((int[])MeltEmbersByLayer[i].Clone());
            }

            return Array.AsReadOnly(rows);
        }

        private static int RarityIndex(Rarity rarity)
        {
            var index = (int)rarity;
            if (index < 0 || index >= RerollCostByRarity.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(rarity));
            }

            return index;
        }
    }
}
