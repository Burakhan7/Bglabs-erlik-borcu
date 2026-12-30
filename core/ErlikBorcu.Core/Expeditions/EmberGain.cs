using System;
using ErlikBorcu.Core.Numerics;

namespace ErlikBorcu.Core.Expeditions
{
    /// <summary>
    /// Kor kazancı katmanı: seferin kor çarpanı (<see cref="ExpeditionPlan.EmberMultiplier"/>). Sunucu ve denge
    /// simülatörü bu tek fonksiyonu çağırır.
    /// <list type="bullet">
    /// <item>Örs ısısı (Kurgu İncili › Yeniden İniş): inilen en derin kata göre kalıcı çarpan, kat başına
    /// +%<see cref="AnvilHeatPercentPerLayer"/>. Değer kanonda öneridir (yer tutucu).</item>
    /// <item>Kat 3 reddi (Dönüm noktası 1): Kat 6'ya kadar kor kazancı %<see cref="Floor3RefusalPenaltyPercent"/>
    /// düşer.</item>
    /// </list>
    /// İkisi çarpılarak birleşir: ısı 3 ve ret cezası 1,3 × 0,85 = 1,105 verir.
    /// </summary>
    public static class EmberGain
    {
        /// <summary>Öneri (yer tutucu): örs ısısının kat başına payı, yüzde.</summary>
        public const int AnvilHeatPercentPerLayer = 10;

        /// <summary>Kanon: Kat 3'te kurbanı reddedenin Kat 6'ya kadarki kor cezası, yüzde.</summary>
        public const int Floor3RefusalPenaltyPercent = 15;

        /// <summary>Örs ısısı en fazla dokuz kat (Tamu'nun dokuz katı).</summary>
        public const int MaxAnvilHeatLayers = 9;

        /// <param name="anvilHeatLayers">Örs ısısı: önceki inişlerde inilen en derin kat (0: henüz Yeniden İniş yok).</param>
        /// <param name="floor3RefusalActive">Kat 3'te kurban reddedildi ve Kat 6'ya henüz ulaşılmadı.</param>
        public static Fixed Multiplier(int anvilHeatLayers, bool floor3RefusalActive)
        {
            if (anvilHeatLayers < 0 || anvilHeatLayers > MaxAnvilHeatLayers)
            {
                throw new ArgumentOutOfRangeException(nameof(anvilHeatLayers), "Örs ısısı 0 ile 9 kat arasında olmalı.");
            }

            var heat = Fixed.FromPercent(100 + anvilHeatLayers * AnvilHeatPercentPerLayer);
            return floor3RefusalActive ? heat * Fixed.FromPercent(100 - Floor3RefusalPenaltyPercent) : heat;
        }
    }
}
