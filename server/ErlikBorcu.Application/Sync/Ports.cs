using ErlikBorcu.Domain.Game;

namespace ErlikBorcu.Application.Sync;

/// <summary>Bir hesabın oyun durumunu yükler ve kaydeder (Infrastructure: PostgreSQL).</summary>
public interface IGameStore
{
    /// <summary>
    /// Hesabın oyun durumunu bir işlem içinde açar; işlem boyunca hesap satırı kilitlidir, aynı hesap için ikinci
    /// oturum ilki bitene kadar bekler. Hesap yoksa null.
    /// </summary>
    Task<IGameSession?> OpenAsync(Guid accountId, CancellationToken cancellationToken);
}

public interface IGameSession : IAsyncDisposable
{
    GameState State { get; }

    /// <summary>Bu istek kimliğiyle daha önce verilmiş yanıt (yinelenen istek); yoksa null.</summary>
    Task<StoredAction?> FindActionAsync(Guid requestId, CancellationToken cancellationToken);

    /// <summary>
    /// Oyun değişikliklerini (ve verildiyse eylemin yanıtını) yazar. state_version açılıştan beri değiştiyse hiçbir şey
    /// yazmaz ve güncel sürümü döner; yazdıysa null.
    /// </summary>
    Task<long?> CommitAsync(StoredAction? action, CancellationToken cancellationToken);

    /// <summary>Oyun değişikliklerini atar, yalnızca eylemin yanıtını yazar (reddedilen eylem).</summary>
    Task RecordOnlyAsync(StoredAction action, CancellationToken cancellationToken);
}

/// <summary>Bir eylemin sonucu.</summary>
public enum ActionStatus
{
    Ok = 0,

    /// <summary>İstek geçersiz (400): bilinmeyen kahraman, kat, süre…</summary>
    Invalid = 1,

    /// <summary>Kural reddi (409): yuva dolu, karar bekleniyor…</summary>
    Rejected = 2,

    /// <summary>state_version tutmadı (409); hiçbir şey yazılmadı, saklanmaz.</summary>
    Stale = 3,

    /// <summary>Aynı istek kimliği başka bir eylemde kullanılmış (422).</summary>
    RequestIdReused = 4,

    UnknownAccount = 5,
}

/// <summary>Saklanan eylem yanıtı: aynı istek kimliğiyle gelen ikinci istek bunu alır.</summary>
public sealed record StoredAction(Guid RequestId, string Action, ActionStatus Status, string Body, DateTimeOffset CreatedAt);
