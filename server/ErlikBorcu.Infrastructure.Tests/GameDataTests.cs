using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Domain.Accounts;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Rules;
using Hero = ErlikBorcu.Domain.Game.Hero;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ErlikBorcu.Infrastructure.Tests;

[Trait("Category", "Docker")]
public class GameDataTests : DatabaseTest
{
    private async Task<TestWorld> SeedAsync()
    {
        var world = TestWorld.Build();
        await using var db = Database.Context();
        world.AddTo(db);
        await db.SaveChangesAsync();
        return world;
    }

    [Fact]
    public async Task EveryTable_WritesAndReadsBack()
    {
        var w = await SeedAsync();
        await using var db = Database.Context();
        var id = w.Account.Id;

        var account = await db.Accounts.SingleAsync(a => a.Id == id);
        Assert.Equal(0, account.StateVersion);

        var g = await db.Generations.SingleAsync(x => x.AccountId == id);
        Assert.Equal((1, "Er", 20, 380L, 7L), (g.Number, g.HeirName, g.StartingBlackening, g.Embers, g.SoulEssence));
        Assert.Equal((true, 1, 1), (g.YsoldeArrived, g.YsoldeTrust, g.YsoldeAnswers));
        Assert.True(g.IsOpen);

        var karalik = await db.Set<Karalik>().SingleAsync(k => k.GenerationId == g.Id);
        Assert.Equal((20 - 3 + 10, 2), (karalik.Value, karalik.RecordedChanges));
        var log = await db.Set<KaralikLogEntry>().Where(l => l.GenerationId == g.Id).OrderBy(l => l.Sequence).ToListAsync();
        Assert.Equal(
            new[] { (BlackeningEvent.BuryFallenHero, "hero_0002", -3, 20, 17), (BlackeningEvent.Floor3Sacrifice, "", 10, 17, 27) },
            log.Select(l => (l.Event, l.Subject, l.Delta, l.Before, l.After)));

        var stats = await db.GenerationStats.SingleAsync(s => s.GenerationId == g.Id);
        Assert.Equal((3L, 0, 1, 1, 0), (stats.TotalRerolls, stats.HeroesMelted, stats.HeroesBuried, stats.Lies, stats.Bargains));

        var heroes = await db.Heroes.Where(h => h.AccountId == id).OrderBy(h => h.ContentId).ToListAsync();
        Assert.Equal(
            new[] { ("hero_0001", HeroClass.Vanguard, true, 2, HeroStatus.Alive), ("hero_0002", HeroClass.Wolf, false, 0, HeroStatus.Buried) },
            heroes.Select(h => (h.ContentId, h.Class, h.IsStory, h.Trust, h.Status)));

        var stone = await db.Graveyard.SingleAsync(s => s.AccountId == id);
        Assert.Equal((w.Buried.Id, g.Id, 4, 20, (string?)null), (stone.HeroId, stone.GenerationId, stone.DeathLayer, stone.MemoryBonusPermille, stone.DedicatedToMaiden));

        var choice = await db.StoryChoices.SingleAsync(c => c.AccountId == id);
        Assert.Equal((StoryChoiceId.Floor3, "kurban"), (choice.Choice, choice.Outcome));
        Assert.Equal(new[] { "kat3" }, await Database.QueryAsync("SELECT choice FROM story_choices"));

        var lord = await db.TamuLords.SingleAsync(l => l.AccountId == id);
        Assert.Equal((8, TamuLordKind.Written, (Guid?)null), (lord.Layer, lord.Kind, lord.SourceGenerationId));

        var item = await db.Items.SingleAsync(i => i.AccountId == id);
        var core = w.ItemCore;
        Assert.Equal(core.Id.Value, item.InstanceId);
        Assert.Equal((core.Rarity, core.Slot, core.SourceLayer.Value, core.RerollCount, true), (item.Rarity, item.Slot, item.SourceLayer, item.RerollCount, item.IsHeirloom));
        Assert.Equal(core.Affixes.Select(a => (a.Affix.Id.Value, a.Value.Raw)), item.Affixes.Select(a => (a.AffixId, a.ValueRaw)));
        // Tamu'dan düşen eşya katın atasının izini taşır; kahraman izi yalnızca izsiz eşyaya yazılır (F1-04).
        Assert.True(core.HasTrace);
        Assert.Equal((core.Trace!.Value.Kind, core.Trace.Value.Ancestor?.Value, core.Trace.Value.Hero?.Value, false),
            (item.TraceKind!.Value, item.TraceAncestor, item.TraceHero, item.TraceRead));
        Assert.Equal(w.Alive.Id, item.EquippedHeroId);

        var flag = await db.WorldFlags.SingleAsync(f => f.AccountId == id);
        Assert.Equal(("ledger.page_1", "open"), (flag.Key, flag.Value));

        var resources = await db.AccountResources.SingleAsync(r => r.AccountId == id);
        Assert.Equal((3, TestWorld.Now.AddDays(7), false), (resources.IncenseBalance, resources.WellLampUntil!.Value, resources.WellLampPermanent));

        var budget = await db.DailyBudgets.SingleAsync(b => b.AccountId == id);
        Assert.Equal((0, 20817L, 240L, 29_978_160L, 29_977_920L), (budget.QueueIndex, budget.GameDay, budget.UsedMinutes, budget.LastTickMinute, budget.LastVisitMinute));
    }

