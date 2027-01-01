using ErlikBorcu.Core.Content;
using ErlikBorcu.Domain.Game;

namespace ErlikBorcu.Application.Sync;

/// <summary>
/// Kapı (F2-08): kapıdaki şablon kahramanı al, kadrodaki birinin yerine al ya da geri çevir. Akış (satır kilidi,
/// state_version, yinelenen istek) <see cref="GameActionRunner"/>'da; kurallar Domain'de (<see cref="GameState"/>) ve
/// Core'da (temel sayı, konak yuvası, şablon kahraman).
/// </summary>
public sealed class DoorService
{
    public const string AcceptAction = "door_accept";
    public const string ReplaceAction = "door_replace";
    public const string DeclineAction = "door_decline";

    private readonly GameActionRunner _runner;
    private readonly ContentPack _pack;

    public DoorService(GameActionRunner runner, ContentPack pack)
    {
        _runner = runner;
        _pack = pack;
    }

    public Task<ActionResult> AcceptAsync(Guid accountId, Guid requestId, long knownVersion, Guid doorHeroId, CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, AcceptAction, knownVersion, (state, now) => From(state.AcceptDoorHero(_pack, doorHeroId, now)), ct);

    public Task<ActionResult> ReplaceAsync(Guid accountId, Guid requestId, long knownVersion, Guid doorHeroId, Guid heroId, CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, ReplaceAction, knownVersion,
            (state, now) => From(state.ReplaceWithDoorHero(_pack, doorHeroId, heroId, now)), ct);

    public Task<ActionResult> DeclineAsync(Guid accountId, Guid requestId, long knownVersion, Guid doorHeroId, CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, DeclineAction, knownVersion, (state, now) => From(state.DeclineDoorHero(_pack, doorHeroId, now)), ct);

    private static ActionOutcome From(DoorOutcome outcome) => new(outcome.Error, outcome.ConflictingHero, Door: outcome);
}
