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

    /// <summary>
    /// Hesabın oyun durumunun sürümü. Durumu değiştiren her yazım bunu bir artırır; veritabanında eşzamanlılık
    /// belirtecidir (EF Core), yani eski sürümü okuyup yazan istek reddedilir (F2-03 /sync).
    /// </summary>
    public long StateVersion { get; private set; }

    /// <summary>Durum değişti: sürüm bir artar. Kaydederken eski sürüm veritabanındakiyle karşılaştırılır.</summary>
    public void BumpStateVersion() => StateVersion = checked(StateVersion + 1);
}
