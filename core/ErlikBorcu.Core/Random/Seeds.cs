using System;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("ErlikBorcu.Domain")]
[assembly: InternalsVisibleTo("ErlikBorcu.Core.Tests")]

namespace ErlikBorcu.Core.Random
{
    // Seed ağacı (Teknik Mimari). Her tür yalnızca ağaçtaki çocuklarını türetir; yanlış dalda türetme derlenmez.
    //
    // kol_seed (kök, yalnızca sunucuda)
    // ├─ gen     = H(kol, GEN, kuşak_no)
    // │  ├─ descent = H(gen, DESCENT, iniş_no)
    // │  │  ├─ sefer = H(descent, SEFER, sefer_id)
    // │  │  │  └─ dakika = H(sefer, MINUTE, dakika_no)
    // │  │  ├─ deep  = H(descent, DEEP, derin_sefer_id)
    // │  │  │  ├─ ölüm zarı = H(deep, DEATH, 0)
    // │  │  │  ├─ kurban    = H(deep, VICTIM, 0)
    // │  │  │  └─ loot      = H(deep, MINUTE, dakika_no)
    // │  │  ├─ boss  = H(descent, BOSS, kat_no, oturum_no)          istemciye verilir (savaşın tek RNG akışı)
    // │  │  └─ boss_loot = H(descent, BOSS_LOOT, kat_no, oturum_no) yalnızca sunucu (zafer ganimeti, F2-06)
    // │  ├─ bark    = H(gen, BARK, gün_no)                          istemciye verilir (/sync bark_seed, F3-03)
    // │  │  └─ seçim = H(bark, PICK, tetikleyici_hash, tetiklenme_no) replik seçimi (BarkEngine)
    // │  └─ intro   = H(gen, INTRO)                                 yalnızca sunucu (giriş öğretici seferi, F3-04)
    // ├─ reroll  = H(kol, REROLL, item_id, reroll_sayısı)
    // └─ door    = H(kol, DOOR, gün_no)                             günlük şablon kahraman (F2-08)
    //    └─ roster = H(door, ROSTER, dönüş_no)                     kadro alt sınırı kahramanı (F2-08)
    //
    // season_seed (sunucu sabiti, sezon başına)
    // ├─ raid = H(season, RAID, hafta_no, ocak_id)
    // └─ pvp  = H(season, PVP, maç_id)

    /// <summary>
    /// Hesabın kök seed'i (kol_seed). <b>Yalnızca sunucu:</b> hesap açılınca sunucuda CSPRNG ile üretilir ve
    /// istemciye asla gönderilmez; istemci kökü bilseydi bütün loot'u ve reroll'ları önceden görebilirdi.
    /// Kurucusu ve değeri <c>internal</c>'dır: yalnızca sunucudaki ErlikBorcu.Domain (<c>RootSeeds</c>) oluşturup
    /// okuyabilir, Unity tarafı oluşturamaz. Sınıf olduğu için <c>default</c> ile sıfır değerli bir kök de oluşmaz.
    /// </summary>
    public sealed class KolSeed : IEquatable<KolSeed>
    {
        internal KolSeed(ulong value)
        {
            Value = value;
        }

        /// <summary>Saklamak için ham değer; yalnızca sunucu okuyabilir.</summary>
        internal ulong Value { get; }

        /// <param name="kusakNo">Kuşağın sırası.</param>
        public GenSeed Gen(ulong kusakNo) => new GenSeed(SeedHash.H(Value, SeedTag.Gen, kusakNo));

        /// <param name="itemId">Eşya örneğinin kimliği.</param>
        /// <param name="rerollCount">Bu eşyaya şimdiye kadar yapılmış reroll sayısı.</param>
        public RerollSeed Reroll(ulong itemId, ulong rerollCount) =>
            new RerollSeed(SeedHash.H(Value, SeedTag.Reroll, itemId, rerollCount));

        /// <param name="gunNo">Oyun günü.</param>
        public DoorSeed Door(ulong gunNo) => new DoorSeed(SeedHash.H(Value, SeedTag.Door, gunNo));

