using ErlikBorcu.Application.Cleanup;
using Hangfire;
using Hangfire.AspNetCore;
using Hangfire.PostgreSql;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ErlikBorcu.Infrastructure.Jobs;

/// <summary>
/// Hangfire'ı açar (F2-08): PostgreSQL deposu (ayrı <c>hangfire</c> şeması, Redis değil), üç temizlik işi ve tek işçili
/// sunucu. Oyun kuralı zamanlanmış işte çalışmaz; bunlar yalnızca temizliktir (<see cref="CleanupJobs"/>). Saatler UTC.
/// <para>
/// Veritabanına arka planda bağlanır: PostgreSQL açılışta kapalıysa uygulama yine açılır (sağlık 503 verir), Hangfire
/// veritabanı gelene kadar <see cref="RetryDelay"/> arayla yeniden dener.
/// </para>
/// </summary>
internal sealed class CleanupSchedule : BackgroundService
{
    public const string BossSessions = "cleanup-boss-sessions";
    public const string RefreshTokens = "cleanup-refresh-tokens";
    public const string ActionRequests = "cleanup-action-requests";

    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    private readonly string _postgres;
    private readonly JobStorage _storage;
    private readonly IRecurringJobManager _jobs;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<CleanupSchedule> _log;
    private BackgroundJobServer? _server;

    public CleanupSchedule(PostgresConnectionString postgres, JobStorage storage, IRecurringJobManager jobs, IServiceScopeFactory scopes,
        ILogger<CleanupSchedule> log)
    {
        _postgres = postgres.Value;
        _storage = storage;
        _jobs = jobs;
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using (var connection = new NpgsqlConnection(_postgres))
                {
                    await connection.OpenAsync(stoppingToken);
                    PostgreSqlObjectsInstaller.Install(connection, DependencyInjection.HangfireSchema);
                }

                Schedule();
                break;
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                _log.LogWarning(e, "Hangfire: veritabanına bağlanılamadı; {Delay} sonra yeniden denenecek.", RetryDelay);
                await Task.Delay(RetryDelay, stoppingToken);
            }
        }

        if (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        _server = new BackgroundJobServer(new BackgroundJobServerOptions
        {
            WorkerCount = 1,
            Activator = new AspNetCoreJobActivator(_scopes),
        }, _storage);
    }

    /// <summary>
    /// Hangfire sunucusunu bir kez kapatır. Host.StopAsync aynı anda iki kez gelebilir (ör. WebApplicationFactory'nin Dispose'u ile
    /// Program'daki Run()); Hangfire'ın Dispose'una eşzamanlı ikinci çağrı beklemeyi atlayıp olayı kapatır, ilk çağrı ise o olayı
    /// sonsuza dek bekler. Bu yüzden sunucuyu yalnızca ilk çağrı alır ve bekleme host'un kapanma süresiyle sınırlıdır.
    /// </summary>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        var server = Interlocked.Exchange(ref _server, null);
        if (server is null)
        {
            return;
        }

        server.SendStop();
        try
        {
            await server.WaitForShutdownAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _log.LogWarning("Hangfire: sunucu kapanma süresi içinde durmadı; bırakılıyor.");
        }

        // WaitForShutdownAsync çağrıldığı için Dispose yeniden beklemez.
        server.Dispose();
    }

    private void Schedule()
    {
        // Süresi dolan oturum zaten ilk istekte tembel kapanır; iş, hiç dönmeyen oyuncunun oturumunu kapatır.
        _jobs.AddOrUpdate<CleanupJobs>(BossSessions, j => j.CloseExpiredBossSessionsAsync(CancellationToken.None), "*/10 * * * *");
        _jobs.AddOrUpdate<CleanupJobs>(RefreshTokens, j => j.DeleteExpiredRefreshTokensAsync(CancellationToken.None), Cron.Daily(2));
        _jobs.AddOrUpdate<CleanupJobs>(ActionRequests, j => j.DeleteOldActionRequestsAsync(CancellationToken.None), Cron.Daily(2, 30));
        _log.LogInformation("Hangfire: {Count} temizlik işi kuruldu ({Jobs}); depo PostgreSQL, şema {Schema}.", 3,
            string.Join(", ", BossSessions, RefreshTokens, ActionRequests), DependencyInjection.HangfireSchema);
    }
}

/// <summary>PostgreSQL bağlantı dizesi (Hangfire'ın arka plan kurulumu için).</summary>
internal sealed record PostgresConnectionString(string Value);
