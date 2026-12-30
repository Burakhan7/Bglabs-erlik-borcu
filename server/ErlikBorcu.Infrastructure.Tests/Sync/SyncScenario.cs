using System.Text.Json;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Determinism;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Domain.Accounts;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;
using ErlikBorcu.Domain.Game.Rules;
using ErlikBorcu.Domain.Seeds;
using Hero = ErlikBorcu.Domain.Game.Hero;

namespace ErlikBorcu.Infrastructure.Tests.Sync;

/// <summary>
/// Veritabanısız /sync senaryosu: sabit kol_seed'li hesap, ilk sync ve bir sıradan sefer. Zaman yalnızca
/// <see cref="At"/> ile ilerler (sahte saat).
/// </summary>
internal sealed class SyncScenario
{
    public static readonly ContentPack Pack = DeterminismSuite.LoadPack();

    /// <summary>Bir oyun gününün başı: 01:00 UTC (04:00 TR).</summary>
    public static readonly DateTimeOffset DayStart = DateTimeOffset.FromUnixTimeSeconds(new GameDay(20_454).StartUtcSeconds);

    private static readonly Guid AccountId = Guid.Parse("0f7b3c3e-6c55-4b7e-9a51-1f1f2a4d0e01");
    private static readonly Guid[] HeroIds = { Guid.Parse("8d0e1c52-1b0c-4a8c-8f53-61d5b0c3a001"), Guid.Parse("8d0e1c52-1b0c-4a8c-8f53-61d5b0c3a002") };

    private SyncScenario(GameState state, DateTimeOffset now)
    {
        State = state;
        Now = now;
    }

    public GameState State { get; }

    public DateTimeOffset Now { get; private set; }

    public OrdinaryExpedition Expedition => State.ExpeditionIn(0)!;

    public DailyBudget Queue => State.Queues[0];

    /// <summary>İlk sync <paramref name="start"/>'ta, aynı anda <paramref name="duration"/> dakikalık sefer başlar.</summary>
    public static SyncScenario Start(DateTimeOffset start, int duration = 3000, ulong kol = 0x5EED_0000_0000_0001UL, bool wellLamp = false)
    {
        var state = new GameState(new Account(AccountId, start, RootSeeds.KolFromStored(kol)), null, null, null,
            Array.Empty<DailyBudget>(), Array.Empty<OrdinaryExpedition>(), Array.Empty<Hero>());
        state.Sync(Pack, start);
        if (wellLamp)
        {
            state.Resources!.GrantPermanentWellLamp();
        }

        var team = Pack.Heroes.Take(2).Select((h, i) =>
            (new Hero(HeroIds[i], AccountId, state.Generation!.Id, h.Id.Value, h.Name ?? h.Id.Value, h.Class, isStory: false, start), (IReadOnlyList<InventoryItem>)Array.Empty<InventoryItem>()))
            .ToList();
        state.Heroes.AddRange(team.Select(t => t.Item1));
        var started = state.StartOrdinary(Pack, 0, Pack.Layers.OrderBy(l => l.Order).First().Id.Value, team, duration, 0, start);
        Assert.True(started.Accepted, started.Error.ToString());
        return new SyncScenario(state, start);
    }

    /// <summary>Saat <paramref name="minutes"/> dakika ilerler ve sync olur; işlenen dakikayı döner.</summary>
    public long SyncAfter(int minutes) => SyncAt(Now.AddMinutes(minutes));

    public long SyncAt(DateTimeOffset at)
    {
        Now = at;
        return State.Sync(Pack, at).Queues.Single().MinutesProcessed;
    }

    /// <summary>Sync'in yazdığı her şey: sefer satırı ve kuyruk bütçesi.</summary>
    public string Snapshot()
    {
        var e = Expedition;
        var q = Queue;
        return JsonSerializer.Serialize(new
        {
            e.MinutesElapsed, e.Kills, e.Embers, e.Depth, e.Loot, e.EffectiveMinutes,
            q.GameDay, q.UsedMinutes, q.LastTickMinute, q.LastVisitMinute,
        });
    }
}
