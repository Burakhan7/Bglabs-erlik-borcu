using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using ErlikBorcu.Api.Tests.Auth;
using ErlikBorcu.Application.Sync;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Rules;
using ErlikBorcu.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Hero = ErlikBorcu.Domain.Game.Hero;

namespace ErlikBorcu.Api.Tests.Sync;

/// <summary>
/// POST /sync uçtan uca: gerçek PostgreSQL, sahte saat (<see cref="TestApi.Time"/>). Sefer, F2-04'ün başlatma ucu
/// gelene kadar Domain üzerinden (GameState.StartOrdinary) aynı depoyla başlatılır.
/// </summary>
[Trait("Category", "Docker")]
public sealed class SyncApiTests : IAsyncLifetime
{
    /// <summary>Bir oyun gününün 01:10 UTC'si; gelecekte, çünkü sahte saat geri gidemez.</summary>
    private static readonly DateTimeOffset T0 = DateTimeOffset.FromUnixTimeSeconds(new GameDay(30_000).StartUtcSeconds).AddMinutes(10);

    private string _admin = "";
    private string _database = "";
    private TestApi _api = null!;
    private HttpClient _client = null!;

    private string ConnectionString => new NpgsqlConnectionStringBuilder(_admin) { Database = _database }.ConnectionString;

