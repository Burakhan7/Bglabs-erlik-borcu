using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Lodge;

namespace ErlikBorcu.Domain.Game;

/// <summary>Kapıya gelen şablon kahramanın nedeni.</summary>
public enum DoorHeroKind
{
    /// <summary>Her gün 04:00 TR'de gelen (kanon: günlük şablon kahraman).</summary>
    Daily = 0,

    /// <summary>Kadro temel sayının altındayken bir Ata Yurdu dönüşünde gelen (kanon: kadro alt sınırı).</summary>
    Floor = 1,

    /// <summary>Girişte kapıyı çalan hikâyeli kahraman (F3-04); kuşak başına bir kez, first_hero adımında.</summary>
    Intro = 2,
}

public enum DoorHeroStatus
{
    /// <summary>Kapıda bekliyor.</summary>
    Waiting = 0,

    /// <summary>Konağa alındı (boş yuvaya ya da kadrodan birinin yerine).</summary>
    Accepted = 1,

    /// <summary>Oyuncu geri çevirdi.</summary>
    Declined = 2,

    /// <summary>Günlük kahraman: yeni gün geldi, kapıdaki yerini yeni günün kahramanı aldı.</summary>
    Superseded = 3,
}

/// <summary>
/// Kapıdaki şablon kahraman. Kadroda değildir (heroes'a alınana kadar); kabul edilince aynı ad ve sınıfla bir
/// <see cref="Hero"/> olur. Ad, meslek ve dilek Core'un <see cref="TemplateHeroes"/>'ıyla seed'den üretilir; satır
/// üretilen değerleri saklar, böylece havuzlar sonradan değişse de kapıdaki kahraman değişmez.
/// </summary>
public sealed class DoorHero
{
    private DoorHero()
    {
        TemplateId = "";
        Name = "";
        Profession = "";
        Wish = "";
        Origin = "";
    }

    internal DoorHero(Guid accountId, Guid generationId, DoorHeroKind kind, long gameDay, long? returnNumber, int number,
        TemplateHero hero, DateTimeOffset now, int returnOrder = 0)
    {
        Id = Guid.NewGuid();
        AccountId = accountId;
        GenerationId = generationId;
        Kind = kind;
        GameDay = gameDay;
        ReturnNumber = returnNumber;
        ReturnOrder = returnOrder;
        Number = number;
        TemplateId = hero.Template.Value;
        Class = hero.Class;
        Name = hero.Name;
        Profession = hero.Profession;
        Wish = hero.Wish;
        Origin = hero.Origin;
        ArrivedAt = now;
    }

    /// <summary>Opak kimlik (istemci bununla kabul eder); seed'den türemez.</summary>
    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid GenerationId { get; private set; }

    public DoorHeroKind Kind { get; private set; }

    /// <summary>Geldiği oyun günü (günlük kahramanın seed'i: kol.Door(gün)).</summary>
    public long GameDay { get; private set; }

    /// <summary>Alt sınır kahramanının geldiği dönüşün numarası (seed: kol.Door(gün).Roster(dönüş)); günlükte null.</summary>
    public long? ReturnNumber { get; private set; }

    /// <summary>
    /// Alt sınır kahramanının o dönüşteki sırası (0'dan). Dönüş başına bir kahraman gelir (0); girişten sonraki ilk dönüşte
    /// temel kadronun kalanı birden gelir (0, 1, 2…; F3-04).
    /// </summary>
    public int ReturnOrder { get; private set; }

    /// <summary>Hesabın kapı sırası; kabul edilen kahramanın içerik kimliği buradan gelir (<see cref="ContentId"/>).</summary>
    public int Number { get; private set; }

    public string TemplateId { get; private set; }

    public HeroClass Class { get; private set; }

    public string Name { get; private set; }

    public string Profession { get; private set; }

    public string Wish { get; private set; }

    public string Origin { get; private set; }

    public DoorHeroStatus Status { get; private set; }

