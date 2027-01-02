using ErlikBorcu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ErlikBorcu.Infrastructure.Tests;

public class MigrationModelTests
{
    /// <summary>Model değişip migration eklenmemişse kırılır (dotnet ef migrations add unutulmuş).</summary>
    [Fact]
    public void Migrations_MatchTheModel()
    {
        using var db = new ErlikDbContext(new DbContextOptionsBuilder<ErlikDbContext>().UseNpgsql("Host=localhost;Database=unused").Options);
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot?.Model;
        Assert.NotNull(snapshot);
        if (snapshot is IMutableModel mutable)
        {
            snapshot = mutable.FinalizeModel();
        }

        snapshot = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot);
        var differences = db.GetService<IMigrationsModelDiffer>()
            .GetDifferences(snapshot.GetRelationalModel(), db.GetService<IDesignTimeModel>().Model.GetRelationalModel());

        Assert.Empty(differences.Select(d => d.GetType().Name + " " + d));
    }

    [Fact]
    public void Migrations_AreInOrder()
    {
        using var db = new ErlikDbContext(new DbContextOptionsBuilder<ErlikDbContext>().UseNpgsql("Host=localhost;Database=unused").Options);

        Assert.Equal(new[] { PostgresDatabase.InitialAuth, MigrationTests.GameDataModel, MigrationTests.SyncState, MigrationTests.Expeditions,
            MigrationTests.BossSessions, MigrationTests.DoorAndDailyCounters, MigrationTests.IntroAndLedger,
            MigrationTests.LedgerScreen, MigrationTests.GoldenPit },
            db.Database.GetMigrations());
    }
}

/// <summary>İki yol: boş veritabanından sıfırdan, ve F2-01 şemasından (verisiyle) yükseltme. Sonuç şeması aynı olmalı.</summary>
[Trait("Category", "Docker")]
public class MigrationTests : DatabaseTest
{
    public const string GameDataModel = "20261230142726_GameDataModel";

    public const string SyncState = "20261230145327_SyncState";

    public const string Expeditions = "20261230153925_Expeditions";

    public const string BossSessions = "20261230183640_BossSessions";

    public const string DoorAndDailyCounters = "20270101135731_DoorAndDailyCounters";

    public const string IntroAndLedger = "20270101205939_IntroAndLedger";

    public const string LedgerScreen = "20270102115236_LedgerScreen";

    public const string GoldenPit = "20270102151033_GoldenPit";

    private static readonly string[] Tables =
    {
        "__EFMigrationsHistory", "account_resources", "accounts", "action_requests", "boss_sessions", "confrontations", "daily_budgets", "daily_counters", "deep_expeditions", "door_heroes", "floor_progress",
        "generation_stats", "generations", "graveyard",
        "guest_credentials", "heroes", "items", "karalik", "karalik_log", "ledger_pages", "ledger_paid", "lodge_state", "ordinary_expeditions", "refresh_tokens", "story_choices", "tamu_lords", "world_flags",
    };

    protected override bool Migrate => false;

    [Fact]
    public async Task FromEmptyDatabase_CreatesAllTables()
    {
        await Database.MigrateAsync();

        Assert.Equal(Tables, await TablesAsync(Database));
        Assert.Equal(new[] { PostgresDatabase.InitialAuth, GameDataModel, SyncState, Expeditions, BossSessions, DoorAndDailyCounters, IntroAndLedger, LedgerScreen, GoldenPit },
            await Database.QueryAsync("SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\" ORDER BY 1"));
    }