        public bool Equals(KolSeed? other) => other is not null && Value == other.Value;

        public override bool Equals(object? obj) => obj is KolSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        /// <summary>Değeri yazmaz: kök seed loglara düşmemeli.</summary>
        public override string ToString() => "KolSeed(gizli)";
    }

    /// <summary>
    /// Sezonun kök seed'i (season_seed). <b>Yalnızca sunucu:</b> sezon başına sunucu sabitidir, oyuncudan bağımsızdır.
    /// Kurucusu ve değeri <c>internal</c>'dır; yalnızca ErlikBorcu.Domain oluşturabilir.
    /// </summary>
    public sealed class SeasonSeed : IEquatable<SeasonSeed>
    {
        internal SeasonSeed(ulong value)
        {
            Value = value;
        }

        /// <summary>Saklamak için ham değer; yalnızca sunucu okuyabilir.</summary>
        internal ulong Value { get; }

        public RaidSeed Raid(ulong haftaNo, ulong ocakId) => new RaidSeed(SeedHash.H(Value, SeedTag.Raid, haftaNo, ocakId));

        public PvpSeed Pvp(ulong macId) => new PvpSeed(SeedHash.H(Value, SeedTag.Pvp, macId));

        public bool Equals(SeasonSeed? other) => other is not null && Value == other.Value;

        public override bool Equals(object? obj) => obj is SeasonSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        /// <summary>Değeri yazmaz: kök seed loglara düşmemeli.</summary>
        public override string ToString() => "SeasonSeed(gizli)";
    }

