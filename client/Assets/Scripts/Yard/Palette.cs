using UnityEngine;

namespace ErlikBorcu.Client.Yard
{
    /// <summary>
    /// Endesga 32 paletinden yer tutucu renkler (F3-02). Gerçek sprite'lar F3-09'da gelir; renkler yalnızca kutular ve
    /// arayüz içindir. Kırmızılar (a22633, e43b44, ff0044) bilerek kullanılmaz: kırmızı nokta ve uyarı dili yok.
    /// </summary>
    public static class Palette
    {
        public static readonly Color Night = Hex(0x181425);
        public static readonly Color Slate = Hex(0x262b44);
        public static readonly Color Steel = Hex(0x3a4466);
        public static readonly Color Dusk = Hex(0x5a6988);
        public static readonly Color Mist = Hex(0x8b9bb4);
        public static readonly Color Silver = Hex(0xc0cbdc);
        public static readonly Color Bone = Hex(0xead4aa);
        public static readonly Color Sand = Hex(0xe4a672);
        public static readonly Color Leather = Hex(0xb86f50);
        public static readonly Color Rust = Hex(0x733e39);
        public static readonly Color Soot = Hex(0x3e2731);
        public static readonly Color Deep = Hex(0x124e89);
        public static readonly Color Sea = Hex(0x193c3e);
        public static readonly Color Moss = Hex(0x3e8948);
        public static readonly Color Pine = Hex(0x265c42);
        public static readonly Color Gold = Hex(0xfeae34);
        public static readonly Color Plum = Hex(0x68386c);

        public static Color Hex(int rgb) => new Color32((byte)((rgb >> 16) & 0xff), (byte)((rgb >> 8) & 0xff), (byte)(rgb & 0xff), 255);

        /// <summary>Kutunun üstündeki yazı rengi: açık zeminde koyu, koyu zeminde açık.</summary>
        public static Color TextOn(Color background) =>
            0.299f * background.r + 0.587f * background.g + 0.114f * background.b > 0.55f ? Night : Bone;
    }
}
