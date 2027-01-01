using System.Text.Json;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Domain.Game;

namespace ErlikBorcu.Application.Sync;

/// <summary>Bir eylemin HTTP'den bağımsız sonucu: durum ve JSON gövdesi (saklanan yanıtla birebir aynı).</summary>
public sealed record ActionResult(ActionStatus Status, string Body);

/// <summary>Domain eyleminin sonucu: hata (ya da None), çakışan kahraman ve yanıta eklenecek dönüş ya da örs özeti.</summary>
public sealed record ActionOutcome(GameActionError Error, Guid? Hero = null, CollectOutcome? Collected = null, AnvilOutcome? Anvil = null,
    BossResult? Boss = null, DoorOutcome? Door = null, IncenseOutcome? Incense = null);

/// <summary>
/// Oyun eylemlerinin ortak akışı (sefer F2-04, envanter F2-05, boss F2-06). Her eylem /sync'teki gibi satır kilidiyle ve
/// state_version ile çalışır; Domain eylemi önce geçen süreyi işler, sonra kuralı (Core'dan) uygular.
/// <para>
/// Yinelenen istek: her eylem bir istek kimliği taşır. Aynı kimlikle gelen ikinci istek, state_version'a bakılmadan,
/// ilk isteğin saklanan yanıtını alır; eylem ikinci kez işlenmez. Aynı kimlik başka bir eylemde kullanılırsa 422.
/// Sürüm tutmazsa (409 stale) yanıt saklanmaz, istemci aynı kimlikle güncel sürümle yeniden deneyebilir. Kural reddi
/// saklanır ve oyun durumuna hiçbir şey yazılmaz.
/// </para>
/// </summary>
public sealed class GameActionRunner
{
    private readonly IGameStore _store;
    private readonly ContentPack _pack;
    private readonly TimeProvider _time;

    public GameActionRunner(IGameStore store, ContentPack pack, TimeProvider time)
    {
        _store = store;
        _pack = pack;
        _time = time;
    }

    /// <summary>Hata kodunun durumu: istek geçersizse 400, kurala takıldıysa 409.</summary>
    public static ActionStatus StatusOf(GameActionError error) => error switch
    {
        GameActionError.UnknownHero or GameActionError.UnknownLayer or GameActionError.UnknownQueue or GameActionError.InvalidTeam
            or GameActionError.InvalidDuration or GameActionError.UnknownItem or GameActionError.WrongSlot
            or GameActionError.UnknownDoorHero => ActionStatus.Invalid,
        _ => ActionStatus.Rejected,
    };

    public async Task<ActionResult> RunAsync(Guid accountId, Guid requestId, string action, long knownVersion,
        Func<GameState, DateTimeOffset, ActionOutcome> apply, CancellationToken ct)
    {
        await using var session = await _store.OpenAsync(accountId, ct);
        if (session == null)
        {
            return new ActionResult(ActionStatus.UnknownAccount, "{}");
        }

        var state = session.State;
        var previous = await session.FindActionAsync(requestId, ct);
        if (previous != null)
        {
            return previous.Action == action
                ? new ActionResult(previous.Status, previous.Body)
                : Error(ActionStatus.RequestIdReused, "request_id_reused", state.Account.StateVersion);
        }

        if (state.Account.StateVersion != knownVersion)
        {
            return Error(ActionStatus.Stale, "stale_state_version", state.Account.StateVersion);
        }

        var now = _time.GetUtcNow();
        var version = state.Account.StateVersion;
        var outcome = apply(state, now);
        if (outcome.Error != GameActionError.None)
        {
            var rejected = Error(StatusOf(outcome.Error), GameSummary.Snake(outcome.Error), version, outcome.Hero);
            await session.RecordOnlyAsync(new StoredAction(requestId, action, rejected.Status, rejected.Body, now), ct);
            return rejected;
        }

        state.Account.BumpStateVersion();
        var body = JsonSerializer.Serialize(GameSummary.Build(state, _pack, now, outcome.Collected, outcome.Anvil, outcome.Boss, outcome.Door, outcome.Incense), GameSummary.Json);
        var current = await session.CommitAsync(new StoredAction(requestId, action, ActionStatus.Ok, body, now), ct);
        return current != null ? Error(ActionStatus.Stale, "stale_state_version", current.Value) : new ActionResult(ActionStatus.Ok, body);
    }

    private static ActionResult Error(ActionStatus status, string error, long version, Guid? hero = null) =>
        new(status, JsonSerializer.Serialize(new ActionError(error, version, hero), GameSummary.Json));
}
