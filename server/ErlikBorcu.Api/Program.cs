var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

// Ayakta mı kontrolü (docker-compose / yük dengeleyici için).
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();