    public DateTimeOffset ArrivedAt { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    /// <summary>Kabul edilince olduğu kahraman.</summary>
    public Guid? HeroId { get; private set; }

    /// <summary>Kadrodan birinin yerine alındıysa, giden kahraman.</summary>
    public Guid? ReplacedHeroId { get; private set; }

    public bool IsWaiting => Status == DoorHeroStatus.Waiting;

    /// <summary>
    /// Kadrodaki kimliği: Core kahramanı içerik kimliğiyle tanır ve bir takımda aynı kimlik iki kez olamaz; aynı
    /// şablondan gelen kahramanlar bu yüzden kapı sırasıyla ayrışır (hero_0003_004). Girişin hikâyeli kahramanı tektir,
    /// içerikteki kimliğiyle gelir (hero_0001).
    /// </summary>
    public string ContentId => Kind == DoorHeroKind.Intro ? TemplateId : $"{TemplateId}_{Number:D3}";

    internal void Accept(Guid heroId, Guid? replaced, DateTimeOffset now)
    {
        Resolve(DoorHeroStatus.Accepted, now);
        HeroId = heroId;
        ReplacedHeroId = replaced;
    }

    internal void Decline(DateTimeOffset now) => Resolve(DoorHeroStatus.Declined, now);

    internal void Supersede(DateTimeOffset now) => Resolve(DoorHeroStatus.Superseded, now);

    private void Resolve(DoorHeroStatus status, DateTimeOffset now)
    {
        if (!IsWaiting)
        {
            throw new InvalidOperationException($"Kapıdaki kahraman artık beklemiyor ({Status}).");
        }

        Status = status;
        ResolvedAt = now;
    }
}

/// <summary>
/// Hesabın kapı ve gün durumu: son işlenen oyun günü (tembel hesap bunu bugüne kadar işler), Ata Yurdu dönüş sayacı
/// (alt sınır kahramanının seed'i) ve kapı sırası.
/// </summary>
public sealed class LodgeState
{
    private LodgeState()
    {
    }

    public LodgeState(Guid accountId)
    {
        AccountId = accountId;
    }

    public Guid AccountId { get; private set; }

    /// <summary>İşlenmiş son oyun günü (<see cref="Core.Expeditions.DailyBudget.GameDay"/>); hiç işlenmediyse null.</summary>
    public long? LastProcessedGameDay { get; private set; }

    /// <summary>Toplanan dönüş sayısı (sıradan ve derin).</summary>
    public long Returns { get; private set; }

    /// <summary>Kapıya gelen kahraman sayısı (bir sonrakinin sırası).</summary>
    public int DoorHeroes { get; private set; }

    internal void Processed(long gameDay) => LastProcessedGameDay = gameDay;

    internal long NextReturn() => Returns = checked(Returns + 1);

    internal int NextDoorHero() => DoorHeroes = checked(DoorHeroes + 1);
}

/// <summary>
/// Oyun gününe bağlı günlük sayaçlar: (hesap, oyun günü) başına bir satır. Gün tek tanımdır (Core:
/// <see cref="Core.Expeditions.DailyBudget.GameDay"/>, 04:00 TR); yeni gün yeni satırdır, sıfırlama budur. Reklam ve Kandil
/// tütsüsü F8'de bağlanır; artıran uç henüz yok, sınırlar Core'un <see cref="DailyLimits"/>'indedir.
/// </summary>
public sealed class DailyCounters
{
    private DailyCounters()
    {
    }

    public DailyCounters(Guid accountId, long gameDay)
    {
        AccountId = accountId;
        GameDay = gameDay;
    }

    public Guid AccountId { get; private set; }

    public long GameDay { get; private set; }

    /// <summary>O gün kapıya gelen günlük şablon kahraman (0 ya da 1).</summary>
    public int DailyHero { get; private set; }

    /// <summary>O gün izlenen reklam (F8; en fazla <see cref="DailyLimits.Ads"/>).</summary>
    public int Ads { get; private set; }

    /// <summary>O gün alınan Kuyu Kandili tütsüsü (F8; en fazla <see cref="DailyLimits.LampIncense"/>).</summary>
    public int LampIncense { get; private set; }

    public int AdsLeft => Math.Max(0, DailyLimits.Ads - Ads);

    public int LampIncenseLeft => Math.Max(0, DailyLimits.LampIncense - LampIncense);

    internal void RecordDailyHero()
    {
        if (DailyHero >= DailyLimits.DailyHero)
        {
            throw new InvalidOperationException("Bugünün şablon kahramanı zaten geldi.");
        }

        DailyHero++;
    }

    /// <summary>F8 reklam ödülü buradan sayılır; sınır doluysa false.</summary>
    public bool TryRecordAd()
    {
        if (Ads >= DailyLimits.Ads)
        {
            return false;
        }

        Ads++;
        return true;
    }

    /// <summary>F8 Kandil'in günlük tütsüsü buradan sayılır; alındıysa false.</summary>
    public bool TryRecordLampIncense()
    {
        if (LampIncense >= DailyLimits.LampIncense)
        {
            return false;
        }

        LampIncense++;
        return true;
    }
}
