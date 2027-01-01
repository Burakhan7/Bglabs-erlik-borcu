using ErlikBorcu.Core.Lineage;

namespace ErlikBorcu.Domain.Game;

/// <summary>Kanondaki dört son. Toprağı Geri Ver soyu bitirir; ondan sonra kuşak değişimi yoktur.</summary>
public enum Ending
{
    /// <summary>Taç.</summary>
    Crown = 0,

    /// <summary>Karşı Konmak.</summary>
    Defiance = 1,

    /// <summary>Kırık Örs.</summary>
    BrokenAnvil = 2,

    /// <summary>Toprağı Geri Ver.</summary>
    ReturnTheEarth = 3,
}

/// <summary>Girişin adımları (F3-04), sırasıyla. Değerler saklanır: değiştirilmez.</summary>
public enum IntroStep
{
    /// <summary>Babanın ölümü: gece yarısı, örsün başında.</summary>
    Death = 0,

    /// <summary>Crow kuyunun ağzında ilk kez konuşur, Er'e adını verir ve defterin Paid sütununu gösterir.</summary>
    Name = 1,

    /// <summary>Kapı çalınır: hikâyeli kahraman dileğiyle gelir.</summary>
    FirstHero = 2,

    /// <summary>Öğretici sefer: kahraman kuyudan iner, ilk kormosu yener, bir eşyayla döner.</summary>
    TutorialExpedition = 3,

    /// <summary>Eşya Black Anvil'de eritilir; defterin ilk sayfası yazılır.</summary>
    FirstMelt = 4,

    /// <summary>Giriş bitti.</summary>
    Done = 5,
}

/// <summary>Girişin sürümü. Yalnızca ilk kuşak açık; sonraki kuşakların kısa girişi F6'da eklenir.</summary>
public enum IntroVariant
{
    FirstGeneration = 0,
}

/// <summary>
/// Bir kuşak: bir Erlik'in hayatı. Kuşağa bağlı her satır (karalik, kahramanlar, eşyalar, seçimler, istatistik) hem
/// hesaba hem bu satıra bağlıdır; veritabanı ikisinin aynı hesaba ait olmasını bileşik yabancı anahtarla zorlar.
/// Hesabın aynı anda tek açık kuşağı vardır (<see cref="EndedAt"/> boş olan).
/// <para>Kuşak Değişimi tek transaction'dır (F6-01): bu satır kapanır (son, mektup, Yadigâr), yeni kuşak satırı, yeni
/// karalik satırı ve Yadigâr'ın yeni kuşağa taşınması aynı SaveChanges'te yazılır.</para>
/// </summary>
public sealed class Generation
{
    private Generation()
    {
        HeirName = "";
    }

    /// <param name="startingBlackening">Kanon: ilk kuşak 20, sonrakiler mektuba göre 30 ya da 10.</param>
    internal Generation(Guid id, Guid accountId, int number, string heirName, int startingBlackening, DateTimeOffset startedAt)
    {
        if (number < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(number), "Kuşak numarası 1'den başlar.");
        }

        Id = id;
        AccountId = accountId;
        Number = number;
        HeirName = heirName;
        StartingBlackening = startingBlackening;
        StartedAt = startedAt;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    /// <summary>Kuşak numarası; ilk kuşak 1.</summary>
    public int Number { get; private set; }

    /// <summary>Mirasçının adı (oyuncu verir).</summary>
    public string HeirName { get; private set; }