    [Fact]
    public async Task Items_AffixesAreStoredAsJsonb()
    {
        var w = await SeedAsync();

        var json = Assert.Single(await Database.QueryAsync("SELECT jsonb_typeof(affixes), jsonb_array_length(affixes) FROM items"));

        Assert.Equal($"array|{w.ItemCore.Affixes.Count}", json);
    }

    [Fact]
    public async Task StateVersion_RejectsWriteFromStaleVersion()
    {
        var w = await SeedAsync();
        await using var first = Database.Context();
        await using var second = Database.Context();
        var a = await first.Accounts.SingleAsync(x => x.Id == w.Account.Id);
        var b = await second.Accounts.SingleAsync(x => x.Id == w.Account.Id);

        a.BumpStateVersion();
        await first.SaveChangesAsync();
        b.BumpStateVersion();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
        Assert.Equal(new[] { "1" }, await Database.QueryAsync("SELECT state_version FROM accounts"));
    }

    [Fact]
    public async Task StateVersion_SequentialWritesIncrement()
    {
        var w = await SeedAsync();
        for (var i = 0; i < 3; i++)
        {
            await using var db = Database.Context();
            (await db.Accounts.SingleAsync(x => x.Id == w.Account.Id)).BumpStateVersion();
            await db.SaveChangesAsync();
        }

        Assert.Equal(new[] { "3" }, await Database.QueryAsync("SELECT state_version FROM accounts"));
    }

    [Fact]
    public async Task StoryChoice_SecondTimeInSameGeneration_IsRejectedByDatabase()
    {
        var w = await SeedAsync();
        await using var db = Database.Context();
        var g = await db.Generations.SingleAsync(x => x.Id == w.Generation.Id);

        // Domain kuralını atlayıp (boş "verilmiş seçimler" listesiyle) veritabanının da reddettiğini göster.
        db.StoryChoices.Add(StoryRules.Choose(g, Array.Empty<StoryChoice>(), StoryChoiceId.Floor3, "ret", TestWorld.Now));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        AssertViolation(error, PostgresErrorCodes.UniqueViolation, "ux_story_choices_generation_id_choice");
    }

    [Fact]
    public async Task StoryChoice_DifferentChoicesInSameGeneration_AreAllowed()
    {
        var w = await SeedAsync();
        await using var db = Database.Context();
        var g = await db.Generations.SingleAsync(x => x.Id == w.Generation.Id);
        var existing = await db.StoryChoices.Where(c => c.GenerationId == g.Id).ToListAsync();

        db.StoryChoices.Add(StoryRules.Choose(g, existing, StoryChoiceId.Floor6, "kabul", TestWorld.Now));
        db.StoryChoices.Add(StoryRules.Choose(g, existing, StoryChoiceId.Floor8, "dinle", TestWorld.Now));
        await db.SaveChangesAsync();

        Assert.Equal(new[] { "kat3", "kat6", "kat8" }, await Database.QueryAsync("SELECT choice FROM story_choices ORDER BY 1"));
    }

