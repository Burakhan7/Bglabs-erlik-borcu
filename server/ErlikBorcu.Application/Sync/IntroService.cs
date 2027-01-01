using ErlikBorcu.Core.Content;
using ErlikBorcu.Domain.Game;

namespace ErlikBorcu.Application.Sync;

/// <summary>
/// Giriş (F3-04): istemcinin niyeti adım makinesine iletilir. Akış (satır kilidi, state_version, yinelenen istek)
/// <see cref="GameActionRunner"/>'da; adımlar ve kurallar Domain'de (<see cref="GameState.AdvanceIntro"/>, yazan
/// <c>IntroRules</c>), öğretici seferin savaşı ve ganimeti Core'da.
/// </summary>
public sealed class IntroService
{
    public const string AdvanceAction = "intro_advance";

    private readonly GameActionRunner _runner;
    private readonly ContentPack _pack;

    public IntroService(GameActionRunner runner, ContentPack pack)
    {
        _runner = runner;
        _pack = pack;
    }

    /// <summary>İstekteki niyet (snake_case); bilinmiyorsa null.</summary>
    public static IntroIntent? ParseIntent(string? intent) =>
        Enum.GetValues<IntroIntent>().Cast<IntroIntent?>().FirstOrDefault(i => GameSummary.Snake(i!.Value) == intent);

    public Task<ActionResult> AdvanceAsync(Guid accountId, Guid requestId, long knownVersion, IntroIntent intent, CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, AdvanceAction, knownVersion, (state, now) =>
        {
            var outcome = state.AdvanceIntro(_pack, intent, now);
            return new ActionOutcome(outcome.Error, Collected: outcome.Collected);
        }, ct);
}
