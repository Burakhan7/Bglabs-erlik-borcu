using System;
using ErlikBorcu.Core.Anvil;

namespace ErlikBorcu.Core.Barks
{
    /// <summary>
    /// Crow'un reroll tepkisinin tonu (F3-06): eşyanın bu kuşaktaki reroll sayısının bandı. İstemci sayacı görmez (F2-05);
    /// sunucu yanıtta yalnızca bandın adını verir, istemci replik motoruna bandın ilk değerini olgu olarak geçer.
    /// </summary>
    public enum RerollTone
    {
        /// <summary>1-9: alay.</summary>
        Mocking = 0,

        /// <summary>10-20: alay azalır.</summary>
        Waning = 1,

        /// <summary>21 ve üstü: tedirginlik (kanon: aynı eşyaya 20'den fazla reroll).</summary>
        Uneasy = 2,
    }

    /// <summary>
    /// Reroll tonunun bantları. Eşikler replik tablosunun <c>on_item_reroll</c> koşullarıyla aynıdır (F3-03:
    /// <c>reroll_sayisi&lt;=9</c>, <c>10-20</c>, <c>&gt;=21</c>); Core testi gerçek paketle her sayıda aynı satırların
    /// seçildiğini denetler, tablo değişirse test kırılır.
    /// </summary>
    public static class RerollTones
    {
        /// <summary>Alayın azaldığı ilk reroll (F3-03 eşiği).</summary>
        public const int WaningFrom = 10;

        /// <summary>Tedirginliğin başladığı reroll: kanondaki 20'yi aşan ilk reroll (<see cref="BlackAnvil.ExcessiveRerollThreshold"/>).</summary>
        public const int UneasyFrom = BlackAnvil.ExcessiveRerollThreshold + 1;

        /// <summary>Eşyanın reroll sayısının (bu reroll dahil) bandı.</summary>
        public static RerollTone Of(long rerolls)
        {
            if (rerolls < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(rerolls), "Ton bir reroll'dan sonra sorulur.");
            }

            return rerolls >= UneasyFrom ? RerollTone.Uneasy : rerolls >= WaningFrom ? RerollTone.Waning : RerollTone.Mocking;
        }

        /// <summary>Replik motoruna verilen <c>reroll_sayisi</c> olgusu: bandın ilk değeri (1, 10, 21).</summary>
        public static long Fact(RerollTone tone) => tone switch
        {
            RerollTone.Mocking => 1,
            RerollTone.Waning => WaningFrom,
            RerollTone.Uneasy => UneasyFrom,
            _ => throw new ArgumentOutOfRangeException(nameof(tone), tone, null),
        };

        /// <summary>Yanıttaki adı: mocking, waning, uneasy.</summary>
        public static string Name(RerollTone tone) => tone switch
        {
            RerollTone.Mocking => "mocking",
            RerollTone.Waning => "waning",
            RerollTone.Uneasy => "uneasy",
            _ => throw new ArgumentOutOfRangeException(nameof(tone), tone, null),
        };

        /// <summary>Yanıttaki addan; bilinmeyen değer null.</summary>
        public static RerollTone? Parse(string? name) => name switch
        {
            "mocking" => RerollTone.Mocking,
            "waning" => RerollTone.Waning,
            "uneasy" => RerollTone.Uneasy,
            _ => null,
        };
    }
}
