namespace ErlikBorcu.Domain.Game;

/// <summary>Defterin Paid sütununa satırı yazan olay.</summary>
public enum LedgerPaidSource
{
    /// <summary>Girişin ilk eritmesi (Crow: "Gördün mü? Bir satır daha ödendi.").</summary>
    FirstMelt = 0,
}

/// <summary>
/// Ledger of Debt'in (Borç Defteri) bir sayfası: bir atanın anısı (F3-04). Defter kola aittir, kuşaklar boyunca kalır;
/// her sayfa yazıldığı kuşağa da bağlıdır. Sayfa kendiliğinden yazılır, oyuncu yazamaz. Tek yazma yolu
/// <see cref="Rules.LedgerRules"/>'tır (satın alma sayfa yazamaz). Defter ekranı F3-07'de bunu gösterir.
/// </summary>
[RuleProtected]
public sealed class LedgerPage
{
    private LedgerPage()
    {
        Ancestor = "";
        Text = "";
    }

    [RuleProtected]
    internal LedgerPage(Guid accountId, Guid generationId, int number, string ancestor, string text, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        AccountId = accountId;
        GenerationId = generationId;
        Number = number;
        Ancestor = ancestor;
        Text = text;
        WrittenAt = now;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid GenerationId { get; private set; }

    /// <summary>Defterdeki sırası (1'den), kol boyunca.</summary>
    public int Number { get; private set; }

    /// <summary>Anısı yazılan ata (sözlük kimliği; ilk sayfada Goldblack).</summary>
    public string Ancestor { get; private set; }

    public string Text { get; private set; }

    public DateTimeOffset WrittenAt { get; private set; }
}

/// <summary>
/// Defterin Paid sütununda bir satır (yanında tik). Kola aittir; kuşağına da bağlıdır. Tek yazma yolu
/// <see cref="Rules.LedgerRules"/>'tır.
/// </summary>
[RuleProtected]
public sealed class LedgerPaidRow
{
    private LedgerPaidRow()
    {
    }

    [RuleProtected]
    internal LedgerPaidRow(Guid accountId, Guid generationId, int number, LedgerPaidSource source, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        AccountId = accountId;
        GenerationId = generationId;
        Number = number;
        Source = source;
        WrittenAt = now;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid GenerationId { get; private set; }

    /// <summary>Sütundaki sırası (1'den), kol boyunca.</summary>
    public int Number { get; private set; }

    public LedgerPaidSource Source { get; private set; }

    public DateTimeOffset WrittenAt { get; private set; }
}
