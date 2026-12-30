using ErlikBorcu.Application.Auth;
using ErlikBorcu.Domain.Accounts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ErlikBorcu.Infrastructure.Persistence;

public sealed class AuthStore : IAuthStore
{
    private readonly ErlikDbContext _db;

    public AuthStore(ErlikDbContext db) => _db = db;

    public async Task<bool> CreateGuestAsync(Account account, GuestCredential credential, RefreshToken token, CancellationToken ct)
    {
        _db.Accounts.Add(account);
        _db.GuestCredentials.Add(credential);
        _db.RefreshTokens.Add(token);
        try
        {
            await _db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_guest_credentials_secret_hash" })
        {
            _db.ChangeTracker.Clear();
            return false;
        }
    }

    public Task<GuestCredential?> FindGuestCredentialAsync(Guid accountId, CancellationToken ct) =>
        _db.GuestCredentials.AsNoTracking().SingleOrDefaultAsync(g => g.AccountId == accountId, ct);

    public async Task AddRefreshTokenAsync(RefreshToken token, CancellationToken ct)
    {
        _db.RefreshTokens.Add(token);
        await _db.SaveChangesAsync(ct);
    }

    public Task<RefreshToken?> FindRefreshTokenAsync(byte[] tokenHash, CancellationToken ct) =>
        _db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    public async Task<bool> TryRotateAsync(Guid oldTokenId, RefreshToken replacement, DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(ct);

        // Koşullu güncelleme: eşzamanlı iki istekten yalnızca biri satırı değiştirebilir.
        var updated = await _db.RefreshTokens
            .Where(t => t.Id == oldTokenId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, now)
                .SetProperty(t => t.RevokedReason, RefreshTokenRevocation.Rotated)
                .SetProperty(t => t.ReplacedById, replacement.Id), ct);
        if (updated != 1)
        {
            await transaction.RollbackAsync(ct);
            return false;
        }

        _db.RefreshTokens.Add(replacement);
        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public Task RevokeFamilyAsync(Guid familyId, RefreshTokenRevocation reason, DateTimeOffset now, CancellationToken ct) =>
        _db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, reason), ct);
}
