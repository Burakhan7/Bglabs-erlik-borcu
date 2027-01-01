using System;
using System.Linq;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Expeditions
{
    /// <summary>
    /// Girişin öğretici seferi (Kurgu İncili › Night of Inheritance, F3-04): kahraman kuyudan iner, ilk kormosu yener ve bir
    /// eşyayla döner. Tek seferliktir ve girişe bağlıdır; günlük bütçeden düşmez, Kuyu Kandili'yle etkileşmez, yenilgiyle
    /// bitmez (girişte ölüm yalnızca babanınki). Savaş ve ganimet seed ağacının intro dalındandır
    /// (<see cref="GenSeed.Intro"/>).
    /// <para>Çekiş sırası (değişirse kayıtlı girişlerin eşyası değişir): tek RNG akışı <c>intro.CreateRandom()</c>;
    /// önce eşya (<see cref="ItemGenerator.GenerateCommon"/>), başka çekiş yok. Kormos tek ve yenilir; kor
    /// <see cref="Kills"/> × <see cref="ExpeditionBalance.EmbersPerKill"/> (kor çarpanı uygulanmaz: girişte çarpan 1).</para>
    /// </summary>
    public static class TutorialExpedition
    {
        /// <summary>Yer tutucu: öğretici seferin süresi, saniye. Denge değeri değil, giriş temposu; F3-09'da sahneyle birlikte bakılır.</summary>
        public const int DurationSeconds = 60;

        /// <summary>Kanon: tek kormos.</summary>
        public const int Kills = 1;

        /// <summary>Öğretici seferin katı: paketin ilk katı (sırası en küçük olan).</summary>
        public static Layer LayerOf(ContentPack pack)
        {
            if (pack == null)
            {
                throw new ArgumentNullException(nameof(pack));
            }

            return pack.Layers.OrderBy(l => l.Order).FirstOrDefault()
                ?? throw new InvalidOperationException("İçerik paketinde kat yok: öğretici sefer inemez.");
        }

        /// <summary>Başlangıçtan <see cref="DurationSeconds"/> geçtiyse bitti.</summary>
        public static bool IsFinished(long startSeconds, long nowSeconds) => nowSeconds - startSeconds >= DurationSeconds;

        /// <summary>Seferin sonucu: aynı seed, aynı sonuç.</summary>
        public static TutorialResult Run(ContentPack pack, IntroSeed seed)
        {
            var layer = LayerOf(pack);
            var item = new ItemGenerator(pack).GenerateCommon(layer, seed.CreateRandom());
            return new TutorialResult(layer, Kills, (long)Kills * ExpeditionBalance.EmbersPerKill(layer.Order), item);
        }
    }

    /// <summary>Öğretici seferin dönüşü: kat, öldürülen kormos, kor ve garanti Common eşya.</summary>
    public sealed class TutorialResult
    {
        public TutorialResult(Layer layer, int kills, long embers, ItemInstance item)
        {
            Layer = layer ?? throw new ArgumentNullException(nameof(layer));
            Kills = kills;
            Embers = embers;
            Item = item ?? throw new ArgumentNullException(nameof(item));
        }

        public Layer Layer { get; }

        public int Kills { get; }

        public long Embers { get; }

        public ItemInstance Item { get; }
    }
}
