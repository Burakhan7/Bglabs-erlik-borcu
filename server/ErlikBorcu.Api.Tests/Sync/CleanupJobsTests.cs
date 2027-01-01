using System.Text.Json.Nodes;
using ErlikBorcu.Api.Tests.Auth;
using ErlikBorcu.Application.Cleanup;
using ErlikBorcu.Domain.Game;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ErlikBorcu.Api.Tests.Sync;

/// <summary>
/// Zamanlanmış temizlik (F2-08). İşler testte elle tetiklenir (Hangfire kapalı) ve idempotenttir: ikinci çalıştırma bir
/// şey bulmaz, durumu değiştirmez. Son test Hangfire'ı PostgreSQL deposuyla gerçekten açar.
/// </summary>
[Trait("Category", "Docker")]
public class CleanupJobsTests : PostgresApiTest
{
    [Fact]
    public async Task ExpiredBossSession_IsClosedLikeTheLazyClose_AndOnlyOnce()
    {
        var byJob = await OpenBossAsync();
        var bySync = await OpenBossAsync();
        Api.Time.Advance(BossSession.Lifetime + TimeSpan.FromMinutes(1));

        // Tembel kapanış: oyuncu dönünce /sync oturumu kapatır. İş yalnızca kapanmamış olanı bulur; iki hesabın sonucu aynı.
        await bySync.Player.SyncAsync(bySync.Player.Version);
        Assert.Equal(1, await RunAsync(j => j.CloseExpiredBossSessionsAsync()));
        Assert.Equal(0, await RunAsync(j => j.CloseExpiredBossSessionsAsync()));
        Assert.Equal(await SessionAsync(bySync.Player), await SessionAsync(byJob.Player));
        Assert.Equal(await HeroStatusesAsync(bySync.Player), await HeroStatusesAsync(byJob.Player));
        Assert.Equal(new[] { "2|2" }, await QueryAsync($"""
            SELECT (SELECT count(*) FROM heroes WHERE account_id = '{byJob.Player.AccountId}' AND status = 1) || '|' ||
                   (SELECT count(*) FROM heroes WHERE account_id = '{bySync.Player.AccountId}' AND status = 1)
            """));

        // İş state_version'ı artırdı: eski sürümü bilen istemci yeniden okur.
        var version = long.Parse((await QueryAsync($"SELECT state_version FROM accounts WHERE id = '{byJob.Player.AccountId}'")).Single());
        Assert.Equal(byJob.Player.Version + 1, version);
        Assert.Equal(0, await RunAsync(j => j.CloseExpiredBossSessionsAsync()));
        Assert.Equal(new[] { version.ToString() }, await QueryAsync($"SELECT state_version FROM accounts WHERE id = '{byJob.Player.AccountId}'"));
    }

    [Fact]
    public async Task OpenSession_NotYetExpired_IsLeftAlone()
    {
        var (player, _) = await OpenBossAsync();
        Api.Time.Advance(BossSession.Lifetime - TimeSpan.FromMinutes(1));
        Assert.Equal(0, await RunAsync(j => j.CloseExpiredBossSessionsAsync()));
        Assert.Equal(new[] { "0" }, await QueryAsync($"SELECT status FROM boss_sessions WHERE account_id = '{player.AccountId}'"));
    }

    [Fact]
    public async Task ExpiredRefreshTokens_AreDeleted_Once()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        var before = int.Parse((await QueryAsync($"SELECT count(*) FROM refresh_tokens WHERE account_id = '{player.AccountId}'")).Single());
        Assert.True(before >= 2);

        Assert.Equal(0, await RunAsync(j => j.DeleteExpiredRefreshTokensAsync()));
        Api.Time.Advance(TimeSpan.FromDays(31));
        var fresh = await RegisterAsync(); // süresi dolmamış token kalır

