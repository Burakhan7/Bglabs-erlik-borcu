using System.Text.Json;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;

namespace ErlikBorcu.Application.Sync;

/// <summary>Bir eylemin HTTP'den bağımsız sonucu: durum ve JSON gövdesi (saklanan yanıtla birebir aynı).</summary>
public sealed record ActionResult(ActionStatus Status, string Body);

/// <summary>
/// Sefer eylemleri: sıradan ve derin sefer başlatma, dönüşü toplama, ölüm kararı. Her eylem /sync'teki gibi satır
/// kilidiyle ve state_version ile çalışır, önce geçen süreyi işler, sonra Domain'i (o da Core'u) çağırır.
/// <para>
/// Yinelenen istek: her eylem bir istek kimliği taşır. Aynı kimlikle gelen ikinci istek, state_version'a bakılmadan,
/// ilk isteğin saklanan yanıtını alır; eylem ikinci kez işlenmez. Sürüm tutmazsa (409 stale) yanıt saklanmaz, istemci
/// aynı kimlikle güncel sürümle yeniden deneyebilir.
/// </para>
/// </summary>
public sealed class ExpeditionService
{
    public const string StartOrdinaryAction = "start_ordinary";
    public const string StartDeepAction = "start_deep";
    public const string CollectAction = "collect";
    public const string DeathDecisionAction = "death_decision";

    private readonly IGameStore _store;
    private readonly ContentPack _pack;
    private readonly TimeProvider _time;

    public ExpeditionService(IGameStore store, ContentPack pack, TimeProvider time)
    {
        _store = store;
        _pack = pack;
        _time = time;
    }

    public Task<ActionResult> StartOrdinaryAsync(Guid accountId, Guid requestId, long knownVersion, int queueIndex, IReadOnlyList<Guid> heroIds,
        string layer, int durationMinutes, CancellationToken ct) =>
        RunAsync(accountId, requestId, StartOrdinaryAction, knownVersion,
            (state, now) => From(state.StartOrdinary(_pack, queueIndex, heroIds, layer, durationMinutes, now)), ct);

    public Task<ActionResult> StartDeepAsync(Guid accountId, Guid requestId, long knownVersion, IReadOnlyList<Guid> heroIds, string layer,
        DeepTelling telling, CancellationToken ct) =>
        RunAsync(accountId, requestId, StartDeepAction, knownVersion, (state, now) => From(state.StartDeep(_pack, heroIds, layer, telling, now)), ct);

    public Task<ActionResult> CollectAsync(Guid accountId, Guid requestId, long knownVersion, CollectKind kind, int? queueIndex,
        CancellationToken ct) =>
        RunAsync(accountId, requestId, CollectAction, knownVersion, (state, now) =>
        {
            var outcome = state.Collect(_pack, kind, queueIndex, now);
            return (outcome.Error, null, outcome.Accepted ? outcome : null);
        }, ct);

    public Task<ActionResult> DecideDeathAsync(Guid accountId, Guid requestId, long knownVersion, Guid heroId, DeathDecision decision,
        CancellationToken ct) =>
        RunAsync(accountId, requestId, DeathDecisionAction, knownVersion, (state, now) => From(state.DecideDeath(_pack, heroId, decision, now)), ct);

    /// <summary>Hata kodunun durumu: istek geçersizse 400, kurala takıldıysa 409.</summary>
    public static ActionStatus StatusOf(GameActionError error) => error switch
    {
        GameActionError.UnknownHero or GameActionError.UnknownLayer or GameActionError.UnknownQueue or GameActionError.InvalidTeam
            or GameActionError.InvalidDuration => ActionStatus.Invalid,
        _ => ActionStatus.Rejected,
    };

    private static (GameActionError, Guid?, CollectOutcome?) From(StartOutcome outcome) => (outcome.Error, outcome.ConflictingHero, null);

    private async Task<ActionResult> RunAsync(Guid accountId, Guid requestId, string action, long knownVersion,
        Func<GameState, DateTimeOffset, (GameActionError Error, Guid? Hero, CollectOutcome? Collected)> apply, CancellationToken ct)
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
        var (error, hero, collected) = apply(state, now);
        if (error != GameActionError.None)
        {
            var rejected = Error(StatusOf(error), GameSummary.Snake(error), version, hero);
            await session.RecordOnlyAsync(new StoredAction(requestId, action, rejected.Status, rejected.Body, now), ct);
            return rejected;
        }

        state.Account.BumpStateVersion();
        var body = JsonSerializer.Serialize(GameSummary.Build(state, _pack, now, collected), GameSummary.Json);
        var current = await session.CommitAsync(new StoredAction(requestId, action, ActionStatus.Ok, body, now), ct);
        return current != null ? Error(ActionStatus.Stale, "stale_state_version", current.Value) : new ActionResult(ActionStatus.Ok, body);
    }

    private static ActionResult Error(ActionStatus status, string error, long version, Guid? hero = null) =>
        new(status, JsonSerializer.Serialize(new ActionError(error, version, hero), GameSummary.Json));
}
