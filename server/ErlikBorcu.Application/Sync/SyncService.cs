using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;

namespace ErlikBorcu.Application.Sync;

public enum SyncStatus
{
    Ok,
    Conflict,
    UnknownAccount,
}

public sealed record SyncResult(SyncStatus Status, SyncResponse? Response, long? CurrentVersion);

/// <summary>
/// POST /sync. Sunucu karar verir: istemci yalnızca bildiği state_version'ı gönderir. Son işlenen andan şimdiye kadar
/// geçen süre sunucu saatiyle (<see cref="TimeProvider"/>) bulunur ve <see cref="GameState.Sync"/> ile Core'da işlenir.
/// </summary>
public sealed class SyncService
{
    /// <summary>Bekleyen ölüm kararı varken açılmayan eylemler.</summary>
    public static readonly IReadOnlyList<string> DeathDecisionLocks = new[] { "start_deep" };

    private readonly IGameStore _store;
    private readonly ContentPack _pack;
    private readonly TimeProvider _time;

    public SyncService(IGameStore store, ContentPack pack, TimeProvider time)
    {
        _store = store;
        _pack = pack;
        _time = time;
    }

    public async Task<SyncResult> SyncAsync(Guid accountId, long knownStateVersion, CancellationToken cancellationToken)
    {
        await using var session = await _store.OpenAsync(accountId, cancellationToken);
        if (session == null)
        {
            return new SyncResult(SyncStatus.UnknownAccount, null, null);
        }

        var state = session.State;
        if (state.Account.StateVersion != knownStateVersion)
        {
            return new SyncResult(SyncStatus.Conflict, null, state.Account.StateVersion);
        }

        var now = _time.GetUtcNow();
        var outcome = state.Sync(_pack, now);
        state.Account.BumpStateVersion();
        var current = await session.CommitAsync(cancellationToken);
        if (current != null)
        {
            return new SyncResult(SyncStatus.Conflict, null, current);
        }

        return new SyncResult(SyncStatus.Ok, Summarize(state, outcome, now), state.Account.StateVersion);
    }

    private SyncResponse Summarize(GameState state, SyncOutcome outcome, DateTimeOffset now)
    {
        var generation = state.Generation!;
        var tier = state.Tier ?? BlackeningTier.Er;
        var nowSeconds = now.ToUnixTimeSeconds();
        var day = GameDay.FromUtcSeconds(nowSeconds);
        var resources = state.Resources!;
        var lamp = state.WellLampAt(now);
        var processed = outcome.Queues.ToDictionary(q => q.QueueIndex, q => q.MinutesProcessed);
        var pending = state.PendingDeaths.Select(h => h.Id).ToArray();

        return new SyncResponse(
            state.Account.StateVersion,
            now,
            _pack.ContentVersion,
            day.Number,
            DateTimeOffset.FromUnixTimeSeconds(new GameDay(day.Number + 1).StartUtcSeconds),
            new GenerationView(generation.Number, generation.HeirName, generation.Embers, generation.DescentNumber),
            new KaralikView(Snake(tier), Snake(BlackeningTiers.AddressOf(tier)), Snake(BlackeningTiers.MirrorOf(tier))),
            new WellLampView(lamp, resources.WellLampPermanent, resources.WellLampPermanent ? null : resources.WellLampUntil,
                ExpeditionQueue.OfflineCap(lamp)),
            state.Queues.Select(q => new QueueView(q.QueueIndex,
                ExpeditionQueue.DailyBudgetMinutes - (q.GameDay == day.Number ? q.UsedMinutes : 0),
                processed.GetValueOrDefault(q.QueueIndex),
                Expedition(state.ExpeditionIn(q.QueueIndex)))).ToArray(),
            new LocksView(pending.Length > 0, pending, pending.Length > 0 ? DeathDecisionLocks : Array.Empty<string>()));
    }

    private static ExpeditionView? Expedition(OrdinaryExpedition? e) => e == null
        ? null
        : new ExpeditionView(e.LayerId, e.Team.Select(m => m.HeroId).ToArray(), e.EffectiveMinutes, e.MinutesElapsed, e.IsFinished,
            e.IsDefeated, e.Depth, e.Kills, e.Embers,
            e.Loot.Select(i => new LootView(i.BaseItemId, Snake(i.Slot), Snake(i.Rarity),
                i.Affixes.Select(a => new AffixView(a.AffixId, a.ValueRaw)).ToArray(), i.SetId)).ToArray());

    internal static string Snake<T>(T value)
        where T : struct, Enum => System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());
}
