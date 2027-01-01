using System.Net;
using System.Text.Json.Nodes;
using ErlikBorcu.Core.Expeditions.DailyBudget;

namespace ErlikBorcu.Api.Tests.Sync;

/// <summary>
/// Yol Tütsüsü ucu uçtan uca (F3-05): gerçek PostgreSQL, sahte saat. Satın alma yok; eldeki tütsü SQL ile verilir. 120
/// dakika tamamlanır, kalan azsa yalnızca kalan; süren sefer yoksa ya da bütçe bittiyse kapalıdır ve tütsü harcanmaz.
/// Yanıttaki önizleme (queues[].incense_minutes) tütsünün şimdi tamamlayacağını Core'dan söyler.
/// </summary>
[Trait("Category", "Docker")]
public sealed class IncenseApiTests : PostgresApiTest
{
    private const string Incense = "/expeditions/incense";

    [Fact]
    public async Task Incense_CompletesTwoHours_AndSpendsOne()
    {
        var player = await StartedAsync(1440);
        await GiveAsync(player, 2);
        var before = await player.SyncAsync(player.Version);
        Assert.Equal(2, before["incense"]!["held"]!.GetValue<int>());
        Assert.Equal(120, before["incense"]!["minutes"]!.GetValue<int>());
        Assert.Equal(120, Queue(before)["incense_minutes"]!.GetValue<int>());
        Assert.Null(Queue(before)["incense_closed"]);

        var body = await player.PostOkAsync(Incense, Body(player));

        Assert.Equal("completed", body["incense_used"]!["status"]!.GetValue<string>());
        Assert.Equal(120, body["incense_used"]!["minutes"]!.GetValue<int>());
        Assert.Equal(1, body["incense"]!["held"]!.GetValue<int>());
        Assert.Equal(120, Queue(body)["expedition"]!["minutes_elapsed"]!.GetValue<long>());
        Assert.Equal(1440 - 120, Queue(body)["budget_remaining_minutes"]!.GetValue<long>());
        Assert.Equal(new[] { "1" }, await QueryAsync($"SELECT incense_balance FROM account_resources WHERE account_id = '{player.AccountId}'"));
        // Sonraki /sync'te önizleme alanı yok: yalnızca tütsü yanıtında.
        var after = await player.SyncAsync(player.Version);
        Assert.Null(after["incense_used"]);
    }

    [Fact]
    public async Task Incense_CompletesOnlyWhatIsLeft()
    {
        var player = await StartedAsync(30);
        await GiveAsync(player, 1);
        Api.Time.Advance(TimeSpan.FromMinutes(10));
        var preview = await player.SyncAsync(player.Version);
        Assert.Equal(20, Queue(preview)["incense_minutes"]!.GetValue<int>());

        var body = await player.PostOkAsync(Incense, Body(player));

        Assert.Equal("partial", body["incense_used"]!["status"]!.GetValue<string>());
        Assert.Equal(20, body["incense_used"]!["minutes"]!.GetValue<int>());
        Assert.True(Queue(body)["expedition"]!["finished"]!.GetValue<bool>());
        Assert.Equal("no_running_expedition", Queue(body)["incense_closed"]!.GetValue<string>());
        Assert.Equal(0, body["incense"]!["held"]!.GetValue<int>());
    }

    [Fact]
    public async Task Incense_IsClosed_WithoutARunningExpedition_AndKeepsTheIncense()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        await GiveAsync(player, 1);
        var synced = await player.SyncAsync(player.Version);
        Assert.Equal("no_running_expedition", Queue(synced)["incense_closed"]!.GetValue<string>());
        Assert.Equal(0, Queue(synced)["incense_minutes"]!.GetValue<int>());

        var error = await player.PostOkAsync(Incense, Body(player), HttpStatusCode.Conflict);

        Assert.Equal("no_running_expedition", error["error"]!.GetValue<string>());
        Assert.Equal(new[] { "1" }, await QueryAsync($"SELECT incense_balance FROM account_resources WHERE account_id = '{player.AccountId}'"));
    }

    [Fact]
    public async Task Incense_IsClosed_WhenTheBudgetIsSpent()
    {
        var player = await StartedAsync(1440);
        await GiveAsync(player, 1);
        await ExecuteAsync(ConnectionString, $"UPDATE daily_budgets SET used_minutes = 1440 WHERE account_id = '{player.AccountId}'");
        var synced = await player.SyncAsync(player.Version);
        Assert.Equal("budget_exhausted", Queue(synced)["incense_closed"]!.GetValue<string>());
        Assert.Equal(0, Queue(synced)["budget_remaining_minutes"]!.GetValue<long>());

        var error = await player.PostOkAsync(Incense, Body(player), HttpStatusCode.Conflict);

        Assert.Equal("budget_exhausted", error["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task Incense_WithoutIncense_IsRejected_AndUnknownQueueIsInvalid()
    {
        var player = await StartedAsync(1440);

        var none = await player.PostOkAsync(Incense, Body(player), HttpStatusCode.Conflict);
        var unknown = await player.PostOkAsync(Incense, Body(player, 3), HttpStatusCode.BadRequest);
        var missing = await player.PostOkAsync(Incense, new { state_version = player.Version, request_id = Guid.NewGuid() },
            HttpStatusCode.BadRequest);

        Assert.Equal("no_incense", none["error"]!.GetValue<string>());
        Assert.Equal("unknown_queue", unknown["error"]!.GetValue<string>());
        Assert.Equal("queue_index_required", missing["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task DeepAndBoss_SayWhyIncenseIsClosed()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);

        var deep = await player.PostOkAsync("/expeditions/deep/start", new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), hero_ids = new[] { player.HeroId(0) }, layer = FirstLayerId,
            telling = "truth",
        });

        Assert.Equal("deep_expedition", deep["deep"]!["incense_closed"]!.GetValue<string>());
    }

    [Fact]
    public async Task OrdinaryStart_IsRejected_WhenTheBudgetIsSpent()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        await ExecuteAsync(ConnectionString, $"UPDATE daily_budgets SET used_minutes = 1440 WHERE account_id = '{player.AccountId}'");
        await player.SyncAsync(player.Version);

        var error = await player.PostOkAsync("/expeditions/ordinary/start", Start(player, 1440), HttpStatusCode.Conflict);

        Assert.Equal("budget_exhausted", error["error"]!.GetValue<string>());
        // Gün dönümünde bütçe yenilenir; aynı istek kabul edilir.
        Api.Time.SetUtcNow(DateTimeOffset.FromUnixTimeSeconds(new GameDay(30_001).StartUtcSeconds));
        await player.SyncAsync(player.Version);
        await player.PostOkAsync("/expeditions/ordinary/start", Start(player, 1440));
    }

    private async Task<Player> StartedAsync(int minutes)
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        await player.PostOkAsync("/expeditions/ordinary/start", Start(player, minutes));
        return player;
    }

    private Task GiveAsync(Player player, int count) =>
        ExecuteAsync(ConnectionString, $"UPDATE account_resources SET incense_balance = {count} WHERE account_id = '{player.AccountId}'");

    private static object Start(Player player, int minutes) => new
    {
        state_version = player.Version, request_id = Guid.NewGuid(), queue_index = 0, hero_ids = new[] { player.HeroId(0), player.HeroId(1) },
        layer = FirstLayerId, duration_minutes = minutes,
    };

    private static object Body(Player player, int queue = 0) => new { state_version = player.Version, request_id = Guid.NewGuid(), queue_index = queue };

    private static JsonNode Queue(JsonObject body) => body["queues"]!.AsArray().Single()!;
}
