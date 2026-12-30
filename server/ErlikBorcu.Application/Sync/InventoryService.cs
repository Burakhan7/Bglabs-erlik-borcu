using ErlikBorcu.Core.Content;
using ErlikBorcu.Domain.Game;

namespace ErlikBorcu.Application.Sync;

/// <summary>
/// Envanter eylemleri (F2-05): kuşan, çıkar, erit, reroll. Eşyaya opak kimlikle başvurulur. Akış (satır kilidi,
/// state_version, yinelenen istek) <see cref="GameActionRunner"/>'da.
/// </summary>
public sealed class InventoryService
{
    public const string EquipAction = "equip";
    public const string UnequipAction = "unequip";
    public const string MeltAction = "melt";
    public const string RerollAction = "reroll";

    private readonly GameActionRunner _runner;
    private readonly ContentPack _pack;

    public InventoryService(GameActionRunner runner, ContentPack pack)
    {
        _runner = runner;
        _pack = pack;
    }

    public Task<ActionResult> EquipAsync(Guid accountId, Guid requestId, long knownVersion, Guid itemId, Guid heroId, ItemSlot slot,
        CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, EquipAction, knownVersion, (state, now) => From(state.Equip(_pack, itemId, heroId, slot, now)), ct);

    public Task<ActionResult> UnequipAsync(Guid accountId, Guid requestId, long knownVersion, Guid itemId, CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, UnequipAction, knownVersion, (state, now) => From(state.Unequip(_pack, itemId, now)), ct);

    public Task<ActionResult> MeltAsync(Guid accountId, Guid requestId, long knownVersion, Guid itemId, CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, MeltAction, knownVersion, (state, now) => From(state.Melt(_pack, itemId, now)), ct);

    public Task<ActionResult> RerollAsync(Guid accountId, Guid requestId, long knownVersion, Guid itemId, CancellationToken ct) =>
        _runner.RunAsync(accountId, requestId, RerollAction, knownVersion, (state, now) => From(state.Reroll(_pack, itemId, now)), ct);

    private static ActionOutcome From(InventoryOutcome outcome) => new(outcome.Error, outcome.ConflictingHero, Anvil: outcome.Anvil);
}
