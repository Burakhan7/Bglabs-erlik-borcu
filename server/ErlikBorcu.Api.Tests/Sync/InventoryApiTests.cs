using System.Net;
using System.Text.Json.Nodes;
using ErlikBorcu.Core.Anvil;
using ErlikBorcu.Core.Barks;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Seeds;
using ErlikBorcu.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ErlikBorcu.Api.Tests.Sync;

/// <summary>
/// Envanter uçları uçtan uca (F2-05): gerçek PostgreSQL, sahte saat. Kuşan, çıkar, erit, reroll; reroll'un sunucu
/// seed'inden gelmesi, yinelenen istek, aşırı reroll ve tam set Karalığı, seferdeki kahraman, yanıtta gizli alan olmaması.
/// </summary>
[Trait("Category", "Docker")]
public sealed class InventoryApiTests : PostgresApiTest
{
    private const string Equip = "/inventory/equip";
    private const string Unequip = "/inventory/unequip";
    private const string Melt = "/inventory/melt";
    private const string Reroll = "/inventory/reroll";

    /// <summary>Üreticiden koşula uyan ilk eşya; sabit seed: her çağrıda aynı eşya, aynı instance_id.</summary>
    private static ItemInstance Generate(Func<ItemInstance, bool> wanted, ulong seed = 1)
    {
        var generator = new ItemGenerator(Pack);
        var rng = new XorShift128Plus(seed);
        for (var i = 0; i < 300_000; i++)
        {
            var item = generator.Generate(Pack.Layers[i % Pack.Layers.Count], rng);
            if (wanted(item))
            {
                return item;
            }
        }

        throw new InvalidOperationException("Eşya bulunamadı.");
    }

    private static ItemInstance Rare(ulong seed = 1) => Generate(i => i.Rarity == Rarity.Rare && i.Slot == ItemSlot.Weapon && !i.IsSetPiece, seed);

    [Fact]
    public async Task EquipUnequip_AndPreviousItemReturns()
    {
        var player = await StartedAsync();
        var first = await GiveAsync(player, Rare(1));
        var second = await GiveAsync(player, Rare(2));
        var hero = player.HeroId(0);

        var a = await player.PostOkAsync(Equip, EquipBody(player, first, hero, "weapon"));
        Assert.Equal(hero, ItemIn(a, first)["equipped_hero"]!.GetValue<Guid>());
        var b = await player.PostOkAsync(Equip, EquipBody(player, second, hero, "weapon"));
        Assert.Null(ItemIn(b, first)["equipped_hero"]);
        Assert.Equal(hero, ItemIn(b, second)["equipped_hero"]!.GetValue<Guid>());

        var c = await player.PostOkAsync(Unequip, ItemBody(player, second));
        Assert.Null(ItemIn(c, second)["equipped_hero"]);
        Assert.Equal(new[] { "0" }, await QueryAsync($"SELECT count(*) FROM items WHERE account_id = '{player.AccountId}' AND equipped_hero_id IS NOT NULL"));
    }

