using System.Net;
using System.Reflection;
using System.Text.Json;
using ErlikBorcu.Api.Auth;
using ErlikBorcu.Api.Tests.Auth;
using ErlikBorcu.Application.Sync;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ErlikBorcu.Api.Tests.Privacy;

/// <summary>
/// Şema ve önbellek yüzeyleri (F2-07). Yayınlanan bir OpenAPI/Swagger belgesi yok. Yanıt sözleşmelerinde karalık adında
/// ya da karalık tipinden türeyen alan yok. İstemciye dönen hiçbir şey önbellekten (Redis, yanıt ya da çıktı önbelleği)
/// gelmiyor; Redis yalnızca sağlık denetiminde kullanılıyor.
/// </summary>
public sealed class SchemaAndCacheTests
{
    /// <summary>İstemcinin gördüğü bütün gövde tipleri; /health'in gövdesi adsız bir nesnedir (status, checks).</summary>
    private static readonly Type[] Responses =
    {
        typeof(SyncResponse), typeof(ActionError), typeof(TokenResponse), typeof(ErrorResponse), typeof(MeResponse),
    };

    [Fact]
    public async Task NoOpenApiDocument_IsPublished()
    {
        Assert.DoesNotContain(typeof(Program).Assembly.GetReferencedAssemblies(), a =>
            a.Name is not null && (a.Name.Contains("Swashbuckle", StringComparison.Ordinal) || a.Name.Contains("NSwag", StringComparison.Ordinal) ||
                                   a.Name == "Microsoft.AspNetCore.OpenApi"));
        using var api = new TestApi();
        using var client = api.CreateClient();
        var patterns = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().Select(e => e.RoutePattern.RawText ?? "");
        Assert.DoesNotContain(patterns, p => p.Contains("swagger", StringComparison.OrdinalIgnoreCase) || p.Contains("openapi", StringComparison.OrdinalIgnoreCase));

        foreach (var path in new[] { "/swagger", "/swagger/index.html", "/swagger/v1/swagger.json", "/openapi/v1.json", "/openapi.json" })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    /// <summary>
    /// Sözleşme ağacının her alanı: adı (JSON'daki snake_case hâliyle) karalık ya da blackening değil. Tipi Core'un
    /// Lineage ad alanından, Domain'den ya da bir enum değil; enum sayı olarak yazılır, kademe sırası bile sayı olarak gitmesin.
    /// </summary>
    [Fact]
    public void ResponseContracts_CarryNoKaralikNameOrType()
    {
        var problems = new List<string>();
        var seen = new HashSet<Type>();
        var queue = new Queue<Type>(Responses);
        while (queue.TryDequeue(out var type))
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
            {
                queue.Enqueue(type.GetGenericArguments()[0]);
                continue;
            }

            if (type.IsEnum)
            {
                problems.Add($"{type.Name}: enum");
                continue;
            }

            if (type.IsPrimitive || type == typeof(string) || type == typeof(Guid) || type == typeof(DateTimeOffset) || !seen.Add(type))
            {
                continue;
            }

            if (type.Namespace is "ErlikBorcu.Core.Lineage" || type.Assembly == typeof(ErlikBorcu.Domain.Game.Karalik).Assembly)
            {
                problems.Add($"{type.FullName}: Core/Domain tipi");
            }

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var name = JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name);
                if (PrivacyScan.ForbiddenName.IsMatch(name))
                {
                    problems.Add($"{type.Name}.{name}");
                }

                queue.Enqueue(property.PropertyType);
            }
        }

        Assert.Empty(problems);
        Assert.Contains(typeof(BossResultView), seen);
        Assert.Contains(typeof(TokenResponse), seen);
    }

    /// <summary>Uygulamanın kaydettiği bütün servisler: yanıt, çıktı ya da dağıtık önbellek yok (Redis önbellek olarak kayıtlı değil).</summary>
    [Fact]
    public void NoResponseCache_IsRegistered()
    {
        var registered = new List<ServiceDescriptor>();
        using (var api = new TestApi(services: s => registered.AddRange(s)))
        {
            _ = api.Services;
        }

        var cacheNamespaces = new[] { "Microsoft.AspNetCore.OutputCaching", "Microsoft.AspNetCore.ResponseCaching", "Microsoft.Extensions.Caching.Distributed",
            "Microsoft.Extensions.Caching.StackExchangeRedis" };
        Assert.NotEmpty(registered);
        Assert.DoesNotContain(registered, d => d.ServiceType.Namespace is { } ns && cacheNamespaces.Contains(ns));
        Assert.DoesNotContain(registered, d => d.ServiceType == typeof(Microsoft.Extensions.Caching.Distributed.IDistributedCache));
    }
}
