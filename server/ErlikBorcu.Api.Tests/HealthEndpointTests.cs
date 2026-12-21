using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ErlikBorcu.Api.Tests;

public class HealthEndpointTests
{
    /// <summary>
    /// Ayaktaki API'ye istek atar: yerelde ops/docker-compose.yml, CI'da core-server işi başlatır.
    /// Adres ERLIK_API_URL ile değiştirilebilir.
    /// </summary>
    [Fact]
    [Trait("Category", "Docker")]
    public async Task Health_Returns200_WhenComposeStackIsUp()
    {
        var baseUrl = Environment.GetEnvironmentVariable("ERLIK_API_URL") ?? "http://localhost:8080";
        using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Health_Returns503_WhenPostgresAndRedisAreDown()
    {
        // 1 numaralı portta dinleyen yok: bağlantı hemen reddedilir.
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b
            .UseSetting("ConnectionStrings:Postgres", "Host=127.0.0.1;Port=1;Username=x;Password=x;Timeout=2")
            .UseSetting("ConnectionStrings:Redis", "127.0.0.1:1,connectTimeout=500,connectRetry=0"));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
