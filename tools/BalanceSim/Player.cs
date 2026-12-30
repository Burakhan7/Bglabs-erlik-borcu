using ErlikBorcu.Core.Random;

namespace ErlikBorcu.BalanceSim;

/// <summary>Oyuncu profili: günde kaç kez ve ne zaman döndüğü.</summary>
public enum PlayerProfile
{
    /// <summary>Her 2 saatte, derin sefer biter bitmez döner; uyku yok. Günde 12 dönüş.</summary>
    Continuous,

    /// <summary>Günde 5 dönüş, Türkiye saatiyle 08:00-24:00 arasında; gece 8 saat yok.</summary>
    FiveADay,

    /// <summary>Günde 2 dönüş: sabah (07:00-09:00 TR) ve akşam (20:00-22:00 TR); çevrimdışı sınır devreye girer.</summary>
    TwoADay,
}

/// <summary>
/// Simülatörün kendi kararları (kanon ya da Core bunları vermez). Oyun kuralı değildir; değişirse yalnızca simülasyon
/// değişir.
/// </summary>
public static class Player
{
    public static readonly PlayerProfile[] All = { PlayerProfile.Continuous, PlayerProfile.FiveADay, PlayerProfile.TwoADay };

    public static string Name(PlayerProfile profile) => profile switch
    {
        PlayerProfile.Continuous => "continuous",
        PlayerProfile.FiveADay => "five_a_day",
        _ => "two_a_day",
    };

    public static bool TryParse(string name, out PlayerProfile profile)
    {
        foreach (var p in All)
        {
            if (Name(p) == name)
            {
                profile = p;
                return true;
            }
        }

        profile = default;
        return false;
    }

    /// <summary>Kanonun 4-6 dönüşlü oyuncusu bu profildir (gizli son 25-38 gün).</summary>
    public const PlayerProfile CanonProfile = PlayerProfile.FiveADay;

    public const int CanonMinDay = 25;
    public const int CanonMaxDay = 38;

    /// <summary>Sıradan kuyruk sayısı. Kanon: ikinci kuyruk Borç Defteri ilerlemesiyle açılır; 30 günde tek kuyruk.</summary>
    public const int OrdinaryQueues = 1;

    /// <summary>Sıradan seferin süresi: 24 saat. Oyuncu kuyruğu her dönüşte boşsa yeniden doldurur.</summary>
    public const int OrdinaryDurationMinutes = 24 * 60;

    /// <summary>Sıradan sefer katı (sırası). İki kahramanlık takım (güç ~54) Kat 2'nin zorluğunu (40) geçer.</summary>
    public const int OrdinaryLayerOrder = 2;

    /// <summary>Derin sefer katı (sırası). Tek kahraman (güç 26-30) Kat 1'in zorluğunu (25) geçer.</summary>
    public const int DeepLayerOrder = 1;

    /// <summary>Sıradan takım: içerikteki ilk iki kahraman (kimlik sırasıyla). Derin sefere hiç çıkmazlar.</summary>
    public const int OrdinaryTeamSize = 2;

    /// <summary>
    /// Kullanılabilir Yol Tütsüsü, oyun günü başına: kanonda reklam günde en fazla 3 kez izlenir. Kuyu Kandili ve Sezon
    /// Bileti'nin tütsüsü simüle edilmez.
    /// </summary>
    public const int IncensePerDay = 3;

    /// <summary>Şablon kahramanların kimliği <c>hero_1000 + gün</c>'den başlar (içerikteki kimliklerle çakışmasın).</summary>
    public const int TemplateHeroIdBase = 1000;

    /// <summary>
    /// Günün dönüş anları, oyun gününün başından (04:00 TR) dakika. Sıralı ve [0, 1440) içinde.
    /// Sapmalar o günün kapı RNG'sinden gelir (<see cref="DayRandom"/>); continuous sapmasızdır.
    /// </summary>
    public static int[] Returns(PlayerProfile profile, XorShift128Plus rng) => profile switch
    {
        PlayerProfile.Continuous => Enumerable.Range(0, 12).Select(k => k * 120).ToArray(),

        // 08:00, 12:00, 16:00, 20:00, 24:00 TR; ±30 dk (ilki yalnızca geç, sonuncusu yalnızca erken). Aralık en az 3 saat,
        // gece boşluğu en az 8 saat.
        PlayerProfile.FiveADay => new[]
        {
            240 + rng.NextInt(0, 31),
            480 + rng.NextInt(-30, 31),
            720 + rng.NextInt(-30, 31),
            960 + rng.NextInt(-30, 31),
            1200 - rng.NextInt(0, 31),
        },

        // 08:00 ve 21:00 TR, ±60 dk. Gündüz aralığı 11-15 saat, gece 9-13 saat: 12 saatlik çevrimdışı sınır gündüzü
        // neredeyse her gün keser.
        _ => new[] { 240 + rng.NextInt(-60, 61), 1020 + rng.NextInt(-60, 61) },
    };

    /// <summary>
    /// Günün kapı RNG'si: <c>H(seed, DOOR, gün)</c>. İlk çekiş o gün gelen şablon kahramanın sınıfı, sonrakiler dönüş
    /// sapmaları. Tütsü açık ya da kapalı olsun, aynı seed aynı dönüşleri verir.
    /// </summary>
    public static XorShift128Plus DayRandom(ulong seed, long day) => new(SeedHash.H(seed, SeedTag.Door, (ulong)day));
}
