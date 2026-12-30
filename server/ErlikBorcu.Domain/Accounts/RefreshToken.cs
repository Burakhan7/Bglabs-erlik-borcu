namespace ErlikBorcu.Domain.Accounts;

/// <summary>Yenileme jetonunun neden geçersiz kaldığı.</summary>
public enum RefreshTokenRevocation
{
    /// <summary>Kullanıldı ve yerine yenisi verildi (döndürme).</summary>
    Rotated = 1,

    /// <summary>Oyuncu çıkış yaptı.</summary>
    Logout = 2,

    /// <summary>Ailedeki eski bir jeton yeniden kullanıldı; aile toptan iptal edildi.</summary>
    ReuseDetected = 3,
}

/// <summary>
/// Opak yenileme jetonu. Veritabanında yalnızca SHA-256 karması durur. Her kullanımda yenisiyle değişir; aynı
/// girişten doğan jetonlar bir aile (<see cref="FamilyId"/>) oluşturur. İptal edilmiş bir jeton yeniden gelirse
/// ailenin tamamı iptal edilir.
/// </summary>
public sealed class RefreshToken
{
    public RefreshToken(Guid id, Guid accountId, Guid familyId, byte[] tokenHash, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        Id = id;
        AccountId = accountId;
        FamilyId = familyId;
        TokenHash = tokenHash;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid FamilyId { get; private set; }

    public byte[] TokenHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public RefreshTokenRevocation? RevokedReason { get; private set; }

    /// <summary>Döndürmede yerine verilen jeton.</summary>
    public Guid? ReplacedById { get; private set; }

    public bool IsRevoked => RevokedAt.HasValue;

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    /// <summary>
    /// Jetonu iptal eder; zaten iptalse dokunmaz. (Veritabanında aynı kural koşullu UPDATE ile uygulanır, eşzamanlı
    /// iki istekten yalnızca biri kazanır.)
    /// </summary>
    public void Revoke(RefreshTokenRevocation reason, DateTimeOffset now, Guid? replacedById)
    {
        if (IsRevoked)
        {
            return;
        }

        RevokedAt = now;
        RevokedReason = reason;
        ReplacedById = replacedById;
    }
}
