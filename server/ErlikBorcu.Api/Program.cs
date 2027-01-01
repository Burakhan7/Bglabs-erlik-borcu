using System.Text.Json;
using ErlikBorcu.Api.Auth;
using ErlikBorcu.Api.Sync;
using ErlikBorcu.Application;
using ErlikBorcu.Application.Auth;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Infrastructure;
using Hangfire;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddJwtAuthentication();
builder.Services.AddAuthRateLimits(builder.Configuration);
// Development dışında işlenmeyen istisna ayrıntısız bir ProblemDetails (500) olur: ileti, yığın ve iç değerler
// yanıta gitmez, yalnızca günlüğe yazılır (F2-07). Development'ta ASP.NET Core'un geliştirici sayfası açıktır.
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower);

// Staging'de API yalnızca Caddy'nin arkasından erişilir (host'a port açılmaz); gerçek istemci IP'si X-Forwarded-For'dadır.
var behindProxy = builder.Configuration.GetValue("ReverseProxy:Enabled", false);
if (behindProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownNetworks.Clear();
        o.KnownProxies.Clear();
    });
}

var app = builder.Build();

// İmza anahtarı yoksa, base64 değilse ya da 32 bayttan kısaysa uygulama burada durur (veritabanına dokunmadan).
_ = app.Services.GetRequiredService<IOptions<AuthOptions>>().Value;

// İçerik paketi (istemciyle aynı content.json) yoksa ya da bozuksa da burada durur.
_ = app.Services.GetRequiredService<ContentPack>();

if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
{
    await app.Services.MigrateDatabaseAsync();
}

if (behindProxy)
{
    app.UseForwardedHeaders();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler();
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// PostgreSQL ve Redis ayaktaysa 200, biri düşükse 503. Hata ayrıntısı yanıta değil günlüğe yazılır.
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = (context, report) => context.Response.WriteAsJsonAsync(new
    {
        status = report.Status.ToString(),
        checks = report.Entries.ToDictionary(e => e.Key, e => e.Value.Status.ToString()),
    }),
});

app.MapAuthEndpoints();
app.MapSyncEndpoints();
app.MapExpeditionEndpoints();
app.MapInventoryEndpoints();
app.MapBossEndpoints();
app.MapDoorEndpoints();
app.MapIntroEndpoints();

// Hangfire panosu (F2-08) yalnızca Development'ta ve yalnızca yerel istekte (Hangfire'ın varsayılan yetkisi); staging ve
// üretimde hiç bağlanmaz.
if (app.Environment.IsDevelopment() && ErlikBorcu.Infrastructure.DependencyInjection.HangfireEnabled(app.Configuration))
{
    app.UseHangfireDashboard("/hangfire");
}

app.Run();

/// <summary>Testlerin (WebApplicationFactory) uygulamayı başlatabilmesi için.</summary>
public partial class Program;
