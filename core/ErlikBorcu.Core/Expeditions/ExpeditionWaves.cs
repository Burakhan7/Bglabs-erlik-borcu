using System;
using ErlikBorcu.Core.Content;

namespace ErlikBorcu.Core.Expeditions
{
    /// <summary>Seferin o anki dalgası: katın kaçıncı dalgası ve boss kapısına kalan dalga sayısı (F3-08).</summary>
    public sealed class WaveProgress
    {
        internal WaveProgress(Wave? current, int number, int count, int left)
        {
            Current = current;
            Number = number;
            Count = count;
            Left = left;
        }

        /// <summary>Takımın savaştığı dalga; boss kapısı açıksa ya da katın dalgası yoksa null.</summary>
        public Wave? Current { get; }

        /// <summary>Dalganın sırası (1'den); kapı açıksa <see cref="Count"/>, dalga yoksa 0.</summary>
        public int Number { get; }

        /// <summary>Katın dalga sayısı.</summary>
        public int Count { get; }

        /// <summary>Boss kapısına kalan dalga, o anki dahil; kapı açıksa 0.</summary>
        public int Left { get; }
    }

    /// <summary>
    /// Dalga düzeni (F3-08): katın dalgaları (dalgalar.csv) derinliği eşit parçalara böler. Kural yalnızca gösterimdir; seferin
    /// öldürme, kor ve loot kuralı (<see cref="Expedition"/>) dalgaya bakmaz ve değişmez. Kormos statları yer tutucudur.
    /// </summary>
    public static class ExpeditionWaves
    {
        /// <param name="layer">Seferin katı.</param>
        /// <param name="depth">Onbinde bir derinlik (<see cref="ExpeditionBalance.FullDepth"/> = boss kapısı).</param>
        public static WaveProgress At(Layer layer, int depth)
        {
            if (layer == null)
            {
                throw new ArgumentNullException(nameof(layer));
            }

            var count = layer.Waves.Count;
            if (count == 0)
            {
                return new WaveProgress(null, 0, 0, 0);
            }

            if (depth >= ExpeditionBalance.FullDepth)
            {
                return new WaveProgress(null, count, count, 0);
            }

            var index = (int)((long)Math.Max(0, depth) * count / ExpeditionBalance.FullDepth);
            return new WaveProgress(layer.Waves[index], index + 1, count, count - index);
        }
    }
}