    [Fact]
    public async Task Succession_InOneTransaction_OpensNextGenerationAndAllowsChoicesAgain()
    {
        var w = await SeedAsync();
        await using (var db = Database.Context())
        {
            var g = await db.Generations.SingleAsync(x => x.Id == w.Generation.Id);
            var heirloom = await db.Items.SingleAsync(i => i.Id == w.Item.Id);
            var succession = LineageRules.Succeed(g, w.Blackening, Ending.Defiance, HeirLetter.TellTheTruth, "Ay Kız", heirloom, TestWorld.Now.AddDays(40));
            heirloom.Apply(w.ItemCore.ForSuccession(g.Number));
            db.Generations.Add(succession.Next.Generation);
            db.Set<Karalik>().Add(succession.Next.Karalik);
            db.GenerationStats.Add(succession.Next.Stats);
            db.StoryChoices.Add(StoryRules.Choose(succession.Next.Generation, Array.Empty<StoryChoice>(), StoryChoiceId.Floor3, "ret", TestWorld.Now.AddDays(41)));
            await db.SaveChangesAsync();
        }

        // Karşı Konmak (1), "Gerçeği anlat" (1), Yadigâr; ikinci kuşak açık.
        Assert.Equal(new[] { $"1|1|1|{w.Item.Id}|False", "2|∅|∅|∅|True" },
            await Database.QueryAsync("SELECT number, ending, letter_left, heirloom_item_id, ended_at IS NULL FROM generations ORDER BY number"));
        Assert.Equal(new[] { "1|27", "2|10" }, await Database.QueryAsync(
            "SELECT g.number, k.value FROM karalik k JOIN generations g ON g.id = k.generation_id ORDER BY 1"));
        Assert.Equal(new[] { $"2|True|0|1|∅" }, await Database.QueryAsync(
            "SELECT g.number, i.is_heirloom, i.trace_kind, i.trace_erlik_generation, i.equipped_hero_id FROM items i JOIN generations g ON g.id = i.generation_id"));
        Assert.Equal(new[] { "1|kat3", "2|kat3" }, await Database.QueryAsync(
            "SELECT g.number, c.choice FROM story_choices c JOIN generations g ON g.id = c.generation_id ORDER BY 1"));
        Assert.Equal(new[] { "1" }, await Database.QueryAsync("SELECT count(*) FROM graveyard"));
    }

    [Fact]
    public async Task Generation_SecondOpenGenerationForAccount_IsRejected()
    {
        var w = await SeedAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => Database.ExecuteAsync($"""
            INSERT INTO generations (id, account_id, number, heir_name, starting_blackening, started_at, embers, soul_essence,
                ysolde_arrived, ysolde_trust, ysolde_answers, ysolde_floor7_decided, ysolde_burials_since_arrival, intro_step, intro_variant)
            VALUES ('{Guid.NewGuid()}', '{w.Account.Id}', 2, 'İkinci', 30, now(), 0, 0, false, 0, 0, false, 0, 5, 0)
            """));