    [Fact]
    public async Task FromF201Schema_KeepsAuthDataAndStartsStateVersionAtZero()
    {
        await Database.MigrateAsync(PostgresDatabase.InitialAuth);
        var account = Guid.NewGuid();
        await Database.ExecuteAsync($"""
            INSERT INTO accounts (id, created_at) VALUES ('{account}', now());
            INSERT INTO guest_credentials (account_id, secret_hash, created_at) VALUES ('{account}', '\x0102', now());
            INSERT INTO refresh_tokens (id, account_id, family_id, token_hash, created_at, expires_at)
                VALUES ('{Guid.NewGuid()}', '{account}', '{Guid.NewGuid()}', '\x0304', now(), now() + interval '30 days');
            """);

        await Database.MigrateAsync();

        Assert.Equal(Tables, await TablesAsync(Database));
        Assert.Equal(new[] { $"{account}|0" }, await Database.QueryAsync("SELECT id, state_version FROM accounts"));
        Assert.Equal(new[] { "1|1" }, await Database.QueryAsync(
            "SELECT (SELECT count(*) FROM guest_credentials), (SELECT count(*) FROM refresh_tokens)"));

        // F2-01'den kalan hesaba oyun verisi yazılabilir.
        await using var db = Database.Context();
        var start = ErlikBorcu.Domain.Game.Rules.LineageRules.StartFirst(account, "Er", TestWorld.Now);
        db.Generations.Add(start.Generation);
        db.Set<ErlikBorcu.Domain.Game.Karalik>().Add(start.Karalik);
        db.GenerationStats.Add(start.Stats);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task FromF202Schema_GivesEachAccountItsOwnRandomKolSeed()
    {
        await Database.MigrateAsync(GameDataModel);
        var accounts = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
        await Database.ExecuteAsync(string.Join("\n", accounts.Select(a => $"INSERT INTO accounts (id, created_at) VALUES ('{a}', now());")));

        await Database.MigrateAsync();

        var seeds = await Database.QueryAsync("SELECT kol_seed FROM accounts");
        Assert.Equal(accounts.Length, seeds.Count);
        Assert.Equal(seeds.Count, seeds.Distinct().Count());
        Assert.DoesNotContain("0", seeds);
        // Sütunda varsayılan kalmaz: kol_seed'siz hesap yazılamaz.
        Assert.Equal(new[] { "∅" }, await Database.QueryAsync(
            "SELECT column_default FROM information_schema.columns WHERE table_name = 'accounts' AND column_name = 'kol_seed'"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() =>
            Database.ExecuteAsync($"INSERT INTO accounts (id, created_at) VALUES ('{Guid.NewGuid()}', now())"));
    }

    /// <summary>
    /// F3-04: girişten önce açılmış kuşakların girişi bitmiş sayılır (intro_step 5 = done, hikâye anı yok); kadroları ve
    /// kapıdaki kahramanları olduğu gibi kalır. Sütunda varsayılan kalmaz: yeni kuşak adımı açıkça yazar.
    /// </summary>
    [Fact]
    public async Task FromF208Schema_MarksExistingGenerationsIntroDone()
    {
        await Database.MigrateAsync(DoorAndDailyCounters);
        var account = Guid.NewGuid();
        var generation = Guid.NewGuid();
        await Database.ExecuteAsync($"""
            INSERT INTO accounts (id, created_at, kol_seed) VALUES ('{account}', now(), 12345);
            INSERT INTO generations (id, account_id, number, heir_name, starting_blackening, started_at, descent_number, expeditions_started,
                deep_expeditions_started, embers, soul_essence, ysolde_arrived, ysolde_trust, ysolde_answers, ysolde_floor7_decided,
                ysolde_burials_since_arrival, anvil_heat_layers)
                VALUES ('{generation}', '{account}', 1, 'Er', 20, now(), 0, 4, 0, 250, 0, false, 0, 0, false, 0, 0);
            INSERT INTO heroes (id, account_id, generation_id, content_id, name, class, is_story, status, trust, created_at)
                VALUES ('{Guid.NewGuid()}', '{account}', '{generation}', 'hero_0001', 'Maren', 2, true, 0, 0, now());
            """);

        await Database.MigrateAsync();

        Assert.Equal(new[] { "5|0|∅|∅|∅|∅" }, await Database.QueryAsync(
            "SELECT intro_step, intro_variant, intro_hero_id, tutorial_started_at, intro_completed_at, intro_returns_at_done FROM generations"));
        Assert.Equal(new[] { "∅" }, await Database.QueryAsync(
            "SELECT column_default FROM information_schema.columns WHERE table_name = 'generations' AND column_name = 'intro_step'"));
        Assert.Equal(new[] { "1|250|4" }, await Database.QueryAsync(
            "SELECT (SELECT count(*) FROM heroes), embers, expeditions_started FROM generations"));

        await using var db = Database.Context();
        var loaded = await db.Generations.SingleAsync();
        Assert.Equal(ErlikBorcu.Domain.Game.IntroStep.Done, loaded.IntroStep);
        Assert.Null(loaded.IntroReturnsAtDone);
    }

    /// <summary>
    /// F3-07: F3-04'te yalnızca girişin ilk eritmesi sayfa yazıyordu; sayfa Goldblack'in anısıydı ve metni sunucudaydı. Göç
    /// metni kaldırır, sayfayı Goldblack'in ilk anısına (ani_0001) bağlar, ilk eritme satırı o sayfayı anar.
    /// </summary>
    [Fact]
    public async Task FromF304Schema_BindsTheIntroPageToGoldblacksFirstMemory()
    {
        await Database.MigrateAsync(DoorAndDailyCounters);
        var account = Guid.NewGuid();
        var generation = Guid.NewGuid();
        await Database.ExecuteAsync($"""
            INSERT INTO accounts (id, created_at, kol_seed) VALUES ('{account}', now(), 12345);
            INSERT INTO generations (id, account_id, number, heir_name, starting_blackening, started_at, descent_number, expeditions_started,
                deep_expeditions_started, embers, soul_essence, ysolde_arrived, ysolde_trust, ysolde_answers, ysolde_floor7_decided,
                ysolde_burials_since_arrival, anvil_heat_layers)
                VALUES ('{generation}', '{account}', 1, 'Er', 20, now(), 0, 4, 0, 250, 0, false, 0, 0, false, 0, 0);
            """);
        await Database.MigrateAsync(IntroAndLedger);
        await Database.ExecuteAsync($"""
            INSERT INTO ledger_pages (id, account_id, generation_id, number, ancestor, text, written_at)
                VALUES ('{Guid.NewGuid()}', '{account}', '{generation}', 1, 'soz_0012', '[PH] Goldblack''in bir anısı.', now());
            INSERT INTO ledger_paid (id, account_id, generation_id, number, source, written_at)
                VALUES ('{Guid.NewGuid()}', '{account}', '{generation}', 1, 0, now());
            """);

        await Database.MigrateAsync();

        Assert.Equal(new[] { "1|0|ani_0001|soz_0012" }, await Database.QueryAsync("SELECT number, kind, memory_id, ancestor FROM ledger_pages"));
        Assert.Equal(new[] { "1|0|1|∅|∅|∅|∅" }, await Database.QueryAsync(
            "SELECT number, source, page_number, item_id, slot, rarity, hero_name FROM ledger_paid"));
        Assert.Empty(await Database.QueryAsync(
            "SELECT column_name FROM information_schema.columns WHERE table_name = 'ledger_pages' AND column_name = 'text'"));

        await using var db = Database.Context();
        var page = await db.LedgerPages.SingleAsync();
        Assert.Equal((ErlikBorcu.Domain.Game.LedgerPageKind.AncestorMemory, "ani_0001"), (page.Kind, page.MemoryId));
    }

    [Fact]
    public async Task BothPaths_ProduceTheSameSchema()
    {
        await Database.MigrateAsync();
        await using var upgraded = await PostgresDatabase.CreateAsync();
        try
        {
            await upgraded.MigrateAsync(PostgresDatabase.InitialAuth);
            await upgraded.MigrateAsync();

            Assert.Equal(await SchemaAsync(Database), await SchemaAsync(upgraded));
        }
        finally
        {
            await upgraded.DisposeAsync();
        }
    }

    [Fact]
    public async Task Down_ReturnsToF201Schema()
    {
        await Database.MigrateAsync();
        await Database.MigrateAsync(PostgresDatabase.InitialAuth);

        Assert.Equal(new[] { "__EFMigrationsHistory", "accounts", "guest_credentials", "refresh_tokens" }, await TablesAsync(Database));
        Assert.Empty(await Database.QueryAsync(
            "SELECT 1 FROM information_schema.columns WHERE table_name = 'accounts' AND column_name = 'state_version'"));
    }

    private static async Task<List<string>> TablesAsync(PostgresDatabase db)
    {
        var tables = await db.QueryAsync("SELECT table_name FROM information_schema.tables WHERE table_schema = 'public'");
        tables.Sort(StringComparer.Ordinal);
        return tables;
    }

    /// <summary>Sütunlar (tip, boşluk, varsayılan), kısıtlar ve indeksler; sıralı.</summary>
    private static async Task<List<string>> SchemaAsync(PostgresDatabase db)
    {
        var rows = new List<string>();
        rows.AddRange(await db.QueryAsync("""
            SELECT 'col', table_name, column_name, data_type, coalesce(character_maximum_length, 0), is_nullable, coalesce(column_default, '')
            FROM information_schema.columns WHERE table_schema = 'public'
            """));
        rows.AddRange(await db.QueryAsync("""
            SELECT 'con', conrelid::regclass::text, conname, pg_get_constraintdef(oid)
            FROM pg_constraint WHERE connamespace = 'public'::regnamespace
            """));
        rows.AddRange(await db.QueryAsync("SELECT 'idx', tablename, indexname, indexdef FROM pg_indexes WHERE schemaname = 'public'"));
        rows.Sort(StringComparer.Ordinal);
        return rows;
    }
}
