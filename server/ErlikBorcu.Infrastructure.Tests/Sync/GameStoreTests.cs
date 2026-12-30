using ErlikBorcu.Domain.Accounts;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;
using ErlikBorcu.Domain.Seeds;
using ErlikBorcu.Infrastructure.Persistence;
using Hero = ErlikBorcu.Domain.Game.Hero;

namespace ErlikBorcu.Infrastructure.Tests.Sync;

/// <summary>Oyun durumunun PostgreSQL'e yazılıp aynen geri okunması (sefer anlık görüntüsü, kol_seed, bütçe).</summary>
[Trait("Category", "Docker")]
public class GameStoreTests : DatabaseTest
{
    private static readonly DateTimeOffset T0 = SyncScenario.DayStart.AddMinutes(10);

    [Fact]
    public async Task SyncedState_RoundTrips()
    {
        var expected = SyncScenario.Start(T0);
        expected.SyncAfter(600);

        var accountId = await SeedAccountAsync(0x5EED_0000_0000_0001UL);
        await SyncThroughStoreAsync(accountId, T0, start: true);
        await SyncThroughStoreAsync(accountId, T0.AddMinutes(250));
        await SyncThroughStoreAsync(accountId, T0.AddMinutes(600));

        await using var db = Database.Context();
        await using var session = (await new GameStore(db).OpenAsync(accountId, default))!;
        var e = session.State.ExpeditionIn(0)!;
        var q = session.State.Queues[0];
        Assert.Equal(expected.Expedition.MinutesElapsed, e.MinutesElapsed);
        Assert.Equal(expected.Expedition.Kills, e.Kills);
        Assert.Equal(expected.Expedition.Embers, e.Embers);
        Assert.Equal(expected.Expedition.Depth, e.Depth);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(expected.Expedition.Loot), System.Text.Json.JsonSerializer.Serialize(e.Loot));
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(expected.Expedition.Team.Select(m => m with { HeroId = Guid.Empty })),
            System.Text.Json.JsonSerializer.Serialize(e.Team.Select(m => m with { HeroId = Guid.Empty })));
        Assert.Equal((expected.Queue.GameDay, expected.Queue.UsedMinutes, expected.Queue.LastTickMinute, expected.Queue.LastVisitMinute),
            (q.GameDay, q.UsedMinutes, q.LastTickMinute, q.LastVisitMinute));
        Assert.Equal(3, session.State.Account.StateVersion);
        Assert.Equal(T0.AddMinutes(600), session.State.Account.LastSyncedAt);
    }

    [Fact]
    public async Task KolSeed_IsStoredAndReadBack()
    {
        var accountId = await SeedAccountAsync(0xFEDC_BA98_7654_3210UL);

        Assert.Equal(new[] { unchecked((long)0xFEDC_BA98_7654_3210UL).ToString() },
            await Database.QueryAsync($"SELECT kol_seed FROM accounts WHERE id = '{accountId}'"));
        await using var db = Database.Context();
        await using var session = (await new GameStore(db).OpenAsync(accountId, default))!;
        Assert.Equal(0xFEDC_BA98_7654_3210UL, RootSeeds.ToStored(session.State.Account.Kol));
    }

    [Fact]
    public async Task UnknownAccount_IsNull()
    {
        await using var db = Database.Context();
        Assert.Null(await new GameStore(db).OpenAsync(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task Session_NotCommitted_WritesNothing()
    {
        var accountId = await SeedAccountAsync(7);
        await using (var db = Database.Context())
        await using (var session = (await new GameStore(db).OpenAsync(accountId, default))!)
        {
            session.State.Sync(SyncScenario.Pack, T0);
            session.State.Account.BumpStateVersion();
        }

        Assert.Equal(new[] { "0|0" }, await Database.QueryAsync(
            $"SELECT state_version, (SELECT count(*) FROM generations) FROM accounts WHERE id = '{accountId}'"));
    }

    private async Task<Guid> SeedAccountAsync(ulong kol)
    {
        await using var db = Database.Context();
        var account = new Account(Guid.NewGuid(), T0, RootSeeds.KolFromStored(kol));
        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        return account.Id;
    }

    /// <summary>Uç noktanın yaptığını yapar: aç, işle, sürümü artır, yaz. İlk çağrı SyncScenario'daki takımla sefer başlatır.</summary>
    private async Task SyncThroughStoreAsync(Guid accountId, DateTimeOffset now, bool start = false)
    {
        await using var db = Database.Context();
        await using var session = (await new GameStore(db).OpenAsync(accountId, default))!;
        var state = session.State;
        state.Sync(SyncScenario.Pack, now);
        if (start)
        {
            var team = SyncScenario.Pack.Heroes.Take(2).Select(h =>
                (new Hero(Guid.NewGuid(), accountId, state.Generation!.Id, h.Id.Value, h.Name ?? h.Id.Value, h.Class, isStory: false, now),
                    (IReadOnlyList<InventoryItem>)Array.Empty<InventoryItem>())).ToList();
            foreach (var (hero, _) in team)
            {
                db.Heroes.Add(hero);
                state.Heroes.Add(hero);
            }

            Assert.True(state.StartOrdinary(SyncScenario.Pack, 0, SyncScenario.Pack.Layers.OrderBy(l => l.Order).First().Id.Value, team, 3000, 0, now).Accepted);
        }

        state.Account.BumpStateVersion();
        Assert.Null(await session.CommitAsync(default));
    }
}
