using ErlikBorcu.Application.Cleanup;
using ErlikBorcu.Domain.Game;
using Microsoft.EntityFrameworkCore;

namespace ErlikBorcu.Infrastructure.Persistence;

/// <summary>Temizlik sorguları (F2-08). Silmeler tek SQL DELETE'tir; tekrar çalıştırmak bir şey silmez.</summary>
internal sealed class CleanupStore : ICleanupStore
{
    private readonly ErlikDbContext _db;

    public CleanupStore(ErlikDbContext db) => _db = db;

    public async Task<IReadOnlyList<Guid>> AccountsWithExpiredBossSessionsAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        await _db.BossSessions.Where(b => b.Status == BossSessionStatus.Open && b.ExpiresAt <= now)
            .Select(b => b.AccountId).Distinct().OrderBy(a => a).ToListAsync(cancellationToken);

    public Task<int> DeleteExpiredRefreshTokensAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        _db.RefreshTokens.Where(t => t.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);

    public Task<int> DeleteActionRequestsBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        _db.ActionRequests.Where(a => a.CreatedAt < before).ExecuteDeleteAsync(cancellationToken);
}
