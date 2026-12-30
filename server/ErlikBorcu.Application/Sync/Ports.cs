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

    /// <summary>
    /// Değişiklikleri yazar. state_version açılıştan beri değiştiyse hiçbir şey yazmaz ve güncel sürümü döner;
    /// yazdıysa null.
    /// </summary>
    Task<long?> CommitAsync(CancellationToken cancellationToken);
}