    public async Task InitializeAsync()
    {
        _admin = AuthApiPostgresTests.AdminConnectionString();
        _database = "erlik_test_" + Guid.NewGuid().ToString("N");
        await ExecuteAsync(_admin, $"CREATE DATABASE \"{_database}\"");
        try
        {
            _api = new TestApi(ConnectionString);
            _api.Time.SetUtcNow(T0);
            _client = _api.CreateClient();
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        _api?.Dispose();
        NpgsqlConnection.ClearAllPools();
        await ExecuteAsync(_admin, $"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)");
    }

    [Fact]
    public async Task Sync_WithoutJwt_Is401()
    {
        using var response = await _client.PostJson("/sync", new { state_version = 0 });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Sync_WithoutStateVersion_Is400()
    {
        var player = await RegisterAsync();
        using var response = await player.SendAsync(new { });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("state_version_required", (await response.Read<ErrorBody>()).Error);
    }

    [Fact]
    public async Task FirstSync_StartsTheGame_AndReturnsNewVersion()
    {
        var player = await RegisterAsync();

        var body = await player.SyncAsync(0);

        Assert.Equal(1, body["state_version"]!.GetValue<long>());
        Assert.Equal(1, body["generation"]!["number"]!.GetValue<int>());
        Assert.Equal("er", body["karalik"]!["tier"]!.GetValue<string>());
        Assert.Equal("er", body["karalik"]!["address"]!.GetValue<string>());
        Assert.Equal("own_face", body["karalik"]!["mirror"]!.GetValue<string>());
        Assert.Equal(720, body["well_lamp"]!["offline_cap_minutes"]!.GetValue<int>());
        var queue = Assert.Single(body["queues"]!.AsArray());
        Assert.Equal(1440, queue!["budget_remaining_minutes"]!.GetValue<long>());
        Assert.Null(queue["expedition"]);
        Assert.Equal(T0, body["server_time"]!.GetValue<DateTimeOffset>());
        Assert.Equal(T0.AddMinutes(-10).AddDays(1), body["next_day_starts_at"]!.GetValue<DateTimeOffset>());
    }

    [Fact]
    public async Task StaleStateVersion_Is409WithCurrentVersion_AndWritesNothing()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        var version = await StartExpeditionAsync(player.AccountId);
        _api.Time.Advance(TimeSpan.FromHours(2));
        var before = await DumpAsync(player.AccountId);

        using var stale = await player.SendAsync(new { state_version = version - 1 });

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(version, (await stale.Content.ReadFromJsonAsync<JsonObject>())!["state_version"]!.GetValue<long>());
        Assert.Equal(before, await DumpAsync(player.AccountId));

        // Güncel sürümle aynı iki saat işlenir.
        var body = await player.SyncAsync(version);
        Assert.Equal(120, Queue(body)["minutes_processed"]!.GetValue<long>());
    }

    [Fact]
    public async Task ConcurrentSyncs_OnlyOneWrites()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        var version = await StartExpeditionAsync(player.AccountId);
        _api.Time.Advance(TimeSpan.FromHours(3));

        await player.RefreshAsync();
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => player.SendAsync(new { state_version = version }, refresh: false)));
        try
        {
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
            foreach (var conflict in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
            {
                Assert.Equal(version + 1, (await conflict.Content.ReadFromJsonAsync<JsonObject>())!["state_version"]!.GetValue<long>());
            }
        }
        finally
        {
            foreach (var r in responses)
            {
                r.Dispose();
            }
        }

        Assert.Equal($"{version + 1}|180", (await DumpAsync(player.AccountId)).Split('/')[0]);
    }

    [Fact]
    public async Task OfflineCap_12Hours_And24WithWellLamp()
    {
        var plain = await RegisterAsync();
        var lamp = await RegisterAsync();
        await plain.SyncAsync(0);
        await lamp.SyncAsync(0);
        var plainVersion = await StartExpeditionAsync(plain.AccountId);
        var lampVersion = await StartExpeditionAsync(lamp.AccountId);
        await ExecuteAsync(ConnectionString, $"UPDATE account_resources SET well_lamp_permanent = true WHERE account_id = '{lamp.AccountId}'");

        _api.Time.Advance(TimeSpan.FromHours(30));

        var p = await plain.SyncAsync(plainVersion);
        var l = await lamp.SyncAsync(lampVersion);
        Assert.Equal(720, Queue(p)["minutes_processed"]!.GetValue<long>());
        Assert.Equal(1440, Queue(l)["minutes_processed"]!.GetValue<long>());
        Assert.Equal(1440, l["well_lamp"]!["offline_cap_minutes"]!.GetValue<int>());
        Assert.Equal(1440, Queue(l)["expedition"]!["minutes_elapsed"]!.GetValue<int>());
    }

    [Fact]
    public async Task DayRollover_ResetsTheBudgetAt0100Utc()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        var version = await StartExpeditionAsync(player.AccountId);

        _api.Time.SetUtcNow(T0.AddMinutes(-10).AddDays(1).AddMinutes(-1)); // ertesi 00:59 UTC
        var before = await player.SyncAsync(version);
        _api.Time.Advance(TimeSpan.FromMinutes(2)); // 01:01 UTC
        var after = await player.SyncAsync(version + 1);

        // 01:10'dan ertesi 00:59'a 23 saat 49 dakika: 12 saatlik sınır yüzünden 720 dakika işlendi, o günün bütçesinden düştü.
        Assert.Equal(720, Queue(before)["minutes_processed"]!.GetValue<long>());
        Assert.Equal(720, Queue(before)["budget_remaining_minutes"]!.GetValue<long>());
        // 00:59-01:00 eski güne, 01:00-01:01 yeni güne: yeni günün bütçesi 1 dakika eksik.
        Assert.Equal(2, Queue(after)["minutes_processed"]!.GetValue<long>());
        Assert.Equal(before["game_day"]!.GetValue<long>() + 1, after["game_day"]!.GetValue<long>());
        Assert.Equal(1439, Queue(after)["budget_remaining_minutes"]!.GetValue<long>());
    }

    [Fact]
    public async Task SplitRule_OneSyncOrManySmall_SameResult()
    {
        var whole = await RegisterAsync();
        var split = await RegisterAsync();
        await ExecuteAsync(ConnectionString, $"UPDATE accounts SET kol_seed = (SELECT kol_seed FROM accounts WHERE id = '{whole.AccountId}') WHERE id = '{split.AccountId}'");
        await whole.SyncAsync(0);
        await split.SyncAsync(0);
        var wholeVersion = await StartExpeditionAsync(whole.AccountId);
        var splitVersion = await StartExpeditionAsync(split.AccountId);

        foreach (var minutes in new[] { 13, 47, 120, 1, 219, 200 })
        {
            _api.Time.Advance(TimeSpan.FromMinutes(minutes));
            await split.SyncAsync(splitVersion++);
        }

        var a = Queue(await whole.SyncAsync(wholeVersion))["expedition"]!;
        var b = Queue(await split.SyncAsync(splitVersion))["expedition"]!;
        Assert.Equal(600, a["minutes_elapsed"]!.GetValue<int>());
        a.AsObject().Remove("team");
        b.AsObject().Remove("team");
        Assert.Equal(a.ToJsonString(), b.ToJsonString());
        Assert.NotEmpty(a["loot"]!.AsArray());
    }

    [Fact]
    public async Task ClientClock_HasNoEffect()
    {
        var honest = await RegisterAsync();
        var cheat = await RegisterAsync();
        await honest.SyncAsync(0);
        await cheat.SyncAsync(0);
        var honestVersion = await StartExpeditionAsync(honest.AccountId);
        var cheatVersion = await StartExpeditionAsync(cheat.AccountId);
        _api.Time.Advance(TimeSpan.FromHours(1));

        // İstemci saatini ileri almış: başlıkta ve gövdede ileri zaman, uydurma süre. Sunucu hiçbirini okumaz.
        var future = T0.AddDays(3);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/sync")
        {
            Content = JsonContent.Create(new { state_version = cheatVersion, client_time = future, now = future, elapsed_minutes = 5000, last_synced_at = T0.AddDays(-3) }),
        };
        await cheat.RefreshAsync();
        request.Headers.Authorization = new("Bearer", cheat.AccessToken);
        request.Headers.Date = future;
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var c = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        var h = await honest.SyncAsync(honestVersion);

        Assert.Equal(60, Queue(c)["minutes_processed"]!.GetValue<long>());
        Assert.Equal(Queue(h)["minutes_processed"]!.GetValue<long>(), Queue(c)["minutes_processed"]!.GetValue<long>());
        Assert.Equal(T0.AddHours(1), c["server_time"]!.GetValue<DateTimeOffset>());
    }

    [Fact]
    public async Task PendingDeathDecision_TimeStillRuns_AndLockIsVisible()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        var version = await StartExpeditionAsync(player.AccountId);
        var fallen = await AddFallenHeroAsync(player.AccountId);
        _api.Time.Advance(TimeSpan.FromHours(2));

        var body = await player.SyncAsync(version);

        Assert.Equal(120, Queue(body)["minutes_processed"]!.GetValue<long>());
        var locks = body["locks"]!;
        Assert.True(locks["pending_death_decision"]!.GetValue<bool>());
        Assert.Equal(fallen, Assert.Single(locks["pending_deaths"]!.AsArray())!.GetValue<Guid>());
        Assert.Equal("start_deep", Assert.Single(locks["locked_actions"]!.AsArray())!.GetValue<string>());
    }

    [Fact]
    public async Task Response_HasNoKaralikNumberAndNoSeed()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        var version = await StartExpeditionAsync(player.AccountId);
        // Karalık 67: kademe "master". Sayı yanıtın hiçbir yerinde olmamalı, yalnızca kademe.
        await ExecuteAsync(ConnectionString, $"UPDATE karalik SET value = 67 WHERE account_id = '{player.AccountId}'");
        _api.Time.Advance(TimeSpan.FromHours(5));

        var body = await player.SyncAsync(version);
        var text = body.ToJsonString();

        Assert.Equal(new[] { "address", "mirror", "tier" }, body["karalik"]!.AsObject().Select(p => p.Key).Order());
        Assert.Equal("master", body["karalik"]!["tier"]!.GetValue<string>());
        Assert.Equal(ExpectedPaths, Paths(body).Order(StringComparer.Ordinal));
        Assert.DoesNotContain("67", Numbers(body));

        var kol = long.Parse((await QueryAsync($"SELECT kol_seed FROM accounts WHERE id = '{player.AccountId}'")).Single());
        Assert.DoesNotContain(kol.ToString(), text);
        Assert.DoesNotContain(unchecked((ulong)kol).ToString(), text);
        Assert.DoesNotContain(unchecked((ulong)kol).ToString("x"), text, StringComparison.OrdinalIgnoreCase);
        var instanceIds = await QueryAsync($"SELECT jsonb_array_elements(loot)->>'instance_id' FROM ordinary_expeditions WHERE account_id = '{player.AccountId}'");
        Assert.NotEmpty(instanceIds);
        Assert.All(instanceIds, id => Assert.DoesNotContain(id, text));
    }

    /// <summary>Yanıttaki bütün alan yolları (dizi öğeleri []). Yeni alan eklenince bu liste bilerek güncellenir.</summary>
    private static readonly string[] ExpectedPaths = new[]
    {
        "content_version", "game_day", "generation", "generation.descent", "generation.embers", "generation.heir_name", "generation.number",
        "karalik", "karalik.address", "karalik.mirror", "karalik.tier",
        "locks", "locks.locked_actions", "locks.pending_death_decision", "locks.pending_deaths",
        "next_day_starts_at", "queues", "queues[]", "queues[].budget_remaining_minutes", "queues[].expedition",
        "queues[].expedition.defeated", "queues[].expedition.depth", "queues[].expedition.duration_minutes", "queues[].expedition.embers",
        "queues[].expedition.finished", "queues[].expedition.kills", "queues[].expedition.layer", "queues[].expedition.loot",
        "queues[].expedition.loot[]", "queues[].expedition.loot[].affixes", "queues[].expedition.loot[].affixes[]",
        "queues[].expedition.loot[].affixes[].affix", "queues[].expedition.loot[].affixes[].value", "queues[].expedition.loot[].item",
        "queues[].expedition.loot[].rarity", "queues[].expedition.loot[].set", "queues[].expedition.loot[].slot",
        "queues[].expedition.minutes_elapsed", "queues[].expedition.team", "queues[].expedition.team[]", "queues[].index",
        "queues[].minutes_processed", "server_time", "state_version", "well_lamp", "well_lamp.active", "well_lamp.offline_cap_minutes",
        "well_lamp.permanent", "well_lamp.until",
    }.Order(StringComparer.Ordinal).ToArray();

    private static IEnumerable<string> Paths(JsonNode? node, string prefix = "") => node switch
    {
        JsonObject o => o.SelectMany(p => new[] { Join(prefix, p.Key) }.Concat(Paths(p.Value, Join(prefix, p.Key)))).Distinct(),
        JsonArray a => a.Count == 0 ? Array.Empty<string>() : new[] { prefix + "[]" }.Concat(a.SelectMany(i => Paths(i, prefix + "[]"))).Distinct(),
        _ => Array.Empty<string>(),
    };

    private static string Join(string prefix, string key) => prefix.Length == 0 ? key : prefix + "." + key;

    /// <summary>Karalık alanlarındaki ve kök düzeydeki sayılar (dakika, kor gibi oyun sayıları hariç).</summary>
    private static IEnumerable<string> Numbers(JsonObject body) =>
        new[] { body["karalik"], body["generation"], body["locks"], body["well_lamp"] }
            .SelectMany(n => n!.AsObject().Select(p => p.Value?.ToJsonString() ?? ""));

    private static JsonNode Queue(JsonObject body) => body["queues"]!.AsArray().Single()!;

    private async Task<Player> RegisterAsync()
    {
        using var response = await _client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });
        var tokens = await response.Read<TokenBody>();
        return new Player(_client, tokens.AccountId, tokens.AccessToken, tokens.RefreshToken);
    }

    /// <summary>
    /// İki kahramanlık takımla ilk kuyrukta 3000 dakikalık sefer başlatır (F2-04 ucu gelene kadar). Yeni state_version'ı döner.
    /// </summary>
    private async Task<long> StartExpeditionAsync(Guid accountId)
    {
        await using var scope = _api.Services.CreateAsyncScope();
        var pack = scope.ServiceProvider.GetRequiredService<ContentPack>();
        var db = scope.ServiceProvider.GetRequiredService<ErlikDbContext>();
        await using var session = (await scope.ServiceProvider.GetRequiredService<IGameStore>().OpenAsync(accountId, default))!;
        var state = session.State;
        var now = _api.Time.GetUtcNow();
        var team = pack.Heroes.Take(2).Select(h =>
            (new Hero(Guid.NewGuid(), accountId, state.Generation!.Id, h.Id.Value, h.Name ?? h.Id.Value, h.Class, isStory: false, now),
                (IReadOnlyList<InventoryItem>)Array.Empty<InventoryItem>())).ToList();
        foreach (var (hero, _) in team)
        {
            db.Heroes.Add(hero);
            state.Heroes.Add(hero);
        }

        var result = state.StartOrdinary(pack, 0, pack.Layers.OrderBy(l => l.Order).First().Id.Value, team, 3000, 0, now);
        Assert.True(result.Accepted, result.Error.ToString());
        Assert.False(result.Expedition!.EndsInDefeat);
        state.Account.BumpStateVersion();
        Assert.Null(await session.CommitAsync(default));
        return state.Account.StateVersion;
    }

    private async Task<Guid> AddFallenHeroAsync(Guid accountId)
    {
        await using var scope = _api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErlikDbContext>();
        var generation = db.Generations.Single(g => g.AccountId == accountId && g.EndedAt == null);
        var hero = new Hero(Guid.NewGuid(), accountId, generation.Id, "hero_0099", "Düşen", HeroClass.Wolf, isStory: false, _api.Time.GetUtcNow());
        HeroRules.Fall(hero);
        db.Heroes.Add(hero);
        await db.SaveChangesAsync();
        return hero.Id;
    }

    /// <summary>"sürüm|işlenen dakika/son sync/bütçe": sync'in yazdığı her şey.</summary>
    private async Task<string> DumpAsync(Guid accountId) => string.Join("/", await QueryAsync($"""
        SELECT a.state_version || '|' || coalesce(e.minutes_elapsed, 0), coalesce(a.last_synced_at::text, '∅'),
               b.game_day || ',' || b.used_minutes || ',' || b.last_tick_minute || ',' || b.last_visit_minute, coalesce(e.loot::text, '')
        FROM accounts a JOIN daily_budgets b ON b.account_id = a.id LEFT JOIN ordinary_expeditions e ON e.account_id = a.id
        WHERE a.id = '{accountId}'
        """, columns: 4));

    private async Task<List<string>> QueryAsync(string sql, int columns = 1)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            for (var i = 0; i < columns; i++)
            {
                rows.Add(reader.IsDBNull(i) ? "∅" : reader.GetValue(i).ToString()!);
            }
        }

        return rows;
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Sahte saat saatlerce ilerlediği için (JWT 15 dakika) her istekten önce refresh ile yeni JWT alır.</summary>
    private sealed class Player
    {
        private readonly HttpClient _client;
        private string _refreshToken;

        public Player(HttpClient client, Guid accountId, string accessToken, string refreshToken)
        {
            _client = client;
            AccountId = accountId;
            AccessToken = accessToken;
            _refreshToken = refreshToken;
        }

        public Guid AccountId { get; }

        public string AccessToken { get; private set; }

        public async Task RefreshAsync()
        {
            using var response = await _client.PostJson("/auth/refresh", new { refresh_token = _refreshToken });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var tokens = await response.Read<TokenBody>();
            AccessToken = tokens.AccessToken;
            _refreshToken = tokens.RefreshToken;
        }

        public async Task<HttpResponseMessage> SendAsync(object body, bool refresh = true)
        {
            if (refresh)
            {
                await RefreshAsync();
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, "/sync") { Content = JsonContent.Create(body, options: TestApi.Json) };
            request.Headers.Authorization = new("Bearer", AccessToken);
            return await _client.SendAsync(request);
        }

        public async Task<JsonObject> SyncAsync(long version)
        {
            using var response = await SendAsync(new { state_version = version });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        }
    }
}