    [Fact]
    public async Task Validation()
    {
        var player = await StartedAsync();
        var item = await GiveAsync(player, Rare());

        Assert.Equal("slot_must_be_weapon_armor_or_ring", await ErrorAsync(player, Equip, EquipBody(player, item, player.HeroId(0), "helmet"), HttpStatusCode.BadRequest));
        Assert.Equal("wrong_slot", await ErrorAsync(player, Equip, EquipBody(player, item, player.HeroId(0), "ring"), HttpStatusCode.BadRequest));
        Assert.Equal("unknown_item", await ErrorAsync(player, Melt, ItemBody(player, Guid.NewGuid()), HttpStatusCode.BadRequest));
        Assert.Equal("item_id_required", await ErrorAsync(player, Reroll, new { state_version = player.Version, request_id = Guid.NewGuid() }, HttpStatusCode.BadRequest));
        Assert.Equal("request_id_required", await ErrorAsync(player, Reroll, new { state_version = player.Version, item_id = item }, HttpStatusCode.BadRequest));
        Assert.Equal("not_equipped", await ErrorAsync(player, Unequip, ItemBody(player, item), HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Reroll_FirstSecondThird_AreTheSameEveryRun_FromTheServerSeed()
    {
        var a = await StartedAsync();
        var b = await StartedAsync();
        await CopyKolSeedAsync(a, b);
        var item = Rare();
        var results = new List<string[]>();
        foreach (var p in new[] { a, b })
        {
            await RichAsync(p);
            var id = await GiveAsync(p, item);
            var run = new List<string>();
            for (var n = 0; n < 3; n++)
            {
                // Her reroll'da yeni JWT (yeniden giriş gibi): sonuç değişmez.
                var body = await p.PostOkAsync(Reroll, ItemBody(p, id));
                run.Add(Affixes(body["anvil"]!["result"]!));
            }

            results.Add(run.ToArray());
        }

        Assert.Equal(results[0], results[1]);
        Assert.Equal(3, results[0].Distinct().Count());

        // Beklenen: kol_seed → REROLL(instance_id, sayaç), Core'un örsü; istemciden hiçbir girdi yok.
        var kol = RootSeeds.KolFromStored(unchecked((ulong)long.Parse((await QueryAsync($"SELECT kol_seed FROM accounts WHERE id = '{a.AccountId}'")).Single())));
        var anvil = new BlackAnvil(Pack);
        var expected = new List<string>();
        var core = item;
        for (var n = 0; n < 3; n++)
        {
            core = anvil.Reroll(core, kol.Reroll(core.Id.Value, (ulong)core.RerollCount).CreateRandom()).Item;
            expected.Add(string.Join(",", core.Affixes.Select(x => $"{x.Affix.Id.Value}={x.Value.Raw}")));
        }

        Assert.Equal(expected, results[0]);
    }

    [Fact]
    public async Task Reroll_NewAccountWithTheSameItemId_GetsADifferentResult()
    {
        var a = await StartedAsync();
        var c = await StartedAsync(); // başka kol_seed
        var item = Rare();
        var firsts = new List<string>();
        foreach (var p in new[] { a, c })
        {
            await RichAsync(p);
            var id = await GiveAsync(p, item);
            firsts.Add(Affixes((await p.PostOkAsync(Reroll, ItemBody(p, id)))["anvil"]!["result"]!));
        }

        // İki hesapta aynı eşya kimliği (instance_id), farklı kol_seed.
        Assert.Single(await QueryAsync("SELECT DISTINCT instance_id FROM items"));
        Assert.NotEqual(firsts[0], firsts[1]);
    }

    [Fact]
    public async Task Reroll_DuplicateRequestId_DoesNotRerollTwice()
    {
        var player = await StartedAsync();
        await RichAsync(player, 1000);
        var id = await GiveAsync(player, Rare());
        var body = ItemBody(player, id);

        var first = await player.PostOkAsync(Reroll, body);
        var second = await player.PostOkAsync(Reroll, body);

        Assert.Equal(first.ToJsonString(), second.ToJsonString());
        var cost = first["anvil"]!["embers_spent"]!.GetValue<long>();
        Assert.True(cost > 0);
        Assert.Equal(new[] { $"1|{1000 - cost}|1" }, await QueryAsync($"""
            SELECT i.reroll_count || '|' || g.embers || '|' || s.total_rerolls FROM items i
            JOIN generations g ON g.id = i.generation_id JOIN generation_stats s ON s.generation_id = g.id WHERE i.id = '{id}'
            """));
    }

    [Fact]
    public async Task Reroll_21st_AddsOneBlackening_Once()
    {
        var player = await StartedAsync();
        await RichAsync(player);
        var id = await GiveAsync(player, Rare());
        for (var n = 1; n <= 23; n++)
        {
            var body = await player.PostOkAsync(Reroll, ItemBody(player, id));
            Assert.Equal(new[] { n <= 20 ? "20" : "21" }, await QueryAsync($"SELECT value FROM karalik WHERE account_id = '{player.AccountId}'"));
            // Crow'un tepkisi (F3-06): 9'a kadar alay, 10-20 alay azalır, 21 ve üstü tedirginlik. Yanıtta sayaç ve Karalık yok.
            Assert.Equal(n <= 9 ? "mocking" : n <= 20 ? "waning" : "uneasy", body["anvil"]!["crow_tone"]!.GetValue<string>());
            Assert.DoesNotContain(Paths(body), p => p.Contains("reroll_count", StringComparison.Ordinal) || p.Contains("kara", StringComparison.Ordinal));
        }

        Assert.Equal(new[] { "1" }, await QueryAsync($"SELECT count(*) FROM karalik_log WHERE account_id = '{player.AccountId}' AND event = 3"));
        Assert.Equal(new[] { "23" }, await QueryAsync($"SELECT reroll_count FROM items WHERE id = '{id}'"));
    }

    [Fact]
    public async Task FullSet_OnePieceGivesZero_FullSetPlusFive_Once()
    {
        var player = await StartedAsync();
        // İçerikteki her yer tutucu set en az iki parçalı (F2-06): tek parça tam set sayılmaz.
        var sets = SetCatalog.FromContent(Pack).Sets;
        Assert.All(sets, s => Assert.True(s.Pieces.Count >= 2, $"{s.Id.Value}: {s.Pieces.Count} parça"));
        var set = sets[0];
        var pieces = new List<(Guid Id, string Slot)>();
        foreach (var piece in set.Pieces)
        {
            var core = Generate(i => i.IsSetPiece && i.BaseItem!.Id == piece.Id);
            pieces.Add((await GiveAsync(player, core), GameSummarySlot(core.Slot)));
        }

        const string karalik = "SELECT k.value || '|' || (SELECT count(*) FROM karalik_log l WHERE l.account_id = k.account_id AND l.event = 4) " +
            "FROM karalik k WHERE k.account_id = '{0}'";

        // 1 parça: +0.
        await player.PostOkAsync(Equip, EquipBody(player, pieces[0].Id, player.HeroId(0), pieces[0].Slot));
        Assert.Equal(new[] { "20|0" }, await QueryAsync(string.Format(karalik, player.AccountId)));

        // Tam set: +5.
        foreach (var (id, slot) in pieces.Skip(1))
        {
            await player.PostOkAsync(Equip, EquipBody(player, id, player.HeroId(0), slot));
        }

        Assert.Equal(new[] { "25|1" }, await QueryAsync(string.Format(karalik, player.AccountId)));
        await player.PostOkAsync(Unequip, ItemBody(player, pieces[0].Id));
        foreach (var (id, slot) in pieces)
        {
            await player.PostOkAsync(Equip, EquipBody(player, id, player.HeroId(1), slot));
        }

        // Çıkarıp yeniden giymek ve setin ikinci kahramana geçmesi: yine bir kez (çıkarınca geri düşmez).
        Assert.Equal(new[] { "25|1" }, await QueryAsync(string.Format(karalik, player.AccountId)));
        // Karalık yanıtta yine yalnızca hitap ve ayna.
        Assert.Equal("er|own_face", Standing(player.Last!)); // 25: kademe sınırı (0-25 er).
    }

    [Fact]
    public async Task HeroOnAnExpedition_GearIsLocked()
    {
        var player = await StartedAsync();
        await RichAsync(player);
        var worn = await GiveAsync(player, Rare(1));
        var loose = await GiveAsync(player, Rare(2));
        var deepWorn = await GiveAsync(player, Rare(3));
        await player.PostOkAsync(Equip, EquipBody(player, worn, player.HeroId(0), "weapon"));
        await player.PostOkAsync(Equip, EquipBody(player, deepWorn, player.HeroId(1), "weapon"));
        await player.PostOkAsync("/expeditions/ordinary/start", new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), queue_index = 0, hero_ids = new[] { player.HeroId(0) },
            layer = FirstLayerId, duration_minutes = 600,
        });
        await player.PostOkAsync("/expeditions/deep/start", new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), hero_ids = new[] { player.HeroId(1) }, layer = FirstLayerId, telling = "truth",
        });
        var before = await QueryAsync($"SELECT id || '|' || coalesce(equipped_hero_id::text, '-') || '|' || reroll_count || '|' || affixes::text FROM items WHERE account_id = '{player.AccountId}' ORDER BY id");

