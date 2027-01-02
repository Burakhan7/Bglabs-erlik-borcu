namespace ErlikBorcu.Domain.Game.Rules;

/// <summary>
/// Ledger of Debt'e (Borç Defteri) yazan tek yol (F3-04, F3-07). Defter kola aittir; sayfa ve Paid satırı kendiliğinden
/// yazılır. Her eritme Paid'e bir satır ekler; hangi eritmenin hangi anıyı sayfa yaptığına Core karar verir
/// (<c>LedgerMemories</c>): izli eşyada atanın sıradaki anısı, girişin ilk eritmesinde ilk katın efendisinin (Goldblack) anısı.
/// Anılar tükenince eritme yalnızca Paid satırı yazar.
/// </summary>
public static class LedgerRules
{
    /// <param name="pages">Defterde yazılı sayfa sayısı (yeni sayfanın numarası bir fazlası).</param>
    /// <param name="rows">Paid sütunundaki satır sayısı.</param>
    /// <param name="memory">Sayfa olacak anı; null ise yalnızca Paid satırı yazılır.</param>
    public static (LedgerPage? Page, LedgerPaidRow Row) WriteMelt(Guid accountId, Guid generationId, int pages, int rows,
        LedgerPaidSource source, LedgerMemory? memory, LedgerSubject subject, DateTimeOffset now)
    {
        var page = memory == null
            ? null
            : new LedgerPage(accountId, generationId, checked(pages + 1), LedgerPageKind.AncestorMemory, memory.MemoryId, memory.Ancestor, now);
        return (page, new LedgerPaidRow(accountId, generationId, checked(rows + 1), source, subject, page?.Number, now));
    }
}
