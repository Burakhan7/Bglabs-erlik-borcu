using System;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Numerics;

namespace ErlikBorcu.Core.Expeditions
{
    /// <summary>
    /// Sıradan seferin denge değerleri. Kanonda sayı yok: bütün değerler yer tutucudur.
    /// <b>Denge değeri, F1-12'de ayarlanacak.</b> Tek tanım yeri burasıdır.
    /// </summary>
    public static class ExpeditionBalance
    {
        // ---- Denge değeri, F1-12'de ayarlanacak. ----

        // Sınıfın taban statları: Damage, Toughness, Speed. İçerikte kahraman statı yok.
        private static readonly int[][] ClassBaseStats =
        {
            new[] { 8, 14, 6 },  // Vanguard (Alp)
            new[] { 12, 6, 10 }, // Hunter (Avcı)
            new[] { 10, 8, 8 },  // Shaman (Kam)
            new[] { 11, 7, 12 }, // Wolf (Kurt)
        };

        // Katın zorluğu (takım gücü bunun altındaysa sefer yenilgiyle biter), kat sırası 1-9.
        private static readonly int[] DifficultyByLayer = { 25, 40, 55, 70, 85, 100, 115, 130, 145 };

        // Dakika başı derinlik artışı, onbinde bir (10000 = %100), kat sırası 1-9. Yaklaşık 120 × kat dakikada dolar.
        private static readonly int[] DepthPerMinuteByLayer = { 84, 42, 28, 21, 17, 14, 12, 11, 10 };

        // Kormos başına kor, kat sırası 1-9.
        private static readonly int[] EmbersPerKillByLayer = { 1, 2, 3, 4, 5, 6, 7, 8, 9 };

        /// <summary>Güç = zorluk iken dakika başı beklenen öldürme.</summary>
        public const int KillsPerMinuteAtParity = 4;

        /// <summary>Öldürmeyi artıran güç oranının üst sınırı: güç bunun üstünde olsa da en fazla zorluk × 3 sayılır.</summary>
        public const int KillPowerRatioCap = 3;

        /// <summary>Öldürülen kormos başına loot şansı, binde bir.</summary>
        public const int LootChancePerKillPermille = 25;

        /// <summary>
        /// Yenilgi: güç &lt; zorluk ise takım ⌊10 × güç / zorluk⌋ dakika (en az 1) savaşır, sonra yenilir.
        /// </summary>
        public const int DefeatGraceMinutes = 10;

        // ---- Kanon değeri (yer tutucu değil). ----

        /// <summary>Kanon: yaralı kahraman bir sonraki seferinde %20 zayıf savaşır (Multiplier 0.8).</summary>
        public static readonly Fixed InjuredMultiplier = Fixed.FromPercent(80);

        /// <summary>Derinlik birimi: onbinde bir; 10000 = %100 (boss kapısı).</summary>
        public const int FullDepth = 10000;

        public static Fixed BaseStat(HeroClass heroClass, Stats.StatType stat)
        {
            var c = (int)heroClass;
            var s = (int)stat;
            if (c < 0 || c >= ClassBaseStats.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(heroClass));
            }

            if (s < 0 || s >= ClassBaseStats[c].Length)
            {
                throw new ArgumentOutOfRangeException(nameof(stat));
            }

            return Fixed.FromInt(ClassBaseStats[c][s]);
        }

        public static Fixed Difficulty(int layerOrder) => Fixed.FromInt(DifficultyByLayer[Index(layerOrder)]);

        public static int DepthPerMinute(int layerOrder) => DepthPerMinuteByLayer[Index(layerOrder)];

        public static int EmbersPerKill(int layerOrder) => EmbersPerKillByLayer[Index(layerOrder)];

        private static int Index(int layerOrder)
        {
            if (layerOrder < 1 || layerOrder > DifficultyByLayer.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(layerOrder), "Kat sırası 1-9 olmalı.");
            }

            return layerOrder - 1;
        }
    }
}
