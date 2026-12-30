using ErlikBorcu.Domain.Accounts;
using Microsoft.Extensions.Options;

namespace ErlikBorcu.Application.Auth;

public enum AuthError
{
    None = 0,

    /// <summary>Kurulum sırrı biçimi geçersiz (kayıtta; 400).</summary>
    InvalidInstallSecret = 1,

    /// <summary>Bu sırla zaten bir hesap açılmış (409); istemci girişe geçmeli.</summary>
    AlreadyRegistered = 2,

    /// <summary>Giriş başarısız (401). Hesap yok, kimlik biçimi bozuk ya da sır yanlış: hepsi aynı hata.</summary>
    InvalidCredentials = 3,

    /// <summary>Yenileme jetonu yok, süresi geçmiş ya da iptal edilmiş (401). Hepsi aynı hata.</summary>
    InvalidRefreshToken = 4,
}

/// <summary>Başarılı kayıt, giriş ya da yenilemenin jetonları.</summary>
public sealed record AuthTokens(Guid AccountId, string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt);

public sealed record AuthResult(AuthError Error, AuthTokens? Tokens)
{
    public bool Succeeded => Error == AuthError.None;

    public static AuthResult Ok(AuthTokens tokens) => new(AuthError.None, tokens);

    public static AuthResult Fail(AuthError error) => new(error, null);
}

/// <summary>
/// Misafir hesap ve oturum kuralları. Sunucu karar verir; istemci yalnızca kurulum sırrıyla ya da yenileme jetonuyla
/// kimliğini kanıtlar. Zaman <see cref="TimeProvider"/>'dan gelir.
/// </summary>
public sealed class AuthService
{
    // Hesap bulunamadığında da bir karşılaştırma yapılsın diye: yanıt süresi hesabın varlığını ele vermesin.
    private static readonly byte[] DummyHash = AuthSecrets.Hash(new byte[AuthSecrets.MinInstallSecretBytes]);

    private readonly IAuthStore _store;
    private readonly IAccessTokenIssuer _issuer;
    private readonly TimeProvider _time;
    private readonly AuthOptions _options;

    public AuthService(IAuthStore store, IAccessTokenIssuer issuer, TimeProvider time, IOptions<AuthOptions> options)
    {
        _store = store;
        _issuer = issuer;
        _time = time;
        _options = options.Value;
    }

    /// <summary>Yeni misafir hesap. Yalnızca sırrın karması saklanır; yeni bir jeton ailesi başlar.</summary>
    public async Task<AuthResult> RegisterGuestAsync(string? installSecret, CancellationToken ct)
    {
        var secret = AuthSecrets.ParseInstallSecret(installSecret);
        if (secret == null)
        {
            return AuthResult.Fail(AuthError.InvalidInstallSecret);
        }

        var now = _time.GetUtcNow();
        var account = new Account(Guid.NewGuid(), now);
        var (refresh, token) = NewRefreshToken(account.Id, Guid.NewGuid(), now);
        if (!await _store.CreateGuestAsync(account, new GuestCredential(account.Id, AuthSecrets.Hash(secret), now), token, ct))
        {
            return AuthResult.Fail(AuthError.AlreadyRegistered);
        }

        return AuthResult.Ok(Tokens(account.Id, now, refresh, token));
    }

    /// <summary>Hesap kimliği + kurulum sırrıyla yeniden giriş; yeni bir jeton ailesi başlar.</summary>
    public async Task<AuthResult> LoginAsync(string? accountId, string? installSecret, CancellationToken ct)
    {
        var secret = AuthSecrets.ParseInstallSecret(installSecret);
        GuestCredential? credential = null;
        if (Guid.TryParse(accountId, out var id))
        {
            credential = await _store.FindGuestCredentialAsync(id, ct);
        }

        var matches = AuthSecrets.HashEquals(credential?.SecretHash ?? DummyHash, AuthSecrets.Hash(secret ?? Array.Empty<byte>()));
        if (credential == null || secret == null || !matches)
        {
            return AuthResult.Fail(AuthError.InvalidCredentials);
        }

        var now = _time.GetUtcNow();
        var (refresh, token) = NewRefreshToken(credential.AccountId, Guid.NewGuid(), now);
        await _store.AddRefreshTokenAsync(token, ct);
        return AuthResult.Ok(Tokens(credential.AccountId, now, refresh, token));
    }

    /// <summary>
    /// Yenileme: jeton her kullanımda yenisiyle değişir, eskisi geçersizleşir. İptal edilmiş bir jeton yeniden gelirse
    /// (çalınmış olabilir) ailenin tamamı iptal edilir; meşru sahibi de yeniden giriş yapmak zorunda kalır.
    /// </summary>
    public async Task<AuthResult> RefreshAsync(string? refreshToken, CancellationToken ct)
    {
        var raw = AuthSecrets.ParseRefreshToken(refreshToken);
        var existing = raw == null ? null : await _store.FindRefreshTokenAsync(AuthSecrets.Hash(raw), ct);
        if (existing == null)
        {
            return AuthResult.Fail(AuthError.InvalidRefreshToken);
        }

        var now = _time.GetUtcNow();
        if (existing.IsRevoked)
        {
            await _store.RevokeFamilyAsync(existing.FamilyId, RefreshTokenRevocation.ReuseDetected, now, ct);
            return AuthResult.Fail(AuthError.InvalidRefreshToken);
        }

        if (existing.IsExpired(now))
        {
            return AuthResult.Fail(AuthError.InvalidRefreshToken);
        }

        var (refresh, token) = NewRefreshToken(existing.AccountId, existing.FamilyId, now);
        if (!await _store.TryRotateAsync(existing.Id, token, now, ct))
        {
            // Aynı jeton eşzamanlı iki istekte kullanıldı: ikincisi yeniden kullanım sayılır.
            await _store.RevokeFamilyAsync(existing.FamilyId, RefreshTokenRevocation.ReuseDetected, now, ct);
            return AuthResult.Fail(AuthError.InvalidRefreshToken);
        }

        return AuthResult.Ok(Tokens(existing.AccountId, now, refresh, token));
    }

    /// <summary>Çıkış: jetonun ailesi (bu oturum) iptal edilir. Bilinmeyen ya da geçersiz jetonda da sessizce biter.</summary>
    public async Task LogoutAsync(string? refreshToken, CancellationToken ct)
    {
        var raw = AuthSecrets.ParseRefreshToken(refreshToken);
        var existing = raw == null ? null : await _store.FindRefreshTokenAsync(AuthSecrets.Hash(raw), ct);
        if (existing != null)
        {
            await _store.RevokeFamilyAsync(existing.FamilyId, RefreshTokenRevocation.Logout, _time.GetUtcNow(), ct);
        }
    }

    private (string Raw, RefreshToken Token) NewRefreshToken(Guid accountId, Guid familyId, DateTimeOffset now)
    {
        var (raw, hash) = AuthSecrets.NewRefreshToken();
        return (raw, new RefreshToken(Guid.NewGuid(), accountId, familyId, hash, now, now + _options.RefreshTokenLifetime));
    }

    private AuthTokens Tokens(Guid accountId, DateTimeOffset now, string refresh, RefreshToken token)
    {
        var access = _issuer.Issue(accountId, now);
        return new AuthTokens(accountId, access.Token, access.ExpiresAt, refresh, token.ExpiresAt);
    }
}
