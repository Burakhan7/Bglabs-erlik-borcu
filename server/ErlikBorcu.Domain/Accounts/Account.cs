using ErlikBorcu.Core.Random;
using ErlikBorcu.Domain.Seeds;

namespace ErlikBorcu.Domain.Accounts;

/// <summary>
/// Oyuncu hesabı. Kimliği sağlayıcıdan bağımsızdır: misafir girişi (<see cref="GuestCredential"/>) ve ileride
/// Google Play Games, Game Center, Steam (F8-01) aynı hesaba ayrı tablolarda bağlanır; ilerleme hesap kimliğine bağlıdır.
/// </summary>
public sealed class Account
{
    /// <summary>Yeni hesap; kol_seed burada CSPRNG ile üretilir.</summary>
    public Account(Guid id, DateTimeOffset createdAt)
        : this(id, createdAt, RootSeeds.NewKol())
    {
    }

    internal Account(Guid id, DateTimeOffset createdAt, KolSeed kol)
    {
        Id = id;
        CreatedAt = createdAt;
        KolSeedStored = unchecked((long)RootSeeds.ToStored(kol));
    }

    private Account()
    {
    }

    public Guid Id { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Hesabın oyun durumunun sürümü. Durumu değiştiren her yazım bunu bir artırır; veritabanında eşzamanlılık
    /// belirtecidir (EF Core), yani eski sürümü okuyup yazan istek reddedilir (F2-03 /sync).
    /// </summary>
    public long StateVersion { get; private set; }

    /// <summary>
    /// Seed ağacının kökü (kol_seed, F1-01): gen_seed, reroll_seed ve door_seed bundan türer. Soy (kol) boyunca sabittir,
    /// bu yüzden hesapta durur. internal: Api ve Application okuyamaz; hiçbir yanıtta yoktur.
    /// </summary>
    internal long KolSeedStored { get; private set; }

    internal KolSeed Kol => RootSeeds.KolFromStored(unchecked((ulong)KolSeedStored));

    /// <summary>Son /sync anı (sunucu saati).</summary>
    public DateTimeOffset? LastSyncedAt { get; private set; }

    internal void MarkSynced(DateTimeOffset now) => LastSyncedAt = now;

    /// <summary>Durum değişti: sürüm bir artar. Kaydederken eski sürüm veritabanındakiyle karşılaştırılır.</summary>
    public void BumpStateVersion() => StateVersion = checked(StateVersion + 1);
}
