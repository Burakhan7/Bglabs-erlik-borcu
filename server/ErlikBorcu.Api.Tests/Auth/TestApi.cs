using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ErlikBorcu.Api.Tests.Privacy;
using ErlikBorcu.Application.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace ErlikBorcu.Api.Tests.Auth;

/// <summary>
/// Süreç içi API. <paramref name="postgres"/> verilirse gerçek PostgreSQL (açılışta migration), verilmezse
/// <see cref="InMemoryAuthStore"/>. Saat <see cref="FakeTimeProvider"/>; hız sınırları testleri bozmasın diye yüksek.
/// Ortam varsayılan olarak Development'tır (<paramref name="environment"/> ile Staging/Production). Bütün günlük kayıtları
/// <see cref="Logs"/>'a da düşer; <paramref name="services"/> testin servis değişikliklerini uygular.
/// </summary>
public sealed class TestApi : WebApplicationFactory<Program>
{
    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private readonly string? _postgres;
    private readonly IReadOnlyDictionary<string, string?> _settings;
    private readonly string? _environment;
    private readonly Action<IServiceCollection>? _services;

    public TestApi(string? postgres = null, IReadOnlyDictionary<string, string?>? settings = null, string? environment = null,
        Action<IServiceCollection>? services = null)
    {
        _postgres = postgres;
        _settings = settings ?? new Dictionary<string, string?>();
        _environment = environment;
        _services = services;
    }

    /// <summary>Uygulamanın yazdığı bütün günlük kayıtları (yapılandırılmış özellikleriyle).</summary>
    public LogCapture Logs { get; } = new();

    public FakeTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);

    public InMemoryAuthStore Store { get; } = new();

    /// <summary>Her test çalıştırmasında yeni üretilir; depoya anahtar girmez.</summary>
    public static string NewSigningKey(int bytes = 48) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes));

    public static string NewInstallSecret(int bytes = 32) => AuthSecrets.Base64Url(RandomNumberGenerator.GetBytes(bytes));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Auth:SigningKey", NewSigningKey());
        builder.UseSetting("ConnectionStrings:Postgres", _postgres ?? "Host=127.0.0.1;Port=1;Username=x;Password=x;Timeout=2");
        builder.UseSetting("ConnectionStrings:Redis", "127.0.0.1:1,connectTimeout=500,connectRetry=0");
        builder.UseSetting("Database:MigrateOnStartup", _postgres == null ? "false" : "true");
        builder.UseSetting("RateLimits:Guest:PermitLimit", "1000");
        builder.UseSetting("RateLimits:Login:PermitLimit", "1000");
        // Zamanlanmış temizlik yalnızca onu deneyen testte açılır (işler elle tetiklenir).
        builder.UseSetting("Hangfire:Enabled", "false");
        // Giriş (F3-04) yalnızca onu deneyen testte açılır; diğerleri hesabı F3-04'ten önceki gibi hazır kadroyla açar.
        builder.UseSetting("Intro:Enabled", "false");
        foreach (var (key, value) in _settings)
        {
            builder.UseSetting(key, value);
        }

        if (_environment != null)
        {
            builder.UseEnvironment(_environment);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Time);
            services.AddSingleton<ILoggerProvider>(Logs);
            if (_postgres == null)
            {
                services.RemoveAll<IAuthStore>();
                services.AddSingleton<IAuthStore>(Store);
            }

            _services?.Invoke(services);
        });
    }
}

public sealed record TokenBody(Guid AccountId, string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt, string TokenType);

public sealed record ErrorBody(string Error);

public sealed record MeBody(Guid AccountId);

public static class HttpExtensions
{
    public static Task<HttpResponseMessage> PostJson(this HttpClient client, string path, object body) =>
        client.PostAsJsonAsync(path, body, TestApi.Json);

    public static async Task<T> Read<T>(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(TestApi.Json))!;

    public static async Task<HttpResponseMessage> GetMe(this HttpClient client, string? accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/me");
        if (accessToken != null)
        {
            request.Headers.Authorization = new("Bearer", accessToken);
        }

        return await client.SendAsync(request);
    }
}
