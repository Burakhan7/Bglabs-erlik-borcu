using ErlikBorcu.Core.Content;

namespace ErlikBorcu.Domain.Game;

/// <summary>Kahramanın durumu (kanon: yaşıyor, yaralı, gömüldü, eritildi; F2-08: kapıdaki kahramana yer açmak için ayrıldı).</summary>
public enum HeroStatus
{
    Alive = 0,

    /// <summary>Sıradan yenilgiden döndü; bir sonraki seferinde %20 zayıf savaşır, beklemez.</summary>
    Wounded = 1,

    Buried = 2,

    Melted = 3,

    /// <summary>Derin seferde öldü; göm ya da erit kararı bekliyor (Core: PendingDeathDecision). Hiçbir sefere konamaz.</summary>
    Fallen = 4,

    /// <summary>
    /// Kapıdaki şablon kahramana yer açmak için kadrodan çıkarıldı (F2-08, <c>/door/replace</c>). Ölüm değildir: Karalık
    /// olayı yok, mezarlığa taş yok, gömme ya da eritme sayılmaz.
    /// </summary>
    Departed = 5,
}

/// <summary>
/// Kuşağın kadrosundaki bir kahraman. Kanon: kuşak değişiminde hikâyeli kahramanların yerine çocukları gelir ve güven
/// sıfırdan başlar; kahraman bu yüzden kuşağa bağlıdır.
/// </summary>
public sealed class Hero
{
    private Hero()
    {
        ContentId = "";
        Name = "";
    }

    public Hero(Guid id, Guid accountId, Guid generationId, string contentId, string name, HeroClass heroClass, bool isStory, DateTimeOffset now)
    {
        Id = id;
        AccountId = accountId;
        GenerationId = generationId;
        ContentId = contentId;
        Name = name;
        Class = heroClass;
        IsStory = isStory;
        CreatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid GenerationId { get; private set; }

    /// <summary>İçerikteki kahraman ya da şablon kimliği (hero_0001…).</summary>
    public string ContentId { get; private set; }

    public string Name { get; private set; }

    public HeroClass Class { get; private set; }

    /// <summary>Hikâyeli (elle yazılmış) mı, şablon mu.</summary>
    public bool IsStory { get; private set; }

    /// <summary>Güven 0-5 (Core: HeroTrust).</summary>
    [RuleProtected]
    public int Trust { get; private set; }

    /// <summary>Gömme ve eritme mezarlığı ve Karalığı değiştirdiği için korunur; yaralanma da kural sonucudur.</summary>
    [RuleProtected]
    public HeroStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsGone => Status is HeroStatus.Buried or HeroStatus.Melted or HeroStatus.Departed;

    /// <summary>Kadroda sayılır (kanon: yaralılar sayılır; ölen, gömülen, eritilen sayılmaz).</summary>
    public bool InRoster => Status is HeroStatus.Alive or HeroStatus.Wounded;

    public bool AwaitsDeathDecision => Status == HeroStatus.Fallen;

    /// <summary>Derin seferde öldüğü kat (göm kararında taşa yazılır); ölmediyse null.</summary>
    public string? FallenLayerId { get; private set; }

    [RuleProtected]
    internal void SetTrust(int value) => Trust = value;

    [RuleProtected]
    internal void SetStatus(HeroStatus status) => Status = status;

    internal void SetFallenLayer(string layerId) => FallenLayerId = layerId;
}
