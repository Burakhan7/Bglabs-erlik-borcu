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
            session.State.Sync(SyncScenario.Pack, T0, SyncScenario.Heir);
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
        state.Sync(SyncScenario.Pack, now, SyncScenario.Heir);
        if (start)
        {
            Assert.True(state.StartOrdinary(SyncScenario.Pack, 0, state.Heroes.Take(2).Select(h => h.Id).ToArray(), SyncScenario.FirstLayer, 1440, now)
                .Accepted);
        }

        state.Account.BumpStateVersion();
        Assert.Null(await session.CommitAsync(null, default));
    }
}

/// <summary>Derin sefer, ölüm, karar ve yinelenen istek kaydının PostgreSQL'e yazılıp geri okunması.</summary>
[Trait("Category", "Docker")]
public class ExpeditionStoreTests : DatabaseTest
{
    private static readonly DateTimeOffset T0 = SyncScenario.DayStart.AddMinutes(10);

    private static string Layer => SyncScenario.FirstLayer;

    [Fact]
    public async Task DeepDeathAndBurial_RoundTrip()
    {
        // Ölen ilk kol_seed'i Domain'de bul, aynı akışı depo üzerinden oyna.
        var kol = Enumerable.Range(1, 2000).Select(k => (ulong)k).First(k =>
        {
            var s = new GameState(new Account(Guid.NewGuid(), T0, RootSeeds.KolFromStored(k)), new GameRecords());
            s.Sync(SyncScenario.Pack, T0, SyncScenario.Heir);
            s.StartDeep(SyncScenario.Pack, new[] { s.Heroes[0].Id }, Layer, DeepTelling.Lie, T0);
            return s.Collect(SyncScenario.Pack, CollectKind.Deep, null, T0.AddMinutes(120)).Fallen != null;
        });
        var accountId = await SeedAccountAsync(kol);

        await ActAsync(accountId, T0, s => s.Sync(SyncScenario.Pack, T0, SyncScenario.Heir));
        await ActAsync(accountId, T0, s => Assert.True(s.StartDeep(SyncScenario.Pack, new[] { s.Heroes[0].Id }, Layer, DeepTelling.Lie, T0).Accepted));
        Assert.Equal(new[] { "1|22" }, await Database.QueryAsync(
            $"SELECT (SELECT count(*) FROM deep_expeditions WHERE account_id = '{accountId}'), value FROM karalik WHERE account_id = '{accountId}'"));

        Guid fallen = default;
        await ActAsync(accountId, T0.AddMinutes(120), s =>
        {
            var c = s.Collect(SyncScenario.Pack, CollectKind.Deep, null, T0.AddMinutes(120));
            fallen = c.Fallen!.Value;
        });
        Assert.Equal(new[] { $"0|4|{Layer}" }, await Database.QueryAsync(
            $"SELECT (SELECT count(*) FROM deep_expeditions), status, fallen_layer_id FROM heroes WHERE id = '{fallen}'"));

        await ActAsync(accountId, T0.AddMinutes(130), s => Assert.True(s.DecideDeath(SyncScenario.Pack, fallen, DeathDecision.Bury, T0.AddMinutes(130)).Accepted));
        Assert.Equal(new[] { "2|19|1|1" }, await Database.QueryAsync($"""
            SELECT h.status, k.value, (SELECT count(*) FROM graveyard WHERE hero_id = h.id), (SELECT count(*) FROM karalik_log WHERE event = 1)
            FROM heroes h JOIN karalik k ON k.generation_id = h.generation_id WHERE h.id = '{fallen}'
            """));
    }

    [Fact]
    public async Task CollectedItems_AreStoredWithOpaqueIds()
    {
        var accountId = await SeedAccountAsync(31);
        await ActAsync(accountId, T0, s =>
        {
            s.Sync(SyncScenario.Pack, T0, SyncScenario.Heir);
            Assert.True(s.StartOrdinary(SyncScenario.Pack, 0, s.Heroes.Select(h => h.Id).ToArray(), Layer, 600, T0).Accepted);
        });
        IReadOnlyList<InventoryItem> items = Array.Empty<InventoryItem>();
        await ActAsync(accountId, T0.AddMinutes(600), s => items = s.Collect(SyncScenario.Pack, CollectKind.Ordinary, 0, T0.AddMinutes(600)).Items);

        Assert.NotEmpty(items);
        var rows = await Database.QueryAsync($"SELECT id, instance_id FROM items WHERE account_id = '{accountId}' ORDER BY created_at, instance_id");
        Assert.Equal(items.Select(i => i.Id.ToString()).Order(), rows.Select(r => r.Split('|')[0]).Order());
        Assert.Equal(new[] { "0" }, await Database.QueryAsync($"SELECT count(*) FROM ordinary_expeditions WHERE account_id = '{accountId}'"));
    }

    [Fact]
    public async Task StoredAction_IsFoundAgain_AndRejectionWritesOnlyTheRecord()
    {
        var accountId = await SeedAccountAsync(5);
        await ActAsync(accountId, T0, s => s.Sync(SyncScenario.Pack, T0, SyncScenario.Heir));
        var request = Guid.NewGuid();

        await using (var db = Database.Context())
        await using (var session = (await new GameStore(db).OpenAsync(accountId, default))!)
        {
            session.State.Sync(SyncScenario.Pack, T0.AddHours(1));
            await session.RecordOnlyAsync(new ErlikBorcu.Application.Sync.StoredAction(request, "start_deep",
                ErlikBorcu.Application.Sync.ActionStatus.Rejected, """{"error":"deep_slot_occupied","state_version":1}""", T0.AddHours(1)), default);
        }

        await using (var db = Database.Context())
        await using (var session = (await new GameStore(db).OpenAsync(accountId, default))!)
        {
            var found = await session.FindActionAsync(request, default);
            Assert.Equal(("start_deep", ErlikBorcu.Application.Sync.ActionStatus.Rejected), (found!.Action, found.Status));
            Assert.Contains("deep_slot_occupied", found.Body);
            // Ret yalnızca kaydı yazdı: süre işlenmedi, sürüm aynı.
            Assert.Equal(1, session.State.Account.StateVersion);
            Assert.Equal(T0, session.State.Account.LastSyncedAt);
        }
    }

    private async Task<Guid> SeedAccountAsync(ulong kol)
    {
        await using var db = Database.Context();
        var account = new Account(Guid.NewGuid(), T0, RootSeeds.KolFromStored(kol));
        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        return account.Id;
    }

    private async Task ActAsync(Guid accountId, DateTimeOffset now, Action<GameState> act)
    {
        await using var db = Database.Context();
        await using var session = (await new GameStore(db).OpenAsync(accountId, default))!;
        act(session.State);
        session.State.Account.BumpStateVersion();
        Assert.Null(await session.CommitAsync(null, default));
    }
}
