using ErlikBorcu.Core.Content;
using ErlikBorcu.Domain.Game;

namespace ErlikBorcu.Application.Sync;

/// <summary>
/// Boss oturumu (F2-06): aç, girdi kaydını gönder, bırak. Akış (satır kilidi, state_version, yinelenen istek)
/// <see cref="GameActionRunner"/>'da: aynı istek kimliğiyle ikinci gönderim ilk yanıtı alır, ödül ikinci kez yazılmaz.
/// </summary>
public sealed class BossService
{
    public const string StartAction = "boss_start";
    public const string SubmitAction = "boss_submit";
    public const string AbandonAction = "boss_abandon";

    private readonly GameActionRunner _runner;
    private readonly ContentPack _pack;

    public BossService(GameActionRunner runner, ContentPack pack)
    {
        _runner = runner;
        _pack = pack;
    }

    public Task<ActionResult> StartAsync(Guid accountId, Guid requestId, long knownVersion, IReadOnlyList<Guid> heroIds, string layer,
        CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, StartAction, knownVersion, (state, now) => From(state.StartBoss(_pack, heroIds, layer, now)), ct);

    public Task<ActionResult> SubmitAsync(Guid accountId, Guid requestId, long knownVersion, Guid sessionId, IReadOnlyList<string> log,
        bool claimedVictory, string claimedHash, CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, SubmitAction, knownVersion,
            (state, now) => From(state.SubmitBoss(_pack, sessionId, log, claimedVictory, claimedHash, now)), ct);

    public Task<ActionResult> AbandonAsync(Guid accountId, Guid requestId, long knownVersion, Guid sessionId, CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, AbandonAction, knownVersion, (state, now) => From(state.AbandonBoss(_pack, sessionId, now)), ct);

    private static ActionOutcome From(BossOutcome outcome) => new(outcome.Error, outcome.ConflictingHero, Boss: outcome.Result);
}
