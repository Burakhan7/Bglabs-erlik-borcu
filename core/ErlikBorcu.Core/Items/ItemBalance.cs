using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;

namespace ErlikBorcu.Core.Items
{
    /// <summary>
    /// Eşya üretiminin denge değerleri. <b>Hepsi yer tutucudur: denge değeri, F1-12'de ayarlanacak.</b>
    /// İçerik tablolarında karşılıkları olmadığı için tek yerde, burada durur.
    /// </summary>
    public static class ItemBalance
    {
        /// <summary>Kat sırası (1-9) başına nadirlik ağırlıkları: Common, Wrought, Rare, Epic, Ancestral. Her satırın toplamı 10 000.</summary>
        private static readonly int[][] RarityWeightsByLayer =
        {
            new[] { 6000, 2800, 1000, 180, 20 },  // Kat 1
            new[] { 5600, 2950, 1150, 270, 30 },  // Kat 2
            new[] { 5200, 3050, 1300, 400, 50 },  // Kat 3
            new[] { 4800, 3100, 1450, 570, 80 },  // Kat 4
            new[] { 4400, 3150, 1600, 740, 110 }, // Kat 5
            new[] { 4000, 3150, 1750, 950, 150 }, // Kat 6
            new[] { 3600, 3150, 1900, 1150, 200 }, // Kat 7
            new[] { 3200, 3100, 2050, 1400, 250 }, // Kat 8
            new[] { 2800, 3000, 2200, 1700, 300 }, // Kat 9
        };

        /// <summary>Nadirlik başına affix sayısı (Common, Wrought, Rare, Epic, Ancestral); yuvaya uyan havuz daha küçükse havuz kadar.</summary>
        private static readonly int[] AffixCountByRarity = { 0, 1, 2, 3, 3 };

        /// <summary>Kat sırasına göre nadirlik ağırlıkları, <see cref="Rarity"/> sırasıyla.</summary>
        public static IReadOnlyList<int> RarityWeights(int layerOrder)
        {
            if (layerOrder < 1 || layerOrder > RarityWeightsByLayer.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(layerOrder), "Kat sırası 1-9 olmalı.");
            }

            return Array.AsReadOnly(RarityWeightsByLayer[layerOrder - 1]);
        }

        public static int AffixCount(Rarity rarity)
        {
            var index = (int)rarity;
            if (index < 0 || index >= AffixCountByRarity.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(rarity));
            }

            return AffixCountByRarity[index];
        }
    }
}
