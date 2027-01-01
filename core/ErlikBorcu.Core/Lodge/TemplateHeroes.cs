using System;
using System.Collections.Generic;
using System.Linq;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Lodge
{
    /// <summary>Kapıya gelen şablon kahraman: içerikteki şablon satırı (sınıf, köken) ve havuzlardan ad, meslek, dilek.</summary>
    public sealed class TemplateHero
    {
        public TemplateHero(HeroId template, HeroClass heroClass, string name, string profession, string wish, string origin)
        {
            Template = template;
            Class = heroClass;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Profession = profession ?? throw new ArgumentNullException(nameof(profession));
            Wish = wish ?? throw new ArgumentNullException(nameof(wish));
            Origin = origin ?? throw new ArgumentNullException(nameof(origin));
        }

        /// <summary>İçerikteki şablon satırı (kahramanlar.csv, tür "sablon").</summary>
        public HeroId Template { get; }

        public HeroClass Class { get; }

        public string Name { get; }

        public string Profession { get; }

        public string Wish { get; }

        public string Origin { get; }

        public override string ToString() => $"{Template}:{Class}:{Name}:{Profession}:{Wish}";
    }

    /// <summary>
    /// Şablon kahraman üretimi (kanon): ad, mesleki geçmiş ve dilek havuzlardan üretilir. Şablon satırı içerikteki şablon
    /// kahramanlar arasından, ad/meslek/dilek o satırın sınıf havuzundan seçilir. RNG çağıranın verdiği yapraktandır
    /// (günlük: <see cref="DoorSeed.CreateRandom"/>, alt sınır: <see cref="RosterSeed.CreateRandom"/>); aynı yaprak hep
    /// aynı kahramanı verir. Çekiş sırası sabittir: şablon, ad, meslek, dilek.
    /// </summary>
    public static class TemplateHeroes
    {
        /// <summary>
        /// Yer tutucu havuzlar, sınıf başına birkaç değer. Havuzların ilk sürümü F4-02'de içeriğe taşınır. Sıra kayıtlı
        /// oyunların parçasıdır: değer eklemek ya da sırayı değiştirmek aynı seed'den başka kahraman çıkarır.
        /// </summary>
        public static readonly IReadOnlyDictionary<HeroClass, Pool> Pools = new Dictionary<HeroClass, Pool>
        {
            [HeroClass.Vanguard] = new Pool(
                new[] { "Bora", "Tarkan", "Ilgaz" },
                new[] { "asker", "demirci çırağı", "kervan bekçisi" },
                new[] { "Borcunun silinmesini istiyor.", "Kardeşini Tamu'dan geri istiyor.", "Adının bir taşa yazılmasını istiyor." }),
            [HeroClass.Hunter] = new Pool(
                new[] { "Sarya", "Tolun", "Ediz" },
                new[] { "çoban", "tuzakçı", "okçu" },
                new[] { "Kaybettiğini geri istiyor.", "Sürüsünün yeniden doğmasını istiyor.", "Kıtlığın bir daha gelmemesini istiyor." }),
            [HeroClass.Shaman] = new Pool(
                new[] { "Ayzit", "Umay", "Kamka" },
                new[] { "şifacı", "ebe", "düş yorumcusu" },
                new[] { "Ölen birini bir kez daha görmek istiyor.", "Unuttuğu bir adı hatırlamak istiyor.", "Köyünün hastalıktan kurtulmasını istiyor." }),
            [HeroClass.Wolf] = new Pool(
                new[] { "Böri", "Kurtay", "Asena" },
                new[] { "iz sürücü", "avcı", "sürgün" },
                new[] { "Sürüsüne dönmek istiyor.", "Kanını döken birinin bulunmasını istiyor.", "Ormanın yanmamasını istiyor." }),
        };

        /// <summary>İçerikte şablon satırı var mı (yoksa kapıya kimse gelmez; ör. determinizm paketi).</summary>
        public static bool Available(ContentPack pack)
        {
            if (pack == null)
            {
                throw new ArgumentNullException(nameof(pack));
            }

            return pack.Heroes.Any(h => h.Kind == HeroKind.Template);
        }

        /// <summary>
        /// Başlangıç kadrosundaki kahramanın adı. Hikâyeli satırın adı içeriktedir. Şablon satırının adı yoktur; kapıdaki
        /// şablon kahraman gibi sınıf havuzundan alınır. Başlangıç kadrosunun yaprağı olmadığından seçim seed'siz ve sabittir:
        /// şablon satırının, içerikteki şablon satırları arasında kimlik sırasıyla kaçıncı olduğu havuzdaki adı seçer.
        /// Yer tutucudur; havuzlar F4-02'de içeriğe taşınınca ad oradan gelir.
        /// </summary>
        public static string RosterName(ContentPack pack, Hero hero)
        {
            if (pack == null)
            {
                throw new ArgumentNullException(nameof(pack));
            }

            if (hero == null)
            {
                throw new ArgumentNullException(nameof(hero));
            }

            if (hero.Name != null)
            {
                return hero.Name;
            }

            var index = pack.Heroes.Where(h => h.Kind == HeroKind.Template && h.Name == null)
                .Select(h => h.Id.Value).OrderBy(id => id, StringComparer.Ordinal).ToList().IndexOf(hero.Id.Value);
            if (index < 0)
            {
                throw new ArgumentException($"{hero.Id} bu paketin kahramanı değil.", nameof(hero));
            }

            var names = Pools[hero.Class].Names;
            return names[index % names.Count];
        }

        public static TemplateHero Generate(ContentPack pack, XorShift128Plus rng)
        {
            if (pack == null)
            {
                throw new ArgumentNullException(nameof(pack));
            }

            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            var templates = pack.Heroes.Where(h => h.Kind == HeroKind.Template).ToList();
            if (templates.Count == 0)
            {
                throw new InvalidOperationException("İçerikte şablon kahraman yok (kahramanlar.csv, tür \"sablon\").");
            }

            var template = templates[rng.NextInt(templates.Count)];
            var pool = Pools[template.Class];
            var name = pool.Names[rng.NextInt(pool.Names.Count)];
            var profession = pool.Professions[rng.NextInt(pool.Professions.Count)];
            var wish = pool.Wishes[rng.NextInt(pool.Wishes.Count)];
            return new TemplateHero(template.Id, template.Class, name, profession, wish, template.Origin);
        }

        /// <summary>Bir sınıfın havuzları.</summary>
        public sealed class Pool
        {
            public Pool(IReadOnlyList<string> names, IReadOnlyList<string> professions, IReadOnlyList<string> wishes)
            {
                Names = names;
                Professions = professions;
                Wishes = wishes;
            }

            public IReadOnlyList<string> Names { get; }

            public IReadOnlyList<string> Professions { get; }

            public IReadOnlyList<string> Wishes { get; }
        }
    }
}
