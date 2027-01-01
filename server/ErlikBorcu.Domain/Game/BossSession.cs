using ErlikBorcu.Domain.Game.Expeditions;

namespace ErlikBorcu.Domain.Game;

/// <summary>Boss oturumunun durumu. Açık olan dışındakiler kapanmıştır; yalnızca Won ödül almıştır.</summary>
public enum BossSessionStatus
{
    Open = 0,

    /// <summary>Kayıt yeniden oynatıldı, sonuç ve hash tuttu, savaş kazanıldı: ödül yazıldı.</summary>
    Won = 1,

    /// <summary>Kayıt yeniden oynatıldı, sonuç ve hash tuttu, savaş kaybedildi.</summary>
    Lost = 2,

    /// <summary>Kayıt geçersiz ya da sonuç/hash tutmadı: ödül yok, yenilgi sayılır.</summary>
    Rejected = 3,

    /// <summary>Oyuncu bıraktı: yenilgi sayılır.</summary>
    Abandoned = 4,

    /// <summary>Süresi doldu (<see cref="BossSession.Lifetime"/>): yenilgi sayılır.</summary>
    Expired = 5,
}

/// <summary>
/// Bir boss oturumu (Teknik Mimari › Bir günün akışı): sunucu oturumu açar ve istemciye bu oturumun boss_seed yaprağını
/// verir; istemci savaşı Core ile oynar ve girdi kaydını gönderir; sunucu kaydı sabitlenen takım ve aynı seed ile yeniden
/// oynatır, sonuç ve hash tutarsa ödül yazar. Takım oturum açılırken dondurulur (stat, yaralılık, kuşam, güven):
/// sonradan kuşam ya da güven değişse de savaş açılıştaki takımla çözülür. Kimlik (<see cref="Id"/>) opaktır ve seed
/// ağacına girmez; seed yaprağı (kuşak, iniş, kat sırası, oturum_no) satırdan yeniden türetilir, saklanmaz.
/// </summary>
public sealed class BossSession
{
    /// <summary>Yer tutucu: açık oturumun ömrü; dolunca oturum yenilgi olarak kapanır.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    private BossSession()
    {
        LayerId = "";
        BossId = "";
        Team = Array.Empty<MemberSnapshot>();
    }

    internal BossSession(Guid id, Guid accountId, Guid generationId, int descentNumber, string layerId, int floor, string bossId,
        long number, long difficultyRaw, IReadOnlyList<MemberSnapshot> team, DateTimeOffset now)
        : this()
    {
        Id = id;
        AccountId = accountId;
        GenerationId = generationId;
        DescentNumber = descentNumber;
        LayerId = layerId;
        Floor = floor;
        BossId = bossId;
        Number = number;
        DifficultyRaw = difficultyRaw;
        Team = team;
        OpenedAt = now;
        ExpiresAt = now + Lifetime;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid GenerationId { get; private set; }

    public int DescentNumber { get; private set; }

    public string LayerId { get; private set; }

    /// <summary>Katın sırası (kat_no, 1-9).</summary>
    public int Floor { get; private set; }

    public string BossId { get; private set; }

    /// <summary>oturum_no: bu kattaki kaçıncı oturum (0'dan).</summary>
    public long Number { get; private set; }

    /// <summary>Zorluk değiştiricisi, ham Fixed (Core: BattleState.Create). Şimdilik 1.0.</summary>
    public long DifficultyRaw { get; private set; }

    /// <summary>Oturum açılırken dondurulan takım.</summary>
    public IReadOnlyList<MemberSnapshot> Team { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public BossSessionStatus Status { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Yeniden oynatmanın hash'i (kayıt geçerliyse).</summary>
    public string? ResultHash { get; private set; }

    /// <summary>Reddin sebebi (snake_case kod) ve kaydın bozulduğu adım.</summary>
    public string? Error { get; private set; }

    public int? ErrorIndex { get; private set; }

    public bool IsOpen => Status == BossSessionStatus.Open;

    internal void Close(BossSessionStatus status, DateTimeOffset now, string? hash = null, string? error = null, int? errorIndex = null)
    {
        if (!IsOpen)
        {
            throw new InvalidOperationException("Oturum zaten kapalı.");
        }

        if (status == BossSessionStatus.Open)
        {
            throw new ArgumentOutOfRangeException(nameof(status));
        }

        Status = status;
        ClosedAt = now;
        ResultHash = hash;
        Error = error;
        ErrorIndex = errorIndex;
    }
}
