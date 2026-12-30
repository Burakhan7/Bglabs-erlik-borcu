namespace ErlikBorcu.Domain.Accounts;

/// <summary>
/// Oyuncu hesabı. Kimliği sağlayıcıdan bağımsızdır: misafir girişi (<see cref="GuestCredential"/>) ve ileride
/// Google Play Games, Game Center, Steam (F8-01) aynı hesaba ayrı tablolarda bağlanır; ilerleme hesap kimliğine bağlıdır.
/// </summary>
public sealed class Account
{
    public Account(Guid id, DateTimeOffset createdAt)
    {
        Id = id;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