    /// <summary>Bir kuşağın seed'i (gen_seed).</summary>
    public readonly struct GenSeed : IEquatable<GenSeed>
    {
        public GenSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        /// <param name="inisNo">0 = ilk iniş; her Yeniden İniş +1.</param>
        public DescentSeed Descent(ulong inisNo) => new DescentSeed(SeedHash.H(Value, SeedTag.Descent, inisNo));

        /// <param name="gunNo">Oyun günü; replik seçimi için.</param>
        public BarkSeed Bark(ulong gunNo) => new BarkSeed(SeedHash.H(Value, SeedTag.Bark, gunNo));

        /// <summary>Kuşağın girişi (Night of Inheritance): öğretici seferin tek RNG akışı. Kuşak başına bir giriş vardır.</summary>
        public IntroSeed Intro() => new IntroSeed(SeedHash.H(Value, SeedTag.Intro));

        public bool Equals(GenSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is GenSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"GenSeed({Value:X16})";

        public static bool operator ==(GenSeed left, GenSeed right) => left.Equals(right);

        public static bool operator !=(GenSeed left, GenSeed right) => !left.Equals(right);
    }

    /// <summary>Bir inişin seed'i (descent_seed).</summary>
    public readonly struct DescentSeed : IEquatable<DescentSeed>
    {
        public DescentSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        public SeferSeed Sefer(ulong seferId) => new SeferSeed(SeedHash.H(Value, SeedTag.Sefer, seferId));

        public DeepSeed Deep(ulong derinSeferId) => new DeepSeed(SeedHash.H(Value, SeedTag.Deep, derinSeferId));

        public BossSeed Boss(ulong katNo, ulong oturumNo) => new BossSeed(SeedHash.H(Value, SeedTag.Boss, katNo, oturumNo));

        /// <summary>
        /// Aynı oturumun ganimet yaprağı, boss_seed'in kardeşi (çocuğu değil): istemci boss_seed'i bilir ama bundan
        /// ganimeti öngöremez; girdi kaydını değiştirerek ganimeti de etkileyemez.
        /// </summary>
        public BossLootSeed BossLoot(ulong katNo, ulong oturumNo) => new BossLootSeed(SeedHash.H(Value, SeedTag.BossLoot, katNo, oturumNo));

        public bool Equals(DescentSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is DescentSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"DescentSeed({Value:X16})";

        public static bool operator ==(DescentSeed left, DescentSeed right) => left.Equals(right);

        public static bool operator !=(DescentSeed left, DescentSeed right) => !left.Equals(right);
    }

    /// <summary>Bir seferin seed'i (sefer_seed). Rastgelelik dakikalardan gelir.</summary>
    public readonly struct SeferSeed : IEquatable<SeferSeed>
    {
        public SeferSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        /// <summary>Dakikanın seed'i: öldürme, loot, eşya üretimi.</summary>
        public MinuteSeed Minute(ulong dakikaNo) => new MinuteSeed(SeedHash.H(Value, SeedTag.Minute, dakikaNo));

        public bool Equals(SeferSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is SeferSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"SeferSeed({Value:X16})";

        public static bool operator ==(SeferSeed left, SeferSeed right) => left.Equals(right);

        public static bool operator !=(SeferSeed left, SeferSeed right) => !left.Equals(right);
    }

    /// <summary>Bir derin seferin seed'i (deep_seed).</summary>
    public readonly struct DeepSeed : IEquatable<DeepSeed>
    {
        public DeepSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        /// <summary>Derin seferde dakikanın loot seed'i.</summary>
        public MinuteSeed Minute(ulong dakikaNo) => new MinuteSeed(SeedHash.H(Value, SeedTag.Minute, dakikaNo));

        /// <summary>Ölüm zarı: H(deep, DEATH, 0).</summary>
        public XorShift128Plus CreateDeathRandom() => new XorShift128Plus(SeedHash.H(Value, SeedTag.Death, 0));

        /// <summary>Takımdan kimin öleceği: H(deep, VICTIM, 0).</summary>
        public XorShift128Plus CreateVictimRandom() => new XorShift128Plus(SeedHash.H(Value, SeedTag.Victim, 0));

        public bool Equals(DeepSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is DeepSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"DeepSeed({Value:X16})";

        public static bool operator ==(DeepSeed left, DeepSeed right) => left.Equals(right);

        public static bool operator !=(DeepSeed left, DeepSeed right) => !left.Equals(right);
    }

    /// <summary>Bir dakikanın seed'i (sefer ya da derin sefer içinde).</summary>
    public readonly struct MinuteSeed : IEquatable<MinuteSeed>
    {
        public MinuteSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(MinuteSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is MinuteSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"MinuteSeed({Value:X16})";

        public static bool operator ==(MinuteSeed left, MinuteSeed right) => left.Equals(right);

        public static bool operator !=(MinuteSeed left, MinuteSeed right) => !left.Equals(right);
    }

    /// <summary>Bir boss oturumunun seed'i (boss_seed). Sunucu oturum açarken istemciye verebilir.</summary>
    public readonly struct BossSeed : IEquatable<BossSeed>
    {
        public BossSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(BossSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is BossSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"BossSeed({Value:X16})";

        public static bool operator ==(BossSeed left, BossSeed right) => left.Equals(right);

        public static bool operator !=(BossSeed left, BossSeed right) => !left.Equals(right);
    }

    /// <summary>Bir boss oturumunun zafer ganimeti seed'i (boss_loot_seed). <b>Yalnızca sunucu.</b></summary>
    public readonly struct BossLootSeed : IEquatable<BossLootSeed>
    {
        public BossLootSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(BossLootSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is BossLootSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"BossLootSeed({Value:X16})";

        public static bool operator ==(BossLootSeed left, BossLootSeed right) => left.Equals(right);

        public static bool operator !=(BossLootSeed left, BossLootSeed right) => !left.Equals(right);
    }

    /// <summary>Bir günün replik seçimi seed'i (bark_seed).</summary>
    public readonly struct BarkSeed : IEquatable<BarkSeed>
    {
        public BarkSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(BarkSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is BarkSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"BarkSeed({Value:X16})";

        public static bool operator ==(BarkSeed left, BarkSeed right) => left.Equals(right);

        public static bool operator !=(BarkSeed left, BarkSeed right) => !left.Equals(right);
    }

    /// <summary>
    /// Kuşağın girişinin seed'i (intro_seed, F3-04): öğretici seferin savaşı ve garanti Common eşyası bununla çekilir.
    /// Yalnızca sunucu kullanır; istemciye gitmez.
    /// </summary>
    public readonly struct IntroSeed : IEquatable<IntroSeed>
    {
        public IntroSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(IntroSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is IntroSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"IntroSeed({Value:X16})";

        public static bool operator ==(IntroSeed left, IntroSeed right) => left.Equals(right);

        public static bool operator !=(IntroSeed left, IntroSeed right) => !left.Equals(right);
    }

    /// <summary>
    /// Bir eşyanın bir reroll'unun seed'i (reroll_seed). Kökün altındadır: aynı eşyaya aynı sırada yapılan
    /// reroll her zaman aynı sonucu verir; uygulamayı kapatıp açmak sonucu değiştirmez.
    /// </summary>
    public readonly struct RerollSeed : IEquatable<RerollSeed>
    {
        public RerollSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(RerollSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is RerollSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"RerollSeed({Value:X16})";

        public static bool operator ==(RerollSeed left, RerollSeed right) => left.Equals(right);

        public static bool operator !=(RerollSeed left, RerollSeed right) => !left.Equals(right);
    }

    /// <summary>
    /// Günlük kapı seed'i (door_seed). Kendisi o günün şablon kahramanını verir (<see cref="CreateRandom"/>). Kadro alt
    /// sınırı kahramanları dönüş numarasıyla ayrışan çocuk yapraktan gelir (<see cref="Roster"/>).
    /// </summary>
    public readonly struct DoorSeed : IEquatable<DoorSeed>
    {
        public DoorSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        /// <summary>O günün kapıya gelen şablon kahramanı.</summary>
        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        /// <summary>Kadro alt sınırı kahramanı: o günün <paramref name="donusNo"/>'lu Ata Yurdu dönüşünde gelen (F2-08).</summary>
        public RosterSeed Roster(ulong donusNo) => new RosterSeed(SeedHash.H(Value, SeedTag.Roster, donusNo));

        public bool Equals(DoorSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is DoorSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"DoorSeed({Value:X16})";

        public static bool operator ==(DoorSeed left, DoorSeed right) => left.Equals(right);

        public static bool operator !=(DoorSeed left, DoorSeed right) => !left.Equals(right);
    }

    /// <summary>Kadro alt sınırı kahramanının seed'i (roster_seed): door_seed → ROSTER → dönüş_no.</summary>
    public readonly struct RosterSeed : IEquatable<RosterSeed>
    {
        public RosterSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(RosterSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is RosterSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"RosterSeed({Value:X16})";

        public static bool operator ==(RosterSeed left, RosterSeed right) => left.Equals(right);

        public static bool operator !=(RosterSeed left, RosterSeed right) => !left.Equals(right);
    }

    /// <summary>Bir ocağın haftalık raid seed'i (raid_seed).</summary>
    public readonly struct RaidSeed : IEquatable<RaidSeed>
    {
        public RaidSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(RaidSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is RaidSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"RaidSeed({Value:X16})";

        public static bool operator ==(RaidSeed left, RaidSeed right) => left.Equals(right);

        public static bool operator !=(RaidSeed left, RaidSeed right) => !left.Equals(right);
    }

    /// <summary>Bir PvP maçının seed'i (pvp_seed).</summary>
    public readonly struct PvpSeed : IEquatable<PvpSeed>
    {
        public PvpSeed(ulong value)
        {
            Value = value;
        }

        public ulong Value { get; }

        public XorShift128Plus CreateRandom() => new XorShift128Plus(Value);

        public bool Equals(PvpSeed other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is PvpSeed other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => $"PvpSeed({Value:X16})";

        public static bool operator ==(PvpSeed left, PvpSeed right) => left.Equals(right);

        public static bool operator !=(PvpSeed left, PvpSeed right) => !left.Equals(right);
    }
}
