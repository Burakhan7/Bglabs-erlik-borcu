using ErlikBorcu.Application.Auth;
using ErlikBorcu.Domain.Accounts;

namespace ErlikBorcu.Api.Tests.Auth;

/// <summary>PostgreSQL'siz testler için <see cref="IAuthStore"/>; satırları nesne olarak tutar.</summary>
public sealed class InMemoryAuthStore : IAuthStore
{
    private readonly object _gate = new();

    public List<Account> Accounts { get; } = new();

    public List<GuestCredential> Credentials { get; } = new();

    public List<RefreshToken> Tokens { get; } = new();

    public Task<bool> CreateGuestAsync(Account account, GuestCredential credential, RefreshToken token, CancellationToken ct)
    {
        lock (_gate)
        {
            if (Credentials.Any(c => c.SecretHash.SequenceEqual(credential.SecretHash)))
            {
                return Task.FromResult(false);
            }

            Accounts.Add(account);
            Credentials.Add(credential);
            Tokens.Add(token);
            return Task.FromResult(true);
        }
    }

    public Task<GuestCredential?> FindGuestCredentialAsync(Guid accountId, CancellationToken ct)
    {
        lock (_gate)
        {
            return Task.FromResult(Credentials.SingleOrDefault(c => c.AccountId == accountId));
        }
    }

    public Task AddRefreshTokenAsync(RefreshToken token, CancellationToken ct)
    {
        lock (_gate)
        {
            Tokens.Add(token);
            return Task.CompletedTask;
        }
    }

    public Task<RefreshToken?> FindRefreshTokenAsync(byte[] tokenHash, CancellationToken ct)
    {
        lock (_gate)
        {
            return Task.FromResult(Tokens.SingleOrDefault(t => t.TokenHash.SequenceEqual(tokenHash)));
        }
    }

    public Task<bool> TryRotateAsync(Guid oldTokenId, RefreshToken replacement, DateTimeOffset now, CancellationToken ct)
    {
        lock (_gate)
        {
            var old = Tokens.Single(t => t.Id == oldTokenId);
            if (old.IsRevoked)
            {
                return Task.FromResult(false);
            }

            old.Revoke(RefreshTokenRevocation.Rotated, now, replacement.Id);
            Tokens.Add(replacement);
            return Task.FromResult(true);
        }
    }

    public Task RevokeFamilyAsync(Guid familyId, RefreshTokenRevocation reason, DateTimeOffset now, CancellationToken ct)
    {
        lock (_gate)
        {
            foreach (var t in Tokens.Where(t => t.FamilyId == familyId && !t.IsRevoked))
            {
                t.Revoke(reason, now, null);
            }

            return Task.CompletedTask;
        }
    }
}
