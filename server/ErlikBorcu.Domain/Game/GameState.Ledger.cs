using ErlikBorcu.Core.Content;
using ErlikBorcu.Domain.Game.Rules;

namespace ErlikBorcu.Domain.Game;

/// <summary>
/// Ledger of Debt (F3-04, F3-07): defter kola aittir ve kuşaktan kuşağa bütün sayfalarıyla geçer. Yükleme hesabın bütün
/// sayfalarını ve satırlarını okur (kuşaktan bağımsız); Succession ya da Redescent hiçbirini silmez. Yazan tek yol
/// <see cref="LedgerRules"/>.
/// </summary>
public sealed partial class GameState
{
    private readonly List<LedgerPage> _ledgerPages = new();
    private readonly List<LedgerPaidRow> _ledgerPaid = new();

    /// <summary>Defterin sayfaları (kol boyunca), sırasıyla.</summary>
    public IReadOnlyList<LedgerPage> LedgerPages => _ledgerPages.OrderBy(p => p.Number).ToList();

    /// <summary>Defterin Paid sütunu (kol boyunca), sırasıyla.</summary>
    public IReadOnlyList<LedgerPaidRow> LedgerPaid => _ledgerPaid.OrderBy(r => r.Number).ToList();

    /// <summary>Kolun defterinde sayfası yazılmış anılar (Core'a, sıradaki anıyı seçmek için).</summary>
    private IEnumerable<MemoryId> WrittenMemories =>
        _ledgerPages.Where(p => p.MemoryId != null).Select(p => new MemoryId(p.MemoryId!)).ToList();

    /// <summary>Bir eritmenin Paid satırını ve (anı varsa) sayfasını yazar; yazılan sayfayı döndürür.</summary>
    private LedgerPage? WriteLedger(LedgerPaidSource source, Memory? memory, LedgerSubject subject, DateTimeOffset now)
    {
        var (page, row) = LedgerRules.WriteMelt(Account.Id, Generation!.Id, _ledgerPages.Count, _ledgerPaid.Count, source,
            LedgerMemory.Of(memory), subject, now);
        if (page != null)
        {
            _ledgerPages.Add(page);
            _added.Add(page);
        }

        _ledgerPaid.Add(row);
        _added.Add(row);
        return page;
    }

    private void LoadLedger(GameRecords records)
    {
        _ledgerPages.AddRange(records.LedgerPages);
        _ledgerPaid.AddRange(records.LedgerPaid);
    }
}