        Assert.Equal(before, await RunAsync(j => j.DeleteExpiredRefreshTokensAsync()));
        Assert.Equal(0, await RunAsync(j => j.DeleteExpiredRefreshTokensAsync()));
        Assert.Equal(new[] { "0" }, await QueryAsync($"SELECT count(*) FROM refresh_tokens WHERE account_id = '{player.AccountId}'"));
        Assert.Equal(new[] { "1" }, await QueryAsync($"SELECT count(*) FROM refresh_tokens WHERE account_id = '{fresh.AccountId}'"));
    }

    [Fact]
    public async Task OldActionRequests_AreDeleted_Once()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        var door = player.Last!["lodge"]!["door"]!.AsArray().Single()!["id"]!.GetValue<Guid>();
        await player.PostOkAsync("/door/decline", new { state_version = player.Version, request_id = Guid.NewGuid(), door_hero_id = door });

        Api.Time.Advance(CleanupJobs.ActionRetention - TimeSpan.FromMinutes(1));
        Assert.Equal(0, await RunAsync(j => j.DeleteOldActionRequestsAsync()));
        Api.Time.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(1, await RunAsync(j => j.DeleteOldActionRequestsAsync()));
        Assert.Equal(0, await RunAsync(j => j.DeleteOldActionRequestsAsync()));
        Assert.Equal(new[] { "0" }, await QueryAsync($"SELECT count(*) FROM action_requests WHERE account_id = '{player.AccountId}'"));
    }

    [Fact]
    public async Task Hangfire_StoresItsJobsInPostgres_AndLogsThatItRuns()
    {
        using var api = new TestApi(ConnectionString, new Dictionary<string, string?> { ["Hangfire:Enabled"] = "true" }, environment: "Staging");
        using var client = api.CreateClient();
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!api.Logs.Records.Any(r => r.Message.StartsWith("Hangfire: 3 temizlik işi kuruldu", StringComparison.Ordinal)))
        {
            Assert.True(DateTime.UtcNow < deadline, "Hangfire kurulum satırı gelmedi.");
            await Task.Delay(100);
        }

        Assert.Equal(new[] { "cleanup-action-requests", "cleanup-boss-sessions", "cleanup-refresh-tokens" },
            await QueryAsync("SELECT value FROM hangfire.set WHERE key = 'recurring-jobs' ORDER BY value"));
        // Oyun tabloları public şemasında kalır; Hangfire kendi şemasındadır.
        Assert.Equal(new[] { "hangfire" }, await QueryAsync(
            "SELECT DISTINCT table_schema FROM information_schema.tables WHERE table_name = 'job' AND table_schema NOT IN ('pg_catalog', 'information_schema')"));
        // Pano yalnızca Development'ta bağlanır.
        using var dashboard = await client.GetAsync("/hangfire");
        Assert.Equal(System.Net.HttpStatusCode.NotFound, dashboard.StatusCode);

        // Host durdurma aynı anda iki kez gelebilir (WebApplicationFactory + Program'daki Run()); ikisi de takılmadan biter.
        var schedule = api.Services.GetServices<IHostedService>().Single(s => s.GetType().Name == "CleanupSchedule");
        await Task.WhenAll(schedule.StopAsync(CancellationToken.None), schedule.StopAsync(CancellationToken.None))
            .WaitAsync(TimeSpan.FromSeconds(30));
    }

    // ---- Yardımcılar ----

    private async Task<int> RunAsync(Func<CleanupJobs, Task<int>> job)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        return await job(scope.ServiceProvider.GetRequiredService<CleanupJobs>());
    }

    /// <summary>Kapısı açılmış (120 dakikalık sefer) ve bütün kadroyla boss oturumu açmış oyuncu.</summary>
    private async Task<(Player Player, JsonNode Session)> OpenBossAsync()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        var heroes = player.Last!["heroes"]!.AsArray().Select(h => h!["id"]!.GetValue<Guid>()).ToArray();
        await player.PostOkAsync("/expeditions/ordinary/start", new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), queue_index = 0, hero_ids = heroes, layer = FirstLayerId,
            duration_minutes = 120,
        });
        Api.Time.Advance(TimeSpan.FromMinutes(120));
        await player.PostOkAsync("/expeditions/collect",
            new { state_version = player.Version, request_id = Guid.NewGuid(), kind = "ordinary", queue_index = 0 });
        // Sefer yaralamış olabilir; oturum takımı başlangıçtaki sağlam kahramanlar olsun diye durum sıfırlanır.
        await ExecuteAsync(ConnectionString, $"UPDATE heroes SET status = 0 WHERE account_id = '{player.AccountId}'");
        await player.SyncAsync(player.Version);
        var session = (await player.PostOkAsync("/boss/start", new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), layer = FirstLayerId, hero_ids = heroes.Take(2).ToArray(),
        }))["boss_session"]!;
        return (player, session);
    }

    private Task<List<string>> SessionAsync(Player player) => QueryAsync(
        $"SELECT status || '|' || closed_at || '|' || coalesce(error, '∅') FROM boss_sessions WHERE account_id = '{player.AccountId}'");

    private Task<List<string>> HeroStatusesAsync(Player player) => QueryAsync(
        $"SELECT content_id || '|' || status FROM heroes WHERE account_id = '{player.AccountId}' ORDER BY content_id");
}
