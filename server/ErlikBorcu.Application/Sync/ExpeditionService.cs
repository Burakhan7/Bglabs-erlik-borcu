using ErlikBorcu.Core.Content;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;

namespace ErlikBorcu.Application.Sync;

/// <summary>
/// Sefer eylemleri (F2-04): sıradan ve derin sefer başlatma, dönüşü toplama, ölüm kararı. Akış (satır kilidi,
/// state_version, yinelenen istek) <see cref="GameActionRunner"/>'da.
/// </summary>
public sealed class ExpeditionService
{
    public const string StartOrdinaryAction = "start_ordinary";
    public const string StartDeepAction = "start_deep";
    public const string CollectAction = "collect";
    public const string DeathDecisionAction = "death_decision";
    public const string IncenseAction = "use_incense";

    private readonly GameActionRunner _runner;
    private readonly ContentPack _pack;

    public ExpeditionService(GameActionRunner runner, ContentPack pack)
    {
        _runner = runner;
        _pack = pack;
    }

    public Task<ActionResult> StartOrdinaryAsync(Guid accountId, Guid requestId, long knownVersion, int queueIndex, IReadOnlyList<Guid> heroIds,
        string layer, int durationMinutes, CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, StartOrdinaryAction, knownVersion,
            (state, now) => From(state.StartOrdinary(_pack, queueIndex, heroIds, layer, durationMinutes, now)), ct);

    public Task<ActionResult> StartDeepAsync(Guid accountId, Guid requestId, long knownVersion, IReadOnlyList<Guid> heroIds, string layer,
        DeepTelling telling, CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, StartDeepAction, knownVersion,
            (state, now) => From(state.StartDeep(_pack, heroIds, layer, telling, now)), ct);

    public Task<ActionResult> CollectAsync(Guid accountId, Guid requestId, long knownVersion, CollectKind kind, int? queueIndex,
        CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, CollectAction, knownVersion, (state, now) =>
        {
            var outcome = state.Collect(_pack, kind, queueIndex, now);
            return new ActionOutcome(outcome.Error, Collected: outcome.Accepted ? outcome : null);
        }, ct);

    public Task<ActionResult> DecideDeathAsync(Guid accountId, Guid requestId, long knownVersion, Guid heroId, DeathDecision decision,
        CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, DeathDecisionAction, knownVersion,
            (state, now) => From(state.DecideDeath(_pack, heroId, decision, now)), ct);

    /// <summary>Yol Tütsüsü (F3-05): kuyruktaki süren sıradan seferin 120 dakikasını (ya da kalanını) anında tamamlar.</summary>
    public Task<ActionResult> UseIncenseAsync(Guid accountId, Guid requestId, long knownVersion, int queueIndex, CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, IncenseAction, knownVersion, (state, now) =>
        {
            var outcome = state.UseIncense(_pack, queueIndex, now);
            return new ActionOutcome(outcome.Error, Incense: outcome.Accepted ? outcome : null);
        }, ct);

    private static ActionOutcome From(StartOutcome outcome) => new(outcome.Error, outcome.ConflictingHero);
}
