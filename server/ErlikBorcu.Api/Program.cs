using ErlikBorcu.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

// PostgreSQL ve Redis ayaktaysa 200, biri düşükse 503. Hata ayrıntısı yanıta değil günlüğe yazılır.
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = (context, report) => context.Response.WriteAsJsonAsync(new
    {
        status = report.Status.ToString(),
        checks = report.Entries.ToDictionary(e => e.Key, e => e.Value.Status.ToString()),
    }),
});

app.Run();

/// <summary>Testlerin (WebApplicationFactory) uygulamayı başlatabilmesi için.</summary>
public partial class Program;
