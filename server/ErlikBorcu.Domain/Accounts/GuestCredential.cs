namespace ErlikBorcu.Domain.Accounts;

/// <summary>
/// Misafir girişi: istemcinin ilk açılışta ürettiği kurulum sırrının SHA-256 karması. Ham sır ve cihaz kimliği
/// saklanmaz. Hesap başına bir misafir kimliği.
/// </summary>
public sealed class GuestCredential
{
    public GuestCredential(Guid accountId, byte[] secretHash, DateTimeOffset createdAt)
    {
        AccountId = accountId;
        SecretHash = secretHash;
        CreatedAt = createdAt;
    }

    public Guid AccountId { get; private set; }

    public byte[] SecretHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