        Assert.Equal((PostgresErrorCodes.UniqueViolation, "ux_generations_open"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task GenerationScopedRow_CannotPointAtAnotherAccountsGeneration()
    {
        var w = await SeedAsync();
        var other = new Account(Guid.NewGuid(), TestWorld.Now);
        await using var db = Database.Context();
        db.Accounts.Add(other);
        db.Heroes.Add(new Hero(Guid.NewGuid(), other.Id, w.Generation.Id, "hero_0009", "Yabancı", HeroClass.Hunter, false, TestWorld.Now));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        AssertViolation(error, PostgresErrorCodes.ForeignKeyViolation, "FK_heroes_generations_account_id_generation_id");
    }

    [Fact]
    public async Task TamuLords_OneLordPerLayer()
    {
        var w = await SeedAsync();
        await using var db = Database.Context();
        db.TamuLords.Add(new TamuLord(Guid.NewGuid(), w.Account.Id, 8, TamuLordKind.PlayerData, w.Generation.Id, TestWorld.Now));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        AssertViolation(error, PostgresErrorCodes.UniqueViolation, "ux_tamu_lords_account_id_layer");
    }

    [Fact]
    public async Task Graveyard_HeroIsBuriedOnlyOnce()
    {
        var w = await SeedAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => Database.ExecuteAsync($"""
            INSERT INTO graveyard (id, account_id, generation_id, hero_id, death_layer, memory_bonus_permille, buried_at)
            VALUES ('{Guid.NewGuid()}', '{w.Account.Id}', '{w.Generation.Id}', '{w.Buried.Id}', 5, 0, now())
            """));

        Assert.Equal((PostgresErrorCodes.UniqueViolation, "ux_graveyard_hero_id"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Items_InstanceIdIsUniquePerAccount()
    {
        var w = await SeedAsync();
        await using var db = Database.Context();
        db.Items.Add(new InventoryItem(Guid.NewGuid(), w.Account.Id, w.Generation.Id, TestWorld.NewItem(42), TestWorld.Now));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        AssertViolation(error, PostgresErrorCodes.UniqueViolation, "ux_items_account_id_instance_id");
    }

    [Fact]
    public async Task DeletingAccount_RemovesAllItsRows()
    {
        var w = await SeedAsync();

        await Database.ExecuteAsync($"DELETE FROM accounts WHERE id = '{w.Account.Id}'");

        var counts = await Database.QueryAsync("""
            SELECT (SELECT count(*) FROM generations) + (SELECT count(*) FROM karalik) + (SELECT count(*) FROM karalik_log)
                 + (SELECT count(*) FROM heroes) + (SELECT count(*) FROM graveyard) + (SELECT count(*) FROM story_choices)
                 + (SELECT count(*) FROM tamu_lords) + (SELECT count(*) FROM items) + (SELECT count(*) FROM generation_stats)
                 + (SELECT count(*) FROM world_flags) + (SELECT count(*) FROM account_resources) + (SELECT count(*) FROM daily_budgets)
                 + (SELECT count(*) FROM lodge_state) + (SELECT count(*) FROM daily_counters) + (SELECT count(*) FROM door_heroes)
            """);
        Assert.Equal(new[] { "0" }, counts);
    }

    internal static void AssertViolation(DbUpdateException error, string sqlState, string constraint)
    {
        var pg = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal((sqlState, constraint), (pg.SqlState, pg.ConstraintName));
    }
}

/// <summary>
/// CHECK kısıtları: Domain'in izin vermediği değerleri doğrudan SQL ile yazmayı dener. Tek veritabanı, her durum geri
/// alınan bir transaction'da.
/// </summary>
[Trait("Category", "Docker")]
public class CheckConstraintTests : IClassFixture<CheckConstraintTests.Seeded>
{
    private readonly Seeded _seeded;

    public CheckConstraintTests(Seeded seeded) => _seeded = seeded;

    [Theory]
    [InlineData("UPDATE heroes SET trust = 6", "ck_heroes_trust")]
    [InlineData("UPDATE heroes SET trust = -1", "ck_heroes_trust")]
    [InlineData("UPDATE heroes SET status = 6", "ck_heroes_status")]
    [InlineData("UPDATE karalik SET value = 101", "ck_karalik_value")]
    [InlineData("UPDATE karalik SET value = -1", "ck_karalik_value")]
    [InlineData("UPDATE karalik_log SET after = 101", "ck_karalik_log_after")]
    [InlineData("UPDATE karalik_log SET before = -1", "ck_karalik_log_before")]
    [InlineData("UPDATE generations SET starting_blackening = 101", "ck_generations_starting_blackening")]
    [InlineData("UPDATE generations SET ysolde_trust = 6", "ck_generations_ysolde_trust")]
    [InlineData("UPDATE generations SET ysolde_answers = 3", "ck_generations_ysolde_answers")]
    [InlineData("UPDATE generations SET embers = -1", "ck_generations_embers")]
    [InlineData("UPDATE generations SET soul_essence = -1", "ck_generations_soul_essence")]
    [InlineData("UPDATE generations SET number = 0", "ck_generations_number")]
    [InlineData("UPDATE generations SET ending = 0", "ck_generations_closed")]
    [InlineData("UPDATE tamu_lords SET layer = 0", "ck_tamu_lords_layer")]
    [InlineData("UPDATE tamu_lords SET layer = 10", "ck_tamu_lords_layer")]
    [InlineData("UPDATE tamu_lords SET kind = 1", "ck_tamu_lords_player_data_source")]
    [InlineData("UPDATE tamu_lords SET kind = 3", "ck_tamu_lords_kind")]
    [InlineData("UPDATE story_choices SET choice = 'kat4'", "ck_story_choices_choice")]
    [InlineData("UPDATE story_choices SET outcome = ''", "ck_story_choices_outcome")]
    [InlineData("UPDATE graveyard SET death_layer = 10", "ck_graveyard_death_layer")]
    [InlineData("UPDATE graveyard SET memory_bonus_permille = -1", "ck_graveyard_memory_bonus")]
    [InlineData("UPDATE generation_stats SET lies = -1", "ck_generation_stats_non_negative")]
    [InlineData("UPDATE items SET reroll_count = -1", "ck_items_reroll_count")]
    [InlineData("UPDATE items SET rarity = 5", "ck_items_rarity")]
    [InlineData("UPDATE account_resources SET incense_balance = -1", "ck_account_resources_incense")]
    [InlineData("UPDATE daily_budgets SET used_minutes = 1441", "ck_daily_budgets_used_minutes")]
    [InlineData("UPDATE world_flags SET key = 'Büyük Harf'", "ck_world_flags_key")]
    [InlineData("UPDATE daily_counters SET ads = 4", "ck_daily_counters_ads")]
    [InlineData("UPDATE daily_counters SET daily_hero = 2", "ck_daily_counters_daily_hero")]
    [InlineData("UPDATE daily_counters SET lamp_incense = 2", "ck_daily_counters_lamp_incense")]
    [InlineData("UPDATE door_heroes SET status = 4, resolved_at = now()", "ck_door_heroes_status")]
    [InlineData("UPDATE door_heroes SET kind = 0", "ck_door_heroes_return")]
    [InlineData("UPDATE door_heroes SET number = 0", "ck_door_heroes_number")]
    [InlineData("UPDATE door_heroes SET resolved_at = now()", "ck_door_heroes_resolved")]
    [InlineData("UPDATE door_heroes SET status = 1, resolved_at = now()", "ck_door_heroes_accepted")]
    [InlineData("UPDATE lodge_state SET returns = -1", "ck_lodge_state_returns")]
    public async Task Rejects(string sql, string constraint)
    {
        await using var connection = new NpgsqlConnection(_seeded.Database.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(sql, connection, transaction);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

        Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (error.SqlState, error.ConstraintName));
    }

    [Theory]
    [InlineData("UPDATE heroes SET trust = 5")]
    [InlineData("UPDATE heroes SET status = 5")]
    [InlineData("UPDATE daily_counters SET ads = 3, lamp_incense = 1, daily_hero = 1")]
    [InlineData("UPDATE karalik SET value = 100")]
    [InlineData("UPDATE karalik SET value = 0")]
    [InlineData("UPDATE tamu_lords SET layer = 1")]
    [InlineData("UPDATE tamu_lords SET layer = 9")]
    public async Task AcceptsBoundaries(string sql)
    {
        await using var connection = new NpgsqlConnection(_seeded.Database.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(sql, connection, transaction);

        Assert.True(await command.ExecuteNonQueryAsync() > 0);
    }

    public sealed class Seeded : IAsyncLifetime
    {
        public PostgresDatabase Database { get; private set; } = null!;

        public async Task InitializeAsync()
        {
            Database = await PostgresDatabase.CreateAsync();
            try
            {
                await Database.MigrateAsync();
                await using var db = Database.Context();
                TestWorld.Build().AddTo(db);
                await db.SaveChangesAsync();
            }
            catch
            {
                await Database.DisposeAsync();
                throw;
            }
        }

        public async Task DisposeAsync() => await Database.DisposeAsync();
    }
}
