using ErlikBorcu.Core.Content;

namespace ErlikBorcu.Domain.Game;

/// <summary>Defterin Paid sütununa satırı yazan olay. Her eritme bir satır yazar (Kurgu İncili › Ledger of Debt).</summary>
public enum LedgerPaidSource
{
    /// <summary>Girişin ilk eritmesi (Crow: "Gördün mü? Bir satır daha ödendi.").</summary>
    FirstMelt = 0,

    /// <summary>Örste elle eritilen eşya (F3-07).</summary>
    Melt = 1,

    /// <summary>Ölüm kararında örste eritilen kahraman (F3-07).</summary>
    HeroMelt = 2,
}

/// <summary>
/// Sayfanın türü. Bu görevde yalnızca ata anısı var; kahraman son sözü, faiz satırı, Molten Ancestor, Ancestor at Rest ve
/// Black Maidens sonraki görevlerde (F4-04, F4-08) buraya yeni değer olarak eklenir.
/// </summary>
public enum LedgerPageKind
{
    /// <summary>Ata anısı: izli eşya eritilince atanın sıradaki anısı (Core: LedgerMemories). Metin içerikte (anilar.csv).</summary>
    AncestorMemory = 0,
}

/// <summary>
/// Ledger of Debt'in (Borç Defteri) bir sayfası. Defter kola aittir, kuşaklar boyunca kalır (Succession ve Redescent silmez);
/// her sayfa yazıldığı kuşağa da bağlıdır. Sayfa kendiliğinden yazılır, oyuncu yazamaz. Tek yazma yolu
/// <see cref="Rules.LedgerRules"/>'tır (satın alma sayfa yazamaz). Metin sunucuda tutulmaz: istemci sayfanın anı kimliğini
/// alır, metni ve atanın gerçek adını içerik paketinden okur (F3-07).
/// </summary>
[RuleProtected]
public sealed class LedgerPage
{
    private LedgerPage()
    {
    }

    [RuleProtected]
    internal LedgerPage(Guid accountId, Guid generationId, int number, LedgerPageKind kind, string? memoryId, string? ancestor,
        DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        AccountId = accountId;
        GenerationId = generationId;
        Number = number;
        Kind = kind;
        MemoryId = memoryId;
        Ancestor = ancestor;
        WrittenAt = now;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid GenerationId { get; private set; }

    /// <summary>Defterdeki sırası (1'den), kol boyunca.</summary>
    public int Number { get; private set; }

    public LedgerPageKind Kind { get; private set; }

    /// <summary>Ata anısında anının içerik kimliği (<c>ani_…</c>); kol boyunca bir kez yazılır.</summary>
    public string? MemoryId { get; private set; }

    /// <summary>Ata anısında anısı yazılan ata (sözlük kimliği; ilk sayfada Goldblack).</summary>
    public string? Ancestor { get; private set; }

    public DateTimeOffset WrittenAt { get; private set; }
}

/// <summary>
/// Defterin Paid sütununda bir satır (yanında tik). Sütunu Crow tutar; borç azalıyor gibi görünür ama hiçbir yerde
/// "borç azaldı" yazmaz. Kola aittir; kuşağına da bağlıdır. Satır neyin eritildiğini anar: eşyanın içerik kimliği (varsa),
/// yuvası ve nadirliği ya da kahramanın adı; eritme sayfa yazdıysa sayfanın numarası. Tek yazma yolu
/// <see cref="Rules.LedgerRules"/>'tır.
/// </summary>
[RuleProtected]
public sealed class LedgerPaidRow
{
    private LedgerPaidRow()
    {
    }

    [RuleProtected]
    internal LedgerPaidRow(Guid accountId, Guid generationId, int number, LedgerPaidSource source, LedgerSubject subject, int? page,
        DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        AccountId = accountId;
        GenerationId = generationId;
        Number = number;
        Source = source;
        ItemId = subject.ItemId;
        Slot = subject.Slot;
        Rarity = subject.Rarity;
        HeroName = subject.HeroName;
        PageNumber = page;
        WrittenAt = now;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid GenerationId { get; private set; }

    /// <summary>Sütundaki sırası (1'den), kol boyunca.</summary>
    public int Number { get; private set; }

    public LedgerPaidSource Source { get; private set; }

    /// <summary>Eritilen eşyanın içerik kimliği (<c>item_…</c>); üretilmiş eşyada null.</summary>
    public string? ItemId { get; private set; }

    public ItemSlot? Slot { get; private set; }

    public Rarity? Rarity { get; private set; }

    /// <summary>Eritilen kahramanın adı (<see cref="LedgerPaidSource.HeroMelt"/>).</summary>
    public string? HeroName { get; private set; }

    /// <summary>Eritme bir sayfa yazdıysa sayfanın numarası.</summary>
    public int? PageNumber { get; private set; }

    public DateTimeOffset WrittenAt { get; private set; }
}

/// <summary>Paid satırının andığı şey: bir eşya (içerik kimliği, yuva, nadirlik) ya da bir kahraman (ad).</summary>
public sealed record LedgerSubject(string? ItemId, ItemSlot? Slot, Rarity? Rarity, string? HeroName)
{
    public static LedgerSubject Of(InventoryItem item) => new(item.BaseItemId, item.Slot, item.Rarity, null);

    public static LedgerSubject Of(Hero hero) => new(null, null, null, hero.Name);
}

/// <summary>Sayfaya yazılacak ata anısı (Core: LedgerMemories'in seçtiği <see cref="Memory"/>).</summary>
public sealed record LedgerMemory(string MemoryId, string Ancestor)
{
    public static LedgerMemory? Of(Memory? memory) => memory == null ? null : new LedgerMemory(memory.Id.Value, memory.Ancestor.Id.Value);
}