    /// <summary>Başlangıç Karalığı. Karalık sayısı olduğu için internal; istemciye gitmez.</summary>
    internal int StartingBlackening { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    /// <summary>Seçilen son; kuşak sürerken boş.</summary>
    public Ending? Ending { get; private set; }

    /// <summary>Bu kuşağın mirasçıya bıraktığı mektup; Toprağı Geri Ver'de ve kuşak sürerken boş.</summary>
    public HeirLetter? LetterLeft { get; private set; }

    /// <summary>Bu kuşağın mirasçıya bıraktığı Yadigâr (items.id); eşya o anda yeni kuşağa taşınır.</summary>
    public Guid? HeirloomItemId { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>Yeniden İniş sayısı (iniş_no): ilk iniş 0, her Yeniden İniş +1. descent_seed = H(gen, DESCENT, iniş_no).</summary>
    public int DescentNumber { get; private set; }

    /// <summary>Bu kuşakta başlatılan sıradan sefer sayısı; bir sonraki seferin sefer_id'si.</summary>
    public long ExpeditionsStarted { get; private set; }

    /// <summary>Kor: Kara Örs'ün yakıtı. Kuşağa aittir (kanon: kuşak değişiminde geçmez).</summary>
    [RuleProtected]
    public long Embers { get; private set; }

    /// <summary>Can özü. Kanonda kuşak değişimindeki yeri yazılı değil; kuşağa bağlı tutulur (PR kararı).</summary>
    [RuleProtected]
    public long SoulEssence { get; private set; }

    /// <summary>Ak Kam (Ysolde) bu kuşakta Ata Yurdu'na geldi mi (Kat 4'ten sonra).</summary>
    [RuleProtected]
    public bool YsoldeArrived { get; private set; }

    /// <summary>Ak Kam güveni, 0-5, kuşak başına (Core: YsoldeTrust).</summary>
    [RuleProtected]
    public int YsoldeTrust { get; private set; }

    /// <summary>Bu kuşakta sayılan soru cevapları (en fazla 2).</summary>
    [RuleProtected]
    public int YsoldeAnswers { get; private set; }

    [RuleProtected]
    public bool YsoldeFloor7Decided { get; private set; }

    /// <summary>Ysolde geldikten sonraki gömme sayısı (her 5'te +1 güven).</summary>
    [RuleProtected]
    public int YsoldeBurialsSinceArrival { get; private set; }

    public bool IsOpen => EndedAt == null;

    /// <summary>Bu kuşakta başlatılan derin sefer sayısı; bir sonrakinin derin_sefer_id'si (inişler arasında sıfırlanmaz).</summary>
    public long DeepExpeditionsStarted { get; private set; }

    /// <summary>
    /// Örs ısısı: önceki inişlerde inilen en derin kat (0-9). Kalıcı kor çarpanıdır (Core: EmberGain). Yeniden İniş
    /// (F4-09) yazar; o gelene kadar 0.
    /// </summary>
    public int AnvilHeatLayers { get; private set; }

    /// <summary>
    /// Girişin adımı (F3-04, Night of Inheritance): death → name → first_hero → tutorial_expedition → first_melt → done.
    /// Adım atlanmaz, geri alınmaz; yalnızca <see cref="Rules.IntroRules"/> yazar (satın alma girişi geçiremez). F3-04'ten
    /// önce açılmış kuşaklar migration'la done'dır.
    /// </summary>
    [RuleProtected]
    public IntroStep IntroStep { get; private set; }

    /// <summary>Girişin sürümü: ilk kuşak tam giriş; sonraki kuşakların kısa girişi F6'da açılır.</summary>
    public IntroVariant IntroVariant { get; private set; }

    /// <summary>Girişte kapıdan gelen hikâyeli kahraman (kadrodaki kimliği); first_hero adımı kabul edilince yazılır.</summary>
    [RuleProtected]
    public Guid? IntroHeroId { get; private set; }

    /// <summary>Öğretici seferin başladığı an (sunucu saati); sefer bir kez başlar.</summary>
    [RuleProtected]
    public DateTimeOffset? TutorialStartedAt { get; private set; }

    /// <summary>Girişin bittiği an (ilk eritme); migration'la done olan kuşaklarda boş.</summary>
    [RuleProtected]
    public DateTimeOffset? IntroCompletedAt { get; private set; }

    /// <summary>
    /// Giriş bittiğinde sayılmış Ata Yurdu dönüşü (<see cref="LodgeState.Returns"/>). Girişten sonraki ilk dönüş bununla
    /// bulunur: temel kadro o dönüşte kapıya gelir ve o dönüş de hikâye anıdır (satış yok). Migration'la done olanlarda boş.
    /// </summary>
    [RuleProtected]
    public long? IntroReturnsAtDone { get; private set; }

    /// <summary>Girişin bütün alanları birlikte yazılır (yalnızca <see cref="Rules.IntroRules"/>).</summary>
    [RuleProtected]
    internal void SetIntro(IntroStep step, IntroVariant variant, Guid? hero, DateTimeOffset? tutorialStartedAt, DateTimeOffset? completedAt,
        long? returnsAtDone)
    {
        IntroStep = step;
        IntroVariant = variant;
        IntroHeroId = hero;
        TutorialStartedAt = tutorialStartedAt;
        IntroCompletedAt = completedAt;
        IntroReturnsAtDone = returnsAtDone;
    }

    /// <summary>Yeni seferin kimliği (sefer_id); sayaç bir artar.</summary>
    internal long NextExpeditionNumber() => checked(ExpeditionsStarted++);

    /// <summary>Yeni derin seferin kimliği (derin_sefer_id); sayaç bir artar.</summary>
    internal long NextDeepNumber() => checked(DeepExpeditionsStarted++);

    [RuleProtected]
    internal void SetEmbers(long value) => Embers = value;

    [RuleProtected]
    internal void SetSoulEssence(long value) => SoulEssence = value;

    [RuleProtected]
    internal void SetYsolde(bool arrived, int trust, int answers, bool floor7Decided, int burials)
    {
        YsoldeArrived = arrived;
        YsoldeTrust = trust;
        YsoldeAnswers = answers;
        YsoldeFloor7Decided = floor7Decided;
        YsoldeBurialsSinceArrival = burials;
    }

    /// <summary>Kuşağı kapatır (Kuşak Değişimi ya da Toprağı Geri Ver). Kuralları F6-01'de.</summary>
    internal void Close(Ending ending, HeirLetter? letter, Guid? heirloomItemId, DateTimeOffset now)
    {
        if (!IsOpen)
        {
            throw new InvalidOperationException($"{Number}. kuşak zaten kapalı.");
        }

        Ending = ending;
        LetterLeft = letter;
        HeirloomItemId = heirloomItemId;
        EndedAt = now;
    }
}

/// <summary>
/// Kuşağın istatistikleri: eski Erlik boss'unun mekanik ve satır seçimi bunlardan yapılır (F6-03). Sayaçlar oyun
/// kuralı sınıflarından artar.
/// </summary>
public sealed class GenerationStats
{
    private GenerationStats()
    {
    }

    internal GenerationStats(Guid generationId, Guid accountId)
    {
        GenerationId = generationId;
        AccountId = accountId;
    }

    public Guid GenerationId { get; private set; }

    public Guid AccountId { get; private set; }

    public long TotalRerolls { get; private set; }

    public int HeroesMelted { get; private set; }

    public int HeroesBuried { get; private set; }

    /// <summary>Derin seferden önce kahramana söylenen yalanlar.</summary>
    public int Lies { get; private set; }

    /// <summary>Kabul edilen pazarlıklar (Kat 6).</summary>
    public int Bargains { get; private set; }

    internal void AddRerolls(long count) => TotalRerolls = checked(TotalRerolls + count);

    internal void AddMelted() => HeroesMelted = checked(HeroesMelted + 1);

    internal void AddBuried() => HeroesBuried = checked(HeroesBuried + 1);

    internal void AddLie() => Lies = checked(Lies + 1);

    internal void AddBargain() => Bargains = checked(Bargains + 1);
}
