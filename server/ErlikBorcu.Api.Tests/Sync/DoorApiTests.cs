using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Lodge;
using ErlikBorcu.Domain.Seeds;

namespace ErlikBorcu.Api.Tests.Sync;

/// <summary>
/// Kapı uçları ve günlük şablon kahraman (F2-08; gerçek PostgreSQL, sahte saat). Kurallar Infrastructure.Tests ›
/// DoorActionsTests'te; burada sözleşme, satır kilidi, state_version, yinelenen istek ve gün dönümü.
/// </summary>
[Trait("Category", "Docker")]
public class DoorApiTests : PostgresApiTest
{
    private const string Accept = "/door/accept";
    private const string Replace = "/door/replace";
    private const string Decline = "/door/decline";

    private static readonly long Day = GameDay.FromUtcSeconds(T0.ToUnixTimeSeconds()).Number;

    /// <summary>Bir sonraki gün dönümü (01:00 UTC = 04:00 TR).</summary>
    private static readonly DateTimeOffset NextRollover = DateTimeOffset.FromUnixTimeSeconds(new GameDay(Day + 1).StartUtcSeconds);

    [Fact]
    public async Task FirstSync_ShowsTodaysHeroAtTheDoor_AndTheLodge()
    {
        var player = await RegisterAsync();
        var body = await player.SyncAsync(0);

        var lodge = body["lodge"]!;
        Assert.Equal(3, lodge["roster"]!.GetValue<int>());
        Assert.Equal(8, lodge["base_roster"]!.GetValue<int>());
        Assert.Equal(10, lodge["slots"]!.GetValue<int>());
        var hero = Assert.Single(lodge["door"]!.AsArray())!;
        Assert.Equal("daily", hero["kind"]!.GetValue<string>());
        Assert.Equal(T0, hero["arrived_at"]!.GetValue<DateTimeOffset>());

        var kol = await KolAsync(player);
        var expected = TemplateHeroes.Generate(Pack, kol.Door(unchecked((ulong)Day)).CreateRandom());
        Assert.Equal((expected.Name, expected.Profession, expected.Wish, "hunter"),
            (hero["name"]!.GetValue<string>(), hero["profession"]!.GetValue<string>(), hero["wish"]!.GetValue<string>(), hero["class"]!.GetValue<string>()));
        Assert.Equal(expected.Origin, hero["origin"]!.GetValue<string>());
        Assert.Null(body["door_result"]);
        Assert.Equal(new[] { $"{Day}|1|0|0" }, await QueryAsync(
            $"SELECT game_day || '|' || daily_hero || '|' || ads || '|' || lamp_incense FROM daily_counters WHERE account_id = '{player.AccountId}'"));
    }

    [Fact]
    public async Task DayBoundary_0059KeepsTheHero_0100BringsANewOne()
    {
        var player = await RegisterAsync();
        var first = DoorId(await player.SyncAsync(0));

        Api.Time.SetUtcNow(NextRollover.AddMinutes(-1)); // 00:59 UTC = 03:59 TR
        Assert.Equal(first, DoorId(await player.SyncAsync(player.Version)));

        Api.Time.SetUtcNow(NextRollover); // 01:00 UTC = 04:00 TR
        var body = await player.SyncAsync(player.Version);
        var second = DoorId(body);
        Assert.NotEqual(first, second);
        Assert.Equal(Day + 1, body["game_day"]!.GetValue<long>());
        Assert.Equal(new[] { $"{Day}|3", $"{Day + 1}|0" }, await QueryAsync(
            $"SELECT game_day || '|' || status FROM door_heroes WHERE account_id = '{player.AccountId}' ORDER BY number"));
        Assert.Equal(new[] { $"{Day}", $"{Day + 1}" }, await QueryAsync(
            $"SELECT game_day FROM daily_counters WHERE account_id = '{player.AccountId}' ORDER BY game_day"));
    }

