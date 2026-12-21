using ErlikBorcu.Infrastructure.Health;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StackExchange.Redis;

namespace ErlikBorcu.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// PostgreSQL ve Redis bağlantılarını ve sağlık kontrollerini kaydeder.
    /// Gereken ayarlar: ConnectionStrings:Postgres ve ConnectionStrings:Redis.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var postgres = GetRequiredConnectionString(configuration, "Postgres");
        var redis = ConfigurationOptions.Parse(GetRequiredConnectionString(configuration, "Redis"));
        // Redis o an kapalıysa da uygulama çalışmayı sürdürsün, Redis gelince kendisi bağlansın.
        redis.AbortOnConnectFail = false;

        services.AddSingleton(_ => NpgsqlDataSource.Create(postgres));
        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redis));

        var timeout = TimeSpan.FromSeconds(5);
        services.AddHealthChecks()
            .AddCheck<PostgresHealthCheck>("postgres", timeout: timeout)
            .AddCheck<RedisHealthCheck>("redis", timeout: timeout);

        return services;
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
