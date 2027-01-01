using ErlikBorcu.Core.Content;
using ErlikBorcu.Domain.Game;
using Microsoft.Extensions.Options;

namespace ErlikBorcu.Application.Sync;

public enum SyncStatus
{
    Ok,
    Conflict,
    UnknownAccount,

    /// <summary>Oyun açılmadı ve mirasçının adı yok ya da geçersiz.</summary>
    Invalid,
}

public sealed record SyncResult(SyncStatus Status, SyncResponse? Response, long? CurrentVersion, string? Error = null);

/// <summary>
/// POST /sync. Sunucu karar verir: istemci yalnızca bildiği state_version'ı gönderir. Son işlenen andan şimdiye kadar
/// geçen süre sunucu saatiyle (<see cref="TimeProvider"/>) bulunur ve <see cref="GameState.Sync"/> ile Core'da işlenir.
/// İlk sync oyunu açar; mirasçının adı o istekte gelir. İlk kuşak girişle açılır (F3-04, <see cref="IntroOptions"/>).
/// </summary>
public sealed class SyncService
{
    private readonly IGameStore _store;
    private readonly ContentPack _pack;
    private readonly TimeProvider _time;
    private readonly IntroOptions _intro;

    public SyncService(IGameStore store, ContentPack pack, TimeProvider time, IOptions<IntroOptions> intro)
    {
        _store = store;
        _pack = pack;
        _time = time;
        _intro = intro.Value;
    }

    public async Task<SyncResult> SyncAsync(Guid accountId, long knownStateVersion, string? heirName, CancellationToken cancellationToken)
    {
        await using var session = await _store.OpenAsync(accountId, cancellationToken);
        if (session == null)
        {
            return new SyncResult(SyncStatus.UnknownAccount, null, null);
        }

        var state = session.State;
        if (state.Account.StateVersion != knownStateVersion)
        {
            return new SyncResult(SyncStatus.Conflict, null, state.Account.StateVersion, "stale_state_version");
        }

        HeirName? heir = null;
        if (!state.IsStarted && !HeirName.TryCreate(heirName, out heir))
        {
            return new SyncResult(SyncStatus.Invalid, null, state.Account.StateVersion, heirName == null ? "heir_name_required" : "invalid_heir_name");
        }

        var now = _time.GetUtcNow();
        state.Sync(_pack, now, heir, _intro.Enabled ? IntroVariant.FirstGeneration : null);
        state.Account.BumpStateVersion();
        var current = await session.CommitAsync(null, cancellationToken);
        if (current != null)
        {
            return new SyncResult(SyncStatus.Conflict, null, current, "stale_state_version");
        }

        return new SyncResult(SyncStatus.Ok, GameSummary.Build(state, _pack, now), state.Account.StateVersion);
    }
}
