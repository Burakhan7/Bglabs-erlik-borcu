using ErlikBorcu.Domain.Accounts;

namespace ErlikBorcu.Application.Auth;

/// <summary>Hesap ve jeton deposu (Infrastructure: PostgreSQL, EF Core).</summary>
public interface IAuthStore
{
    /// <summary>Hesabı, misafir kimliğini ve ilk yenileme jetonunu tek işlemde yazar. Sır karması zaten varsa false.</summary>
    Task<bool> CreateGuestAsync(Account account, GuestCredential credential, RefreshToken token, CancellationToken ct);

    Task<GuestCredential?> FindGuestCredentialAsync(Guid accountId, CancellationToken ct);

    Task AddRefreshTokenAsync(RefreshToken token, CancellationToken ct);

    Task<RefreshToken?> FindRefreshTokenAsync(byte[] tokenHash, CancellationToken ct);

    /// <summary>
    /// Döndürme, atomik: eski jeton hâlâ geçerliyse iptal edilir (<see cref="RefreshTokenRevocation.Rotated"/>) ve yenisi
    /// yazılır. Eski jeton bu arada başka bir istekte kullanıldıysa hiçbir şey yazılmaz ve false döner.
    /// </summary>
    Task<bool> TryRotateAsync(Guid oldTokenId, RefreshToken replacement, DateTimeOffset now, CancellationToken ct);

    /// <summary>Ailedeki henüz iptal edilmemiş bütün jetonları iptal eder.</summary>
    Task RevokeFamilyAsync(Guid familyId, RefreshTokenRevocation reason, DateTimeOffset now, CancellationToken ct);
}

/// <summary>Erişim jetonu üretici (Api: JWT, HS256).</summary>
public interface IAccessTokenIssuer
{
    /// <summary>İçerik yalnızca hesap kimliği (sub), jti ve süreler (iat, nbf, exp).</summary>
    IssuedAccessToken Issue(Guid accountId, DateTimeOffset now);
}

public sealed record IssuedAccessToken(string Token, DateTimeOffset ExpiresAt);
