using System.Text.Json;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;

namespace ErlikBorcu.Application.Sync;

/// <summary>Oyun durumunun istemciye giden özeti (<see cref="SyncResponse"/>). Domain varlıkları burada DTO'ya çevrilir.</summary>
public static class GameSummary
{
    /// <summary>Yanıt gövdesi: snake_case (Api'nin JSON ayarıyla aynı). Saklanan eylem yanıtları da bununla yazılır.</summary>
    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>Bekleyen ölüm kararı varken açılmayan eylemler.</summary>
    public static readonly IReadOnlyList<string> DeathDecisionLocks = new[] { "start_deep" };

    public static SyncResponse Build(GameState state, ContentPack pack, DateTimeOffset now, CollectOutcome? collected = null,
        AnvilOutcome? anvil = null)
    {
        var generation = state.Generation!;
        var tier = state.Tier ?? BlackeningTier.Er;
        var day = GameDay.FromUtcSeconds(now.ToUnixTimeSeconds());
        var resources = state.Resources!;
        var lamp = state.WellLampAt(now);
        var processed = state.LastSync?.Queues.ToDictionary(q => q.QueueIndex, q => q.MinutesProcessed) ?? new Dictionary<int, long>();
        var pending = state.PendingDeaths.Select(h => h.Id).ToArray();

        return new SyncResponse(
            state.Account.StateVersion,
            now,
            pack.ContentVersion,
            day.Number,
            DateTimeOffset.FromUnixTimeSeconds(new GameDay(day.Number + 1).StartUtcSeconds),
            new GenerationView(generation.Number, generation.HeirName, generation.Embers, generation.DescentNumber, state.EmberMultiplier.Raw),
            new KaralikView(Snake(tier), Snake(BlackeningTiers.AddressOf(tier)), Snake(BlackeningTiers.MirrorOf(tier))),
            new WellLampView(lamp, resources.WellLampPermanent, resources.WellLampPermanent ? null : resources.WellLampUntil,
                ExpeditionQueue.OfflineCap(lamp)),
            state.Heroes.Where(h => !h.IsGone).Select(h => new HeroView(h.Id, h.Name, Snake(h.Class), Snake(h.Status), h.Trust, h.IsStory)).ToArray(),
            state.Items.Select(Item).ToArray(),
            state.Queues.Select(q => new QueueView(q.QueueIndex,
                ExpeditionQueue.DailyBudgetMinutes - (q.GameDay == day.Number ? q.UsedMinutes : 0),
                processed.GetValueOrDefault(q.QueueIndex),
                Expedition(state.ExpeditionIn(q.QueueIndex)))).ToArray(),
            Deep(state, pack, now),
            new LocksView(pending.Length > 0, pending, pending.Length > 0 ? DeathDecisionLocks : Array.Empty<string>()),
            collected == null
                ? null
                : new CollectedView(Snake(collected.Kind), collected.QueueIndex, collected.Defeated, collected.Embers,
                    collected.Items.Select(Item).ToArray(), collected.Returned.Select(r => new HeroReturnView(r.HeroId, Snake(r.Status))).ToArray(),
                    collected.Fallen),
            anvil == null
                ? null
                : new AnvilView(Snake(anvil.Action), anvil.ItemId, anvil.EmbersGained, anvil.EmbersSpent,
                    anvil.Result == null ? null : Item(anvil.Result)));
    }

    public static string Snake<T>(T value)
        where T : struct, Enum => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    private static ItemView Item(InventoryItem i) =>
        new(i.Id, i.BaseItemId, Snake(i.Slot), Snake(i.Rarity), i.Affixes.Select(a => new AffixView(a.AffixId, a.ValueRaw)).ToArray(), i.SetId,
            i.EquippedHeroId, i.IsHeirloom);

    private static LootView Loot(ItemSnapshot i) =>
        new(i.BaseItemId, Snake(i.Slot), Snake(i.Rarity), i.Affixes.Select(a => new AffixView(a.AffixId, a.ValueRaw)).ToArray(), i.SetId);

    private static ExpeditionView? Expedition(OrdinaryExpedition? e) => e == null
        ? null
        : new ExpeditionView(e.LayerId, e.Team.Select(m => m.HeroId).ToArray(), e.EffectiveMinutes, e.MinutesElapsed, e.IsFinished,
            e.IsDefeated, e.Depth, e.Kills, e.Embers, e.Loot.Select(Loot).ToArray());

    private static DeepView? Deep(GameState state, ContentPack pack, DateTimeOffset now)
    {
        var deep = state.Deep;
        if (deep == null)
        {
            return null;
        }

        var (slot, progress) = state.DeepAt(pack, now);
        return new DeepView(deep.LayerId, deep.Team.Select(m => m.HeroId).ToArray(), Snake(deep.Telling), DeepRules.DurationMinutes,
            progress!.MinutesElapsed, slot.IsFinished(Math.Max(now.ToUnixTimeSeconds(), slot.StartMinute * 60)),
            DateTimeOffset.FromUnixTimeSeconds((deep.StartMinute + DeepRules.DurationMinutes) * 60), progress.Depth.BasisPoints, progress.Kills,
            progress.Embers, progress.Loot.Select(i => Loot(ItemSnapshot.From(i))).ToArray());
    }
}