        var equip = await player.PostOkAsync(Equip, EquipBody(player, loose, player.HeroId(0), "weapon"), HttpStatusCode.Conflict);
        Assert.Equal(("hero_on_ordinary_expedition", player.HeroId(0)), (equip["error"]!.GetValue<string>(), equip["hero"]!.GetValue<Guid>()));
        Assert.Equal("hero_on_deep_expedition", await ErrorAsync(player, Equip, EquipBody(player, loose, player.HeroId(1), "weapon"), HttpStatusCode.Conflict));
        Assert.Equal("hero_on_ordinary_expedition", await ErrorAsync(player, Equip, EquipBody(player, worn, player.HeroId(2), "weapon"), HttpStatusCode.Conflict));
        Assert.Equal("hero_on_ordinary_expedition", await ErrorAsync(player, Unequip, ItemBody(player, worn), HttpStatusCode.Conflict));
        Assert.Equal("hero_on_deep_expedition", await ErrorAsync(player, Reroll, ItemBody(player, deepWorn), HttpStatusCode.Conflict));
        Assert.Equal("item_equipped", await ErrorAsync(player, Melt, ItemBody(player, worn), HttpStatusCode.Conflict));

        Assert.Equal(before, await QueryAsync($"SELECT id || '|' || coalesce(equipped_hero_id::text, '-') || '|' || reroll_count || '|' || affixes::text FROM items WHERE account_id = '{player.AccountId}' ORDER BY id"));
    }

    [Fact]
    public async Task Melt_GivesEmbers_AndTheItemLeavesTheList()
    {
        var player = await StartedAsync();
        var core = Rare();
        var id = await GiveAsync(player, core);
        var common = await GiveAsync(player, Generate(i => i.Rarity == Rarity.Common));

        // Fiyatlar yanıtta (F3-06): ekran eritme korunu ve reroll bedelini hesaplamaz. Common dövülemez: bedel yok.
        var listed = await player.SyncAsync(player.Version);
        var anvil = new BlackAnvil(Pack);
        Assert.Equal((anvil.MeltValue(core), (long?)anvil.RerollCost(core)),
            (ItemIn(listed, id)["melt_embers"]!.GetValue<long>(), ItemIn(listed, id)["reroll_cost"]?.GetValue<long>()));
        Assert.Null(ItemIn(listed, common)["reroll_cost"]);

        var body = await player.PostOkAsync(Melt, ItemBody(player, id));
        Assert.Null(body["anvil"]!["page_written"]);
        Assert.Null(body["anvil"]!["crow_tone"]);

        var expected = anvil.MeltValue(core);
        Assert.Equal(("melt", id, expected), (body["anvil"]!["action"]!.GetValue<string>(), body["anvil"]!["item"]!.GetValue<Guid>(),
            body["anvil"]!["embers_gained"]!.GetValue<long>()));
        Assert.Equal(expected, body["generation"]!["embers"]!.GetValue<long>());
        Assert.DoesNotContain(body["inventory"]!.AsArray(), i => i!["id"]!.GetValue<Guid>() == id);
        Assert.Equal(new[] { "0" }, await QueryAsync($"SELECT count(*) FROM items WHERE id = '{id}'"));
        Assert.Equal(new[] { "20" }, await QueryAsync($"SELECT value FROM karalik WHERE account_id = '{player.AccountId}'"));
    }

    [Fact]
    public async Task Responses_HaveNoHiddenFields()
    {
        var player = await StartedAsync();
        await RichAsync(player);
        var core = Rare();
        var id = await GiveAsync(player, core);
        var other = await GiveAsync(player, Rare(2));
        var responses = new List<JsonObject>
        {
            await player.PostOkAsync(Equip, EquipBody(player, id, player.HeroId(0), "weapon")),
            await player.PostOkAsync(Reroll, ItemBody(player, id)),
            await player.PostOkAsync(Unequip, ItemBody(player, id)),
            await player.PostOkAsync(Melt, ItemBody(player, other)),
        };

        var kol = long.Parse((await QueryAsync($"SELECT kol_seed FROM accounts WHERE id = '{player.AccountId}'")).Single());
        var instances = (await QueryAsync($"SELECT instance_id FROM items WHERE account_id = '{player.AccountId}'")).Select(long.Parse).Append(unchecked((long)Rare(2).Id.Value));
        var secrets = new[] { kol.ToString(), unchecked((ulong)kol).ToString(), unchecked((ulong)kol).ToString("x") }
            .Concat(instances.SelectMany(i => new[] { i.ToString(), unchecked((ulong)i).ToString(), unchecked((ulong)i).ToString("x16") }));
        foreach (var body in responses)
        {
            var text = body.ToJsonString();
            Assert.All(secrets, s => Assert.DoesNotContain(s, text, StringComparison.OrdinalIgnoreCase));
            // bark_seed (F3-03) istemciye bilerek giden günlük replik yaprağıdır; başka seed alanı yok.
            Assert.All(Paths(body).Where(p => p != "bark_seed"), p => Assert.DoesNotMatch("(?i)seed|kol|instance|reroll_count|blackening", p));
            _ = Standing(body);
        }

        Assert.Equal(new[] { "anvil", "anvil.action", "anvil.crow_tone", "anvil.embers_gained", "anvil.embers_spent", "anvil.item", "anvil.page_written", "anvil.result",
                "anvil.result.affixes", "anvil.result.affixes[]", "anvil.result.affixes[].affix", "anvil.result.affixes[].value",
                "anvil.result.equipped_hero", "anvil.result.heirloom", "anvil.result.id", "anvil.result.item", "anvil.result.melt_embers", "anvil.result.rarity", "anvil.result.reroll_cost",
                "anvil.result.set", "anvil.result.slot", "anvil.result.trace", "anvil.result.trace.ancestor", "anvil.result.trace.erlik_generation", "anvil.result.trace.hero", "anvil.result.trace.kind", "anvil.result.trace.read" },
            Paths(responses[1]).Where(p => p.StartsWith("anvil", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
    }

    private static string GameSummarySlot(ItemSlot slot) => slot switch
    {
        ItemSlot.Weapon => "weapon",
        ItemSlot.Armor => "armor",
        _ => "ring",
    };

    private static string Affixes(JsonNode item) =>
        string.Join(",", item["affixes"]!.AsArray().Select(a => $"{a!["affix"]!.GetValue<string>()}={a["value"]!.GetValue<long>()}"));

    private static JsonNode ItemIn(JsonObject body, Guid id) => body["inventory"]!.AsArray().Single(i => i!["id"]!.GetValue<Guid>() == id)!;

    private async Task<Player> StartedAsync()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        return player;
    }

    /// <summary>Kuşağa kor yazar (testin kurulumu; oyunda kor seferden ve eritmeden gelir).</summary>
    private Task RichAsync(Player player, long embers = 100_000) =>
        ExecuteAsync(ConnectionString, $"UPDATE generations SET embers = {embers} WHERE account_id = '{player.AccountId}' AND ended_at IS NULL");

    /// <summary>Eşyayı hesabın açık kuşağının envanterine koyar (testin kurulumu); opak kimliğini döner.</summary>
    private async Task<Guid> GiveAsync(Player player, ItemInstance item)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErlikDbContext>();
        var generation = db.Generations.Single(g => g.AccountId == player.AccountId && g.EndedAt == null);
        var stored = new InventoryItem(Guid.NewGuid(), player.AccountId, generation.Id, item, Api.Time.GetUtcNow());
        db.Items.Add(stored);
        await db.SaveChangesAsync();
        return stored.Id;
    }

    private static async Task<string> ErrorAsync(Player player, string path, object body, HttpStatusCode expected) =>
        (await player.PostOkAsync(path, body, expected))["error"]!.GetValue<string>();

    private static object EquipBody(Player player, Guid item, Guid hero, string slot) =>
        new { state_version = player.Version, request_id = Guid.NewGuid(), item_id = item, hero_id = hero, slot };

    private static object ItemBody(Player player, Guid item) => new { state_version = player.Version, request_id = Guid.NewGuid(), item_id = item };
}
