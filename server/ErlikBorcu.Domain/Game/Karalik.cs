using ErlikBorcu.Core.Lineage;

namespace ErlikBorcu.Domain.Game;

/// <summary>
/// Kuşağın Karalığı. Kanon: sayı istemciye asla gönderilmez; yalnızca kademe sonucu (hitap, ayna) gider, final
/// ekranında sayı bir kez gönderilir (F2-07). Sayı bu yüzden internal'dır: Api ve Application derlenirken göremez.
/// Değeri yalnızca <see cref="Rules.KaralikRules"/> yazar, Core'un <see cref="Blackening"/> durumundan.
/// </summary>
[RuleProtected]
public sealed class Karalik
{
    private Karalik()
    {
    }

    internal Karalik(Guid generationId, Guid accountId, int value, DateTimeOffset now)
    {
        GenerationId = generationId;
        AccountId = accountId;
        Value = value;
        UpdatedAt = now;
    }

    public Guid GenerationId { get; private set; }

    public Guid AccountId { get; private set; }

    /// <summary>0-100.</summary>
    internal int Value { get; private set; }

    /// <summary>Core günlüğünden kaç satırın yazıldığı; aynı durum ikinci kez kaydedilince satır tekrarlanmaz.</summary>
    internal int RecordedChanges { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>İstemciye gidebilen tek Karalık bilgisi: kademe (hitap ve ayna buradan).</summary>
    public BlackeningTier Tier => BlackeningTiers.TierOf(Value);

    /// <summary>Günlüğe ya da bir hata iletisine düşerse sayı değil yalnızca kademe görünür (F2-07).</summary>
    public override string ToString() => $"Karalik(generation={GenerationId}, tier={Tier})";

    internal void Set(int value, int recordedChanges, DateTimeOffset now)
    {
        Value = value;
        RecordedChanges = recordedChanges;
        UpdatedAt = now;
    }
}

/// <summary>Karalık günlüğünün bir satırı: olay, delta, önceki ve sonraki değer. Sayılar internal.</summary>
[RuleProtected]
public sealed class KaralikLogEntry
{
    private KaralikLogEntry()
    {
        Subject = "";
    }

    internal KaralikLogEntry(Guid accountId, Guid generationId, int sequence, BlackeningEvent kind, string subject, int delta,
        int before, int after, DateTimeOffset at)
    {
        AccountId = accountId;
        GenerationId = generationId;
        Sequence = sequence;
        Event = kind;
        Subject = subject;
        Delta = delta;
        Before = before;
        After = after;
        CreatedAt = at;
    }

    public long Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid GenerationId { get; private set; }

    /// <summary>Kuşak içindeki sıra, 0'dan.</summary>
    public int Sequence { get; private set; }

    public BlackeningEvent Event { get; private set; }

    /// <summary>"Bir kez" kuralının konusu (kahraman, eşya, set, Karakız); konusuz olaylarda boş.</summary>
    public string Subject { get; private set; }

    internal int Delta { get; private set; }

    internal int Before { get; private set; }

    internal int After { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Günlüğe ya da bir hata iletisine düşerse delta, önceki ve sonraki değer görünmez (F2-07).</summary>
    public override string ToString() => $"KaralikLogEntry(generation={GenerationId}, sequence={Sequence}, event={Event})";
}
