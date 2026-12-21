using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace ErlikBorcu.Infrastructure.Health;

internal sealed class RedisHealthCheck(IConnectionMultiplexer redis) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        // Bağlantı kopukken PING kuyruğa girer ve zaman aşımını bekletir; beklemeden bildir.
        if (!redis.IsConnected)
        {
            return HealthCheckResult.Unhealthy("Redis bağlantısı yok.");
        }

        await redis.GetDatabase().PingAsync().WaitAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
