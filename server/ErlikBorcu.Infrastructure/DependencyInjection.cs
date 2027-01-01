using ErlikBorcu.Application.Auth;
using ErlikBorcu.Application.Cleanup;
using ErlikBorcu.Application.Sync;
using ErlikBorcu.Infrastructure.Content;
using ErlikBorcu.Infrastructure.Health;
using ErlikBorcu.Infrastructure.Jobs;
using ErlikBorcu.Infrastructure.Persistence;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StackExchange.Redis;

namespace ErlikBorcu.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Hangfire'ın PostgreSQL şeması (oyun tablolarından ayrı; Hangfire kendisi kurar).</summary>
    public const string HangfireSchema = "hangfire";

    /// <summary>
    /// PostgreSQL (EF Core) ve Redis bağlantılarını, içerik paketini, Application portlarının uygulamalarını ve sağlık kontrollerini kaydeder.
    /// Gereken ayarlar: ConnectionStrings:Postgres ve ConnectionStrings:Redis.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var postgres = GetRequiredConnectionString(configuration, "Postgres");
        var redis = ConfigurationOptions.Parse(GetRequiredConnectionString(configuration, "Redis"));
        // Redis o an kapalıysa da uygulama çalışmayı sürdürsün, Redis gelince kendisi bağlansın.
        redis.AbortOnConnectFail = false;

        services.AddSingleton(_ => NpgsqlDataSource.Create(postgres));
        services.AddDbContext<ErlikDbContext>((sp, o) => o
            .UseNpgsql(sp.GetRequiredService<NpgsqlDataSource>())
            // Her uygulama örneği kendi iç sağlayıcısını kurar; testler süreç içinde onlarca örnek açtığı için uyarı
            // hata yerine günlüğe yazılır.
            .ConfigureWarnings(w => w.Log(CoreEventId.ManyServiceProvidersCreatedWarning)));
        services.AddScoped<IAuthStore, AuthStore>();
        services.AddScoped<IGameStore, GameStore>();
        services.AddScoped<ICleanupStore, CleanupStore>();
        // İçerik paketi ilk kullanımda yüklenir; Api açılışta ister, dosya yoksa uygulama açılmaz.
        services.AddSingleton(_ => ContentPackLoader.Load(configuration));
        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redis));

        var timeout = TimeSpan.FromSeconds(5);
        services.AddHealthChecks()
            .AddCheck<PostgresHealthCheck>("postgres", timeout: timeout)
            .AddCheck<RedisHealthCheck>("redis", timeout: timeout);

        // Zamanlanmış temizlik (F2-08): Hangfire, PostgreSQL deposuyla. Hangfire:Enabled false ise hiç kurulmaz (testler).
        if (HangfireEnabled(configuration))
        {
            services.AddHangfire(c => c
                .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings()
                // Şema açılışta değil, arka planda kurulur (CleanupSchedule): veritabanı kapalıyken de uygulama açılır.
                .UsePostgreSqlStorage(o => o.UseNpgsqlConnection(postgres),
                    new PostgreSqlStorageOptions { SchemaName = HangfireSchema, PrepareSchemaIfNecessary = false }));
            services.AddSingleton(new PostgresConnectionString(postgres));
            services.AddHostedService<CleanupSchedule>();
        }

        return services;
    }

    /// <summary>Hangfire (temizlik işleri) açık mı: <c>Hangfire:Enabled</c>, varsayılan açık.</summary>
    public static bool HangfireEnabled(IConfiguration configuration) => configuration.GetValue("Hangfire:Enabled", true);

    /// <summary>
    /// Bekleyen migration'ları uygular (açılışta; <c>Database:MigrateOnStartup</c> false değilse). Tek API örneği
    /// varsayılır; birden çok örnek olunca migration ayrı bir adıma taşınmalı.
    /// </summary>
    public static async Task MigrateDatabaseAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ErlikDbContext>().Database.MigrateAsync(ct);
    }

    private static string GetRequiredConnectionString(IConfiguration configuration, string name)
    {
        var value = configuration.GetConnectionString(name);
        return !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException(
                $"ConnectionStrings:{name} ayarı eksik. Ortam değişkeni: ConnectionStrings__{name}");
    }
}