    [Fact]
    public async Task ThreeDayGap_OneHeroWaits()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        Api.Time.Advance(TimeSpan.FromDays(3));
        var body = await player.SyncAsync(player.Version);
        Assert.Single(body["lodge"]!["door"]!.AsArray());
        Assert.Equal(new[] { $"{Day}|3", $"{Day + 3}|0" }, await QueryAsync(
            $"SELECT game_day || '|' || status FROM door_heroes WHERE account_id = '{player.AccountId}' ORDER BY number"));
    }

    [Fact]
    public async Task TwoSyncsOnTheSameDay_GiveOneHero_AndTheSameHeroAfterALogin()
    {
        var player = await RegisterAsync();
        var first = await player.SyncAsync(0);
        Api.Time.Advance(TimeSpan.FromHours(6));
        var second = await player.SyncAsync(player.Version);
        Assert.Equal(DoorId(first), DoorId(second));
        Assert.Equal(new[] { "1" }, await QueryAsync($"SELECT count(*) FROM door_heroes WHERE account_id = '{player.AccountId}'"));
    }

    [Fact]
    public async Task ConcurrentSyncs_BringOneHeroPerDay()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        Api.Time.SetUtcNow(NextRollover.AddSeconds(5));
        await player.RefreshAsync();
        var version = player.Version;

        // Aynı sürümle sekiz eşzamanlı sync: satır kilidi sıraya koyar; biri yazar, diğerleri eski sürümle 409 alır.
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => player.SendAsync(new { state_version = version }, refresh: false)));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        foreach (var r in responses)
        {
            r.Dispose();
        }

        // Güncel sürümü bilen eşzamanlı sync'ler de ikinci kahraman getirmez.
        var current = (await player.SyncAsync(version + 1))["state_version"]!.GetValue<long>();
        var more = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => player.SendAsync(new { state_version = current }, refresh: false)));
        foreach (var r in more)
        {
            r.Dispose();
        }

        Assert.Equal(new[] { $"{Day}|1", $"{Day + 1}|1" }, await QueryAsync(
            $"SELECT game_day || '|' || count(*) FROM door_heroes WHERE account_id = '{player.AccountId}' AND kind = 0 GROUP BY game_day ORDER BY game_day"));
        Assert.Equal(new[] { "1" }, await QueryAsync(
            $"SELECT count(*) FROM door_heroes WHERE account_id = '{player.AccountId}' AND status = 0"));
    }

    [Fact]
    public async Task Accept_AddsTheHero_AndRepeatingTheRequestReturnsTheSameResponse()
    {
        var player = await RegisterAsync();
        var door = DoorId(await player.SyncAsync(0));
        var request = Body(player, door);

        var body = await player.PostOkAsync(Accept, request);
        var result = body["door_result"]!;
        Assert.Equal(door, result["door_hero"]!.GetValue<Guid>());
        Assert.Equal("accepted", result["status"]!.GetValue<string>());
        var hero = result["hero"]!.GetValue<Guid>();
        Assert.Null(result["departed"]);
        Assert.Contains(body["heroes"]!.AsArray(), h => h!["id"]!.GetValue<Guid>() == hero);
        Assert.Empty(body["lodge"]!["door"]!.AsArray());
        Assert.Equal(4, body["lodge"]!["roster"]!.GetValue<int>());

        // Aynı request_id: ilk yanıt bayt bayt aynı, ikinci kahraman yazılmaz.
        using var repeat = await player.PostAsync(Accept, request);
        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        Assert.Equal(body.ToJsonString(), (await repeat.Content.ReadFromJsonAsync<JsonObject>())!.ToJsonString());
        Assert.Equal(new[] { "4" }, await QueryAsync($"SELECT count(*) FROM heroes WHERE account_id = '{player.AccountId}'"));
        Assert.Equal(new[] { $"hero_0003_001|{hero}" }, await QueryAsync(
            $"SELECT content_id || '|' || id FROM heroes WHERE account_id = '{player.AccountId}' AND content_id LIKE 'hero_0003_%'"));

        Assert.Equal("door_hero_not_waiting", await ErrorAsync(player, Accept, Body(player, door), HttpStatusCode.Conflict));
        Assert.Equal("unknown_door_hero", await ErrorAsync(player, Accept, Body(player, Guid.NewGuid()), HttpStatusCode.BadRequest));
        Assert.Equal("door_hero_id_required", await ErrorAsync(player, Accept,
            new { state_version = player.Version, request_id = Guid.NewGuid() }, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task StaleVersion_IsRejected_AndWritesNothing()
    {
        var player = await RegisterAsync();
        var door = DoorId(await player.SyncAsync(0));
        var error = await ErrorAsync(player, Accept, new { state_version = player.Version - 1, request_id = Guid.NewGuid(), door_hero_id = door },
            HttpStatusCode.Conflict);
        Assert.Equal("stale_state_version", error);
        Assert.Equal(new[] { "0" }, await QueryAsync($"SELECT status FROM door_heroes WHERE id = '{door}'"));
    }

    [Fact]
    public async Task Decline_SendsTheHeroAway()
    {
        var player = await RegisterAsync();
        var door = DoorId(await player.SyncAsync(0));
        var body = await player.PostOkAsync(Decline, Body(player, door));
        Assert.Equal("declined", body["door_result"]!["status"]!.GetValue<string>());
        Assert.Null(body["door_result"]!["hero"]);
        Assert.Empty(body["lodge"]!["door"]!.AsArray());
        Assert.Equal(new[] { "2" }, await QueryAsync($"SELECT status FROM door_heroes WHERE id = '{door}'"));
    }

    [Fact]
    public async Task FullLodge_Is409_ReplaceTakesTheHeroInstead()
    {
        var player = await RegisterAsync();
        var door = DoorId(await player.SyncAsync(0));
        await FillLodgeAsync(player);
        await player.SyncAsync(player.Version);
        Assert.Equal(10, player.Last!["lodge"]!["roster"]!.GetValue<int>());

        Assert.Equal("lodge_full", await ErrorAsync(player, Accept, Body(player, door), HttpStatusCode.Conflict));

        var leaving = player.HeroId(0);
        var body = await player.PostOkAsync(Replace, ReplaceBody(player, door, leaving));
        var result = body["door_result"]!;
        Assert.Equal(leaving, result["departed"]!.GetValue<Guid>());
        Assert.DoesNotContain(body["heroes"]!.AsArray(), h => h!["id"]!.GetValue<Guid>() == leaving);
        Assert.Equal(10, body["lodge"]!["roster"]!.GetValue<int>());
        // Ayrılan kahraman ölmedi: durum departed (5), mezar ve Karalık günlüğü yok.
        Assert.Equal(new[] { "5" }, await QueryAsync($"SELECT status FROM heroes WHERE id = '{leaving}'"));
        Assert.Equal(new[] { "0|0" }, await QueryAsync($"""
            SELECT (SELECT count(*) FROM graveyard WHERE account_id = '{player.AccountId}') || '|' ||
                   (SELECT count(*) FROM karalik_log WHERE account_id = '{player.AccountId}')
            """));
    }

    [Fact]
    public async Task Replace_RejectsHeroesOnTheDeepExpedition_InABossSession_OrAwaitingTheDecision()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        // Kapıyı aç (120 dakikalık sefer, bütün kadro), sonra bir kahramanla derin sefer ve ikisiyle boss oturumu.
        await ExpeditionAsync(player, 120);
        var door = player.Last!["lodge"]!["door"]!.AsArray().Select(d => d!["id"]!.GetValue<Guid>()).First();
        var deep = player.HeroId(0);
        var boss = player.HeroId(1);
        var fallen = player.HeroId(2);
        await player.PostOkAsync("/expeditions/deep/start", new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), hero_ids = new[] { deep }, layer = FirstLayerId, telling = "truth",
        });
        await player.PostOkAsync("/boss/start", new { state_version = player.Version, request_id = Guid.NewGuid(), hero_ids = new[] { boss }, layer = FirstLayerId });

        Assert.Equal("hero_on_deep_expedition", await ErrorAsync(player, Replace, ReplaceBody(player, door, deep), HttpStatusCode.Conflict));
        Assert.Equal("hero_in_boss_battle", await ErrorAsync(player, Replace, ReplaceBody(player, door, boss), HttpStatusCode.Conflict));

        await ExecuteAsync(ConnectionString, $"UPDATE heroes SET status = 4, fallen_layer_id = '{FirstLayerId}' WHERE id = '{fallen}'");
        await player.SyncAsync(player.Version);
        Assert.Equal("hero_awaiting_death_decision", await ErrorAsync(player, Replace, ReplaceBody(player, door, fallen), HttpStatusCode.Conflict));
        Assert.Equal("unknown_hero", await ErrorAsync(player, Replace, ReplaceBody(player, door, Guid.NewGuid()), HttpStatusCode.BadRequest));

        Assert.Equal(new[] { "0" }, await QueryAsync($"SELECT status FROM door_heroes WHERE id = '{door}'"));
        Assert.Equal(new[] { "0", "0", "4" }, await QueryAsync(
            $"SELECT status FROM heroes WHERE id IN ('{deep}', '{boss}', '{fallen}') ORDER BY status"));
    }

    [Fact]
    public async Task EachReturn_BelowBase_BringsAFloorHero()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        await ExpeditionAsync(player, 30);
        var floor = player.Last!["lodge"]!["door"]!.AsArray().Where(d => d!["kind"]!.GetValue<string>() == "floor").ToArray();
        var hero = Assert.Single(floor)!;

        var kol = await KolAsync(player);
        var expected = TemplateHeroes.Generate(Pack, kol.Door(unchecked((ulong)Day)).Roster(1).CreateRandom());
        Assert.Equal(expected.Name, hero["name"]!.GetValue<string>());
        Assert.Equal(new[] { "1|1" }, await QueryAsync(
            $"SELECT return_number || '|' || kind FROM door_heroes WHERE account_id = '{player.AccountId}' AND kind = 1"));
        Assert.Equal(new[] { "1" }, await QueryAsync($"SELECT returns FROM lodge_state WHERE account_id = '{player.AccountId}'"));
    }

    // ---- Yardımcılar ----

    /// <summary>Konağı SQL ile doldurur (10 yuva): kadroya şablon kahraman satırları eklenir.</summary>
    private async Task FillLodgeAsync(Player player)
    {
        await ExecuteAsync(ConnectionString, $"""
            INSERT INTO heroes (id, account_id, generation_id, content_id, name, class, is_story, trust, status, created_at)
            SELECT gen_random_uuid(), account_id, generation_id, 'hero_0003_9' || n, 'Dolgu ' || n, 1, false, 0, 0, now()
            FROM (SELECT account_id, generation_id FROM heroes WHERE account_id = '{player.AccountId}' LIMIT 1) h,
                 generate_series(1, 7) n
            """);
    }

    /// <summary>Bütün kadroyla kat 1'e sıradan sefer, süre dolunca dönüşü toplar.</summary>
    private async Task ExpeditionAsync(Player player, int minutes)
    {
        var heroes = player.Last!["heroes"]!.AsArray().Select(h => h!["id"]!.GetValue<Guid>()).ToArray();
        await player.PostOkAsync("/expeditions/ordinary/start", new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), queue_index = 0, hero_ids = heroes, layer = FirstLayerId,
            duration_minutes = minutes,
        });
        Api.Time.Advance(TimeSpan.FromMinutes(minutes));
        await player.PostOkAsync("/expeditions/collect",
            new { state_version = player.Version, request_id = Guid.NewGuid(), kind = "ordinary", queue_index = 0 });
    }

    private async Task<Core.Random.KolSeed> KolAsync(Player player) =>
        RootSeeds.KolFromStored(unchecked((ulong)long.Parse((await QueryAsync($"SELECT kol_seed FROM accounts WHERE id = '{player.AccountId}'")).Single())));

    private static Guid DoorId(JsonObject body) => Assert.Single(body["lodge"]!["door"]!.AsArray())!["id"]!.GetValue<Guid>();

    private static object Body(Player player, Guid door) => new { state_version = player.Version, request_id = Guid.NewGuid(), door_hero_id = door };

    private static object ReplaceBody(Player player, Guid door, Guid hero) =>
        new { state_version = player.Version, request_id = Guid.NewGuid(), door_hero_id = door, hero_id = hero };

    private static async Task<string> ErrorAsync(Player player, string path, object body, HttpStatusCode expected) =>
        (await player.PostOkAsync(path, body, expected))["error"]!.GetValue<string>();
}
