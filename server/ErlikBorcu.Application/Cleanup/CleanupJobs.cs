using ErlikBorcu.Application.Sync;
using Microsoft.Extensions.Logging;

namespace ErlikBorcu.Application.Cleanup;

/// <summary>Temizlik deposu (Infrastructure uygular): silme ve arama sorguları.</summary>
public interface ICleanupStore
{
    /// <summary>Açık boss oturumunun süresi dolmuş hesaplar.</summary>
    Task<IReadOnlyList<Guid>> AccountsWithExpiredBossSessionsAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Süresi dolmuş refresh token'ları siler; silinen sayı.</summary>
    Task<int> DeleteExpiredRefreshTokensAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary><paramref name="before"/>'dan eski eylem kayıtlarını (idempotency) siler; silinen sayı.</summary>
    Task<int> DeleteActionRequestsBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken);
}

/// <summary>
/// Zamanlanmış temizlik (F2-08, Hangfire yalnızca bunu çalıştırır). Oyunun kaynağı zamanlanmış iş değildir: günlük kahraman,
/// alt sınır ve günlük sayaçlar sync ve dönüşte tembel hesaplanır. Üç iş de idempotenttir: ikinci çalıştırma bir şey bulmaz.
/// </summary>
public sealed class CleanupJobs
{
    /// <summary>Yer tutucu: eylem kaydının (aynı request_id'ye aynı yanıt) saklanma süresi.</summary>
    public static readonly TimeSpan ActionRetention = TimeSpan.FromDays(7);

    private readonly ICleanupStore _cleanup;
    private readonly IGameStore _games;
    private readonly TimeProvider _time;
    private readonly ILogger<CleanupJobs> _log;

    public CleanupJobs(ICleanupStore cleanup, IGameStore games, TimeProvider time, ILogger<CleanupJobs> log)
    {
        _cleanup = cleanup;
        _games = games;
        _time = time;
        _log = log;
    }

    /// <summary>
    /// Süresi dolmuş boss oturumlarını yenilgi olarak kapatır. Sonuç tembel kapanışla aynıdır (Domain: oturum Expired,
    /// takım yaralı); hesap satır kilidi altında yazılır ve state_version artar. Kapatılan oturum sayısı.
    /// </summary>
    public async Task<int> CloseExpiredBossSessionsAsync(CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow();
        var closed = 0;
        foreach (var account in await _cleanup.AccountsWithExpiredBossSessionsAsync(now, cancellationToken))
        {
            await using var session = await _games.OpenAsync(account, cancellationToken);
            // Kilit alınana kadar bir istek oturumu kapatmış olabilir: o zaman yazacak bir şey yok.
            if (session == null || !session.State.CloseExpiredBossSession(now))
            {
                continue;
            }

            session.State.Account.BumpStateVersion();
            if (await session.CommitAsync(null, cancellationToken) == null)
            {
                closed++;
            }
        }

        _log.LogInformation("Temizlik: süresi dolmuş {Count} boss oturumu kapandı.", closed);
        return closed;
    }

    public async Task<int> DeleteExpiredRefreshTokensAsync(CancellationToken cancellationToken = default)
    {
        var deleted = await _cleanup.DeleteExpiredRefreshTokensAsync(_time.GetUtcNow(), cancellationToken);
        _log.LogInformation("Temizlik: süresi dolmuş {Count} refresh token silindi.", deleted);
        return deleted;
    }

    public async Task<int> DeleteOldActionRequestsAsync(CancellationToken cancellationToken = default)
    {
        var deleted = await _cleanup.DeleteActionRequestsBeforeAsync(_time.GetUtcNow() - ActionRetention, cancellationToken);
        _log.LogInformation("Temizlik: {Count} eski eylem kaydı silindi.", deleted);
        return deleted;
    }
}
