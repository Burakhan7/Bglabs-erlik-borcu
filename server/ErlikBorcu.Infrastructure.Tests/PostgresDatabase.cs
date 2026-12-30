using ErlikBorcu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ErlikBorcu.Infrastructure.Tests;

/// <summary>
/// Test başına boş bir PostgreSQL veritabanı: açılır, test biter bitmez silinir. Yönetici bağlantısı
/// ERLIK_TEST_POSTGRES'ten (CI: core-server'ın servis konteyneri; yerelde compose'un PostgreSQL'i).
/// </summary>
public sealed class PostgresDatabase : IAsyncDisposable
{
    public const string InitialAuth = "20261230132753_InitialAuth";

    private readonly string _admin;
    private readonly DbContextOptions<ErlikDbContext> _options;

    private PostgresDatabase(string admin, string name)
    {
        _admin = admin;
        Name = name;
        ConnectionString = new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString;
        _options = new DbContextOptionsBuilder<ErlikDbContext>().UseNpgsql(ConnectionString).Options;
    }

    public string Name { get; }

    public string ConnectionString { get; }

    public static async Task<PostgresDatabase> CreateAsync()
    {
        var admin = Environment.GetEnvironmentVariable("ERLIK_TEST_POSTGRES")
            ?? throw new InvalidOperationException(
                "ERLIK_TEST_POSTGRES tanımlı değil. Örnek: Host=127.0.0.1;Port=5432;Database=postgres;Username=erlik;Password=… (veritabanı açabilen kullanıcı)");
        var db = new PostgresDatabase(admin, "erlik_test_" + Guid.NewGuid().ToString("N"));
        await db.AdminAsync($"CREATE DATABASE \"{db.Name}\"");
        return db;
    }

    public ErlikDbContext Context() => new(_options);

    /// <summary>Bütün migration'lar ya da <paramref name="target"/>'a kadar olanlar.</summary>
    public async Task MigrateAsync(string? target = null)
    {
        await using var db = Context();
        await db.GetService<IMigrator>().MigrateAsync(target);
    }

    public async Task<int> ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteNonQueryAsync();
    }

    public async Task<List<string>> QueryAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            var cells = new string[reader.FieldCount];
            for (var i = 0; i < cells.Length; i++)
            {
                cells[i] = reader.IsDBNull(i) ? "∅" : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture)!;
            }

            rows.Add(string.Join("|", cells));
        }

        return rows;
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await AdminAsync($"DROP DATABASE IF EXISTS \"{Name}\" WITH (FORCE)");
    }

    private async Task AdminAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_admin);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

/// <summary>Test başına migrate edilmiş veritabanı (xUnit her test için yeni sınıf örneği açar).</summary>
public abstract class DatabaseTest : IAsyncLifetime
{
    protected PostgresDatabase Database { get; private set; } = null!;

    /// <summary>Boşsa bütün migration'lar uygulanır.</summary>
    protected virtual string? MigrateTo => null;

    protected virtual bool Migrate => true;

    public async Task InitializeAsync()
    {
        Database = await PostgresDatabase.CreateAsync();
        try
        {
            if (Migrate)
            {
                await Database.MigrateAsync(MigrateTo);
            }
        }
        catch
        {
            // xUnit, InitializeAsync hata verirse DisposeAsync'i çağırmaz.
            await Database.DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync() => await Database.DisposeAsync();
}
