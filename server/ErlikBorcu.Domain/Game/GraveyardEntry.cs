using ErlikBorcu.Core.Content;

namespace ErlikBorcu.Domain.Game;

/// <summary>
/// Mezarlıktaki bir taş: gömülen kahraman, anı bonusu, gömüldüğü kuşak. Kanon: sonraki kuşağa yarı güçle geçer (etkin
/// bonus, taşın kuşağıyla o anki kuşak arasındaki farktan hesaplanır; satır değişmez). Mezarlık hesaba bağlıdır.
/// "Adı yaz" bir taşı bir Karakız'a adar ve taşın anı bonusu söner.
/// </summary>
[RuleProtected]
public sealed class GraveyardEntry
{
    private GraveyardEntry()
    {
    }

    internal GraveyardEntry(Guid id, Guid accountId, Guid generationId, Guid heroId, int deathLayer, int memoryBonusPermille, DateTimeOffset now)
    {
        Id = id;
        AccountId = accountId;
        GenerationId = generationId;
        HeroId = heroId;
        DeathLayer = deathLayer;
        MemoryBonusPermille = memoryBonusPermille;
        BuriedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    /// <summary>Gömüldüğü kuşak.</summary>
    public Guid GenerationId { get; private set; }

    /// <summary>heroes.id; bir kahraman en fazla bir kez gömülür.</summary>
    public Guid HeroId { get; private set; }

    /// <summary>Öldüğü kat (1-9). "Adı yaz": taş, o Karakız'ın katında ya da daha derinde ölmüş bir kahramanın olmalı.</summary>
    public int DeathLayer { get; private set; }

    /// <summary>Anı bonusu, binde (yer tutucu birim; değer F4'te).</summary>
    public int MemoryBonusPermille { get; private set; }

    /// <summary>Taşın adandığı Karakız (kat kimliği); adanınca bonus söner. Bir taş yalnızca bir ada adanır.</summary>
    public string? DedicatedToMaiden { get; private set; }

    public DateTimeOffset BuriedAt { get; private set; }

    public bool IsDedicated => DedicatedToMaiden != null;

    internal void Dedicate(string maidenLayer)
    {
        if (IsDedicated)
        {
            throw new InvalidOperationException("Bu taş zaten bir ada adandı.");
        }

        DedicatedToMaiden = maidenLayer;
    }
}

/// <summary>
/// Mezarlıktaki taşın kahramanı: adı ve sınıfı (F3-02, avludaki Mezarlık). Kahraman başka bir kuşaktan olabilir; satırı
/// yalnızca okunur, açık kuşağın kadrosuna girmez.
/// </summary>
public sealed record GraveName(Guid HeroId, string Name, HeroClass Class);

/// <summary>Mezarlığın gösterilen hali: taş, kahramanın adı ve sınıfı, gömüldüğü kuşağın numarası.</summary>
public sealed record GraveStone(Guid HeroId, string Name, HeroClass Class, int Generation, int DeathLayer, DateTimeOffset BuriedAt);
