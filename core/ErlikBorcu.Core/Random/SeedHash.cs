using System;

namespace ErlikBorcu.Core.Random
{
    /// <summary>
    /// Seed ağacındaki dalın etiketi. Değer, adın ASCII baytlarıdır (büyük uçtan): GEN = 0x47454E.
    /// Aynı üst seed ve aynı parametreler farklı dallarda farklı seed verir.
    /// Değerler kayıtlı oyunların parçasıdır: değiştirilmez, yalnızca yeni etiket eklenir.
    /// </summary>
    public enum SeedTag : ulong
    {
        Gen = 0x47454EUL,
        Descent = 0x44455343454E54UL,
        Sefer = 0x5345464552UL,
        Minute = 0x4D494E555445UL,
        Deep = 0x44454550UL,
        Death = 0x4445415448UL,
        Victim = 0x56494354494DUL,
        Boss = 0x424F5353UL,
        Bark = 0x4241524BUL,
        Reroll = 0x5245524F4C4CUL,
        Door = 0x444F4F52UL,
        Raid = 0x52414944UL,
        Pvp = 0x505650UL,
        BossLoot = 0x424F53534C4F4F54UL,
        Roster = 0x524F53544552UL,
        Pick = 0x5049434BUL,
        Intro = 0x494E54524FUL,
    }

    /// <summary>Seed ağacının tek türetme fonksiyonu.</summary>
    public static class SeedHash
    {
        /// <summary>
        /// Alt seed: <c>h = Mix(üst ^ etiket)</c>, sonra <c>h = Mix(h ^ parametre sayısı)</c>, sonra her
        /// parametre için sırayla <c>h = Mix(h ^ p)</c>. Mix SplitMix64'ün çıktı fonksiyonudur.
        /// Parametre sayısı karıştırıldığı için (a) ile (a, 0) farklıdır; parametreler sırayla
        /// karıştırıldığı için (a, b) ile (b, a) farklıdır.
        /// Formül değişirse kayıtlı oyunlar ve yeniden oynatmalar bozulur.
        /// </summary>
        public static ulong H(ulong parent, SeedTag tag, params ulong[] parameters)
        {
            if (parameters == null)
            {
                throw new ArgumentNullException(nameof(parameters));
            }

            ulong h = SplitMix64.Mix(parent ^ (ulong)tag);
            h = SplitMix64.Mix(h ^ (ulong)parameters.Length);
            for (var i = 0; i < parameters.Length; i++)
            {
                h = SplitMix64.Mix(h ^ parameters[i]);
            }

            return h;
        }
    }
}
