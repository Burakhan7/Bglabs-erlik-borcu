namespace ErlikBorcu.Domain.Game.Rules;

/// <summary>
/// Ledger of Debt'e (Borç Defteri) yazan tek yol (F3-04). Defter kola aittir; sayfa ve Paid satırı kendiliğinden yazılır.
/// Sayfanın metni yer tutucudur (<see cref="FirstPageText"/>); gerçek metin F3-11'de içerikten gelir.
/// </summary>
public static class LedgerRules
{
    /// <summary>Yer tutucu: ilk sayfa, Goldblack'in bir anısı. Gerçek metin F3-11'de.</summary>
    public const string FirstPageText = "[PH] Goldblack'in bir anısı. Gerçek metin F3-11'de.";

    /// <summary>
    /// İlk eritme: örs bir an parlar ve defterin ilk sayfası kendiliğinden yazılır (Goldblack'in anısı); Paid sütununa bir
    /// satır eklenir. <paramref name="ancestor"/>: anısı yazılan atanın sözlük kimliği (ilk katın efendisi).
    /// </summary>
    public static (LedgerPage Page, LedgerPaidRow Row) WriteFirstMelt(Guid accountId, Guid generationId, int pages, int rows, string ancestor,
        DateTimeOffset now) =>
        (new LedgerPage(accountId, generationId, checked(pages + 1), ancestor, FirstPageText, now),
            new LedgerPaidRow(accountId, generationId, checked(rows + 1), LedgerPaidSource.FirstMelt, now));
}
