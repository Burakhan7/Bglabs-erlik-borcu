using System.Net;
using System.Text.Json.Nodes;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Application.Sync;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;
using Microsoft.Extensions.DependencyInjection;

namespace ErlikBorcu.Api.Tests.Sync;

/// <summary>
/// Sefer uçları uçtan uca (F2-04): gerçek PostgreSQL, sahte saat. Derin sefer yuvası, gerçek/yalan, dönüş, ölüm kararı,
/// yinelenen istek, aynı seed + aynı girdi, yanıtta gizli alan olmaması.
/// </summary>
[Trait("Category", "Docker")]
public sealed class ExpeditionApiTests : PostgresApiTest
{
    private const string Ordinary = "/expeditions/ordinary/start";
    private const string Deep = "/expeditions/deep/start";
    private const string Collect = "/expeditions/collect";
    private const string Decide = "/expeditions/death-decision";

    /// <summary>Derin seferde kadronun ilk kahramanını (gerçeği söyleyerek) öldüren ilk kol_seed ve o kahramanın adı.</summary>
    private static (long Kol, string Hero)? _deadlySeed;

    /// <summary>
    /// Ölümcül kol_seed'i gerçek depo ve Domain üzerinden arar: bir yoklama hesabının kol_seed'i değiştirilir, oturum
    /// açılır, ilk kuşak + derin sefer + dönüş bellekte oynanır ve oturum kaydedilmeden kapanır (geri alınır).
    /// </summary>
    private async Task<(long Kol, string Hero)> DeadlySeedAsync()
    {
        if (_deadlySeed is { } found)
        {
            return found;
        }

        var probe = await RegisterAsync();
        Assert.True(HeirName.TryCreate(Heir, out var heir));
        for (long kol = 1; kol < 5000; kol++)
        {
            await ExecuteAsync(ConnectionString, $"UPDATE accounts SET kol_seed = {kol} WHERE id = '{probe.AccountId}'");
            await using var scope = Api.Services.CreateAsyncScope();
            await using var session = (await scope.ServiceProvider.GetRequiredService<IGameStore>().OpenAsync(probe.AccountId, default))!;
            var s = session.State;
            s.Sync(Pack, T0, heir);
            var hero = s.Heroes[0];
            Assert.True(s.StartDeep(Pack, new[] { hero.Id }, FirstLayerId, DeepTelling.Truth, T0).Accepted);
            if (s.Collect(Pack, CollectKind.Deep, null, T0.AddMinutes(DeepRules.DurationMinutes)).Fallen is not null)
            {
                _deadlySeed = (kol, hero.Name);
                return (kol, hero.Name);
            }
        }

        throw new InvalidOperationException("Ölen derin sefer bulunamadı.");
    }

    [Fact]
    public async Task FirstSync_RequiresAValidHeirName()
    {
        var player = await RegisterAsync();

        var missing = await player.PostOkAsync("/sync", new { state_version = 0 }, HttpStatusCode.BadRequest);
        var invalid = await player.PostOkAsync("/sync", new { state_version = 0, heir_name = "<script>" }, HttpStatusCode.BadRequest);
        var tooLong = await player.PostOkAsync("/sync", new { state_version = 0, heir_name = new string('a', 21) }, HttpStatusCode.BadRequest);

        Assert.Equal("heir_name_required", missing["error"]!.GetValue<string>());
        Assert.Equal("invalid_heir_name", invalid["error"]!.GetValue<string>());
        Assert.Equal("invalid_heir_name", tooLong["error"]!.GetValue<string>());
        Assert.Equal(new[] { "0" }, await QueryAsync($"SELECT count(*) FROM generations WHERE account_id = '{player.AccountId}'"));

        var padded = await player.PostOkAsync("/sync", new { state_version = 0, heir_name = " Ay" }, HttpStatusCode.BadRequest);
        Assert.Equal("invalid_heir_name", padded["error"]!.GetValue<string>());
        var body = await player.PostOkAsync("/sync", new { state_version = 0, heir_name = "Ay Kağan" });
        Assert.Equal("Ay Kağan", body["generation"]!["heir_name"]!.GetValue<string>());
        // Sonraki sync'lerde ad okunmaz.
        var again = await player.PostOkAsync("/sync", new { state_version = 1, heir_name = "Başka" });
        Assert.Equal("Ay Kağan", again["generation"]!["heir_name"]!.GetValue<string>());
    }

    [Fact]
    public async Task Ordinary_StartsAndCollects_WithOpaqueItemIds()
    {
        var player = await StartedAsync();
        var started = await player.PostOkAsync(Ordinary, OrdinaryBody(player, 600, player.HeroId(0), player.HeroId(1)));
        Assert.Equal(2, started["state_version"]!.GetValue<long>());
        Assert.Equal(600, Queue(started)["expedition"]!["duration_minutes"]!.GetValue<int>());

        Api.Time.Advance(TimeSpan.FromMinutes(600));
        var collected = await player.PostOkAsync(Collect, new { state_version = player.Version, request_id = Guid.NewGuid(), kind = "ordinary", queue_index = 0 });

        var c = collected["collected"]!;
        Assert.Equal("ordinary", c["kind"]!.GetValue<string>());
        Assert.False(c["defeated"]!.GetValue<bool>());
        Assert.True(c["embers"]!.GetValue<long>() > 0);
        Assert.Equal(c["embers"]!.GetValue<long>(), collected["generation"]!["embers"]!.GetValue<long>());
        var items = c["items"]!.AsArray();
        Assert.NotEmpty(items);
        Assert.Equal(items.Select(i => i!["id"]!.GetValue<Guid>()).Order(),
            collected["inventory"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()).Order());
        Assert.Null(Queue(collected)["expedition"]);
        // Kimlikler veritabanındaki items.id; instance_id (RNG yaprağı) değil ve yanıtta yok.
        var rows = await QueryAsync($"SELECT id, instance_id FROM items WHERE account_id = '{player.AccountId}'", columns: 2);
        Assert.Equal(items.Select(i => i!["id"]!.GetValue<Guid>().ToString()).Order(), rows.Where((_, i) => i % 2 == 0).Order());
        AssertNoSecrets(collected, await SecretsAsync(player), rows.Where((_, i) => i % 2 == 1));
    }

    [Fact]
    public async Task Ordinary_Rejections()
    {
        var player = await StartedAsync();
        var hero = player.HeroId(0);

        Assert.Equal("invalid_duration", (await player.PostOkAsync(Ordinary, OrdinaryBody(player, 1441, hero), HttpStatusCode.BadRequest))["error"]!.GetValue<string>());
        Assert.Equal("unknown_hero", (await player.PostOkAsync(Ordinary, OrdinaryBody(player, 60, Guid.NewGuid()), HttpStatusCode.BadRequest))["error"]!.GetValue<string>());
        Assert.Equal("unknown_layer", (await player.PostOkAsync(Ordinary, new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), queue_index = 0, hero_ids = new[] { hero }, layer = "kat_0999", duration_minutes = 60,
        }, HttpStatusCode.BadRequest))["error"]!.GetValue<string>());
        Assert.Equal("hero_ids_and_layer_required", (await player.PostOkAsync(Deep, new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), hero_id = hero, layer = FirstLayerId, telling = "truth",
        }, HttpStatusCode.BadRequest))["error"]!.GetValue<string>());
        Assert.Equal("request_id_required", (await player.PostOkAsync(Ordinary, new
        {
            state_version = player.Version, queue_index = 0, hero_ids = new[] { hero }, layer = FirstLayerId, duration_minutes = 60,
        }, HttpStatusCode.BadRequest))["error"]!.GetValue<string>());

        await player.PostOkAsync(Ordinary, OrdinaryBody(player, 60, hero));
        var busy = await player.PostOkAsync(Ordinary, OrdinaryBody(player, 60, player.HeroId(1)), HttpStatusCode.Conflict);
        Assert.Equal(("queue_busy", player.Version), (busy["error"]!.GetValue<string>(), busy["state_version"]!.GetValue<long>()));

        var stale = await player.PostOkAsync(Ordinary, OrdinaryBody(player, 60, player.HeroId(1)) with { state_version = 1 }, HttpStatusCode.Conflict);
        Assert.Equal("stale_state_version", stale["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task Deep_TwoAtOnce_SecondIsRejected()
    {
        var player = await StartedAsync();
        var first = await player.PostOkAsync(Deep, DeepBody(player, player.HeroId(0), "truth"));
        Assert.Equal(DeepRules.DurationMinutes, first["deep"]!["duration_minutes"]!.GetValue<int>());
        Assert.Equal("truth", first["deep"]!["telling"]!.GetValue<string>());

        var second = await player.PostOkAsync(Deep, DeepBody(player, player.HeroId(1), "truth"), HttpStatusCode.Conflict);

        Assert.Equal("deep_slot_occupied", second["error"]!.GetValue<string>());
        Assert.Equal(player.Version, second["state_version"]!.GetValue<long>());
        Assert.Equal(new[] { "1" }, await QueryAsync($"SELECT count(*) FROM deep_expeditions WHERE account_id = '{player.AccountId}'"));

        // Aynı kahraman sıradan sefere de çıkamaz.
        var busy = await player.PostOkAsync(Ordinary, OrdinaryBody(player, 60, player.HeroId(0)), HttpStatusCode.Conflict);
        Assert.Equal(("hero_on_deep_expedition", player.HeroId(0)), (busy["error"]!.GetValue<string>(), busy["hero"]!.GetValue<Guid>()));
    }

    [Fact]
    public async Task Deep_ConcurrentStarts_OnlyOneWins()
    {
        var player = await StartedAsync();
        await player.RefreshAsync();
        var bodies = Enumerable.Range(0, 3).Select(i => DeepBody(player, player.HeroId(i % 2), "truth")).ToArray();

        var responses = await Task.WhenAll(bodies.Select(b => player.PostAsync(Deep, b, refresh: false)));
        try
        {
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        }
        finally
        {
            foreach (var r in responses)
            {
                r.Dispose();
            }
        }

        Assert.Equal(new[] { "1|2" }, await QueryAsync($"""
            SELECT (SELECT count(*) FROM deep_expeditions WHERE account_id = a.id) || '|' || a.state_version FROM accounts a WHERE a.id = '{player.AccountId}'
            """));
    }

    [Fact]
    public async Task Deep_LieAddsTwoBlackening_TruthNone()
    {
        var truth = await StartedAsync();
        var lie = await StartedAsync();

        var t = await truth.PostOkAsync(Deep, DeepBody(truth, truth.HeroId(0), "truth"));
        var l = await lie.PostOkAsync(Deep, DeepBody(lie, lie.HeroId(0), "lie"));

        Assert.Equal(new[] { "20|0" }, await KaralikAsync(truth));
        Assert.Equal(new[] { "22|1" }, await KaralikAsync(lie));
        Assert.Equal(1, t["heroes"]![0]!["trust"]!.GetValue<int>());
        Assert.Equal(0, l["heroes"]![0]!["trust"]!.GetValue<int>());
        // Teklif görünmez; Karalık yalnızca kademe/hitap/ayna (20 ve 22 aynı kademede).
        Assert.Equal(Standing(t), Standing(l));
        Assert.DoesNotContain("22", Standing(l));
    }

    [Fact]
    public async Task Deep_GoesWithATeam_LieWrittenOnce()
    {
        var player = await StartedAsync();
        var team = new[] { player.HeroId(0), player.HeroId(1), player.HeroId(2) };

        var started = await player.PostOkAsync(Deep, DeepTeam(player, "lie", team));

        Assert.Equal(team.Order(), started["deep"]!["team"]!.AsArray().Select(h => h!.GetValue<Guid>()).Order());
        // Yalan sefer başına bir kez: üç kişilik takımda da +2 ve tek günlük satırı.
        Assert.Equal(new[] { "22|1" }, await KaralikAsync(player));
        Assert.Equal(new[] { "1" }, await QueryAsync($"SELECT count(*) FROM karalik_log WHERE account_id = '{player.AccountId}' AND event = 2"));
        Assert.Equal(new[] { "3" }, await QueryAsync($"SELECT jsonb_array_length(team) FROM deep_expeditions WHERE account_id = '{player.AccountId}'"));

        var tooMany = await player.PostOkAsync(Deep, DeepTeam(player, "truth", team.Append(Guid.NewGuid()).Append(Guid.NewGuid()).ToArray()),
            HttpStatusCode.BadRequest);
        Assert.Equal("invalid_team", tooMany["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task SameHero_CannotGoOnDeepAndOrdinaryAtOnce()
    {
        var player = await StartedAsync();
        await player.PostOkAsync(Deep, DeepTeam(player, "truth", player.HeroId(0), player.HeroId(1)));

        var ordinary = await player.PostOkAsync(Ordinary, OrdinaryBody(player, 60, player.HeroId(2), player.HeroId(1)), HttpStatusCode.Conflict);
        Assert.Equal(("hero_on_deep_expedition", player.HeroId(1)), (ordinary["error"]!.GetValue<string>(), ordinary["hero"]!.GetValue<Guid>()));
        Assert.Equal(new[] { "0" }, await QueryAsync($"SELECT count(*) FROM ordinary_expeditions WHERE account_id = '{player.AccountId}'"));

        var other = await StartedAsync();
        await other.PostOkAsync(Ordinary, OrdinaryBody(other, 600, other.HeroId(2)));
        var deep = await other.PostOkAsync(Deep, DeepTeam(other, "lie", other.HeroId(0), other.HeroId(2)), HttpStatusCode.Conflict);
        Assert.Equal(("hero_on_ordinary_expedition", other.HeroId(2)), (deep["error"]!.GetValue<string>(), deep["hero"]!.GetValue<Guid>()));
        Assert.Equal(new[] { "20|0" }, await KaralikAsync(other));
    }

    [Fact]
    public async Task Death_LocksNewDeep_UntilBuried()
    {
        var (player, fallen) = await DeathAsync();

        Assert.True(player.Last!["locks"]!["pending_death_decision"]!.GetValue<bool>());
        Assert.Equal(fallen, Assert.Single(player.Last!["locks"]!["pending_deaths"]!.AsArray())!.GetValue<Guid>());
        var other = OtherHero(player, fallen);
        var locked = await player.PostOkAsync(Deep, DeepBody(player, other, "truth"), HttpStatusCode.Conflict);
        Assert.Equal("pending_death_decision", locked["error"]!.GetValue<string>());

        var name = player.Last!["heroes"]!.AsArray().Single(h => h!["id"]!.GetValue<Guid>() == fallen)!["name"]!.GetValue<string>();
        Assert.Empty(player.Last!["graveyard"]!.AsArray());
        var buried = await player.PostOkAsync(Decide, new { state_version = player.Version, request_id = Guid.NewGuid(), hero_id = fallen, decision = "bury" });

        Assert.False(buried["locks"]!["pending_death_decision"]!.GetValue<bool>());
        Assert.DoesNotContain(buried["heroes"]!.AsArray(), h => h!["id"]!.GetValue<Guid>() == fallen);
        Assert.Equal(new[] { "17|0" }, await KaralikAsync(player));
        // F3-02: taş yanıtta (Mezarlık): ad, sınıf, kuşak, kat; /sync de aynısını verir.
        var stone = Assert.Single(buried["graveyard"]!.AsArray())!;
        Assert.Equal(fallen, stone["hero"]!.GetValue<Guid>());
        Assert.Equal(name, stone["name"]!.GetValue<string>());
        Assert.Equal((1, 1), (stone["generation"]!.GetValue<int>(), stone["death_layer"]!.GetValue<int>()));
        var synced = await player.SyncAsync(player.Version);
        Assert.Equal(buried["graveyard"]!.ToJsonString(), synced["graveyard"]!.ToJsonString());
        Assert.Equal(new[] { "2|1|1" }, await QueryAsync($"""
            SELECT h.status || '|' || g.death_layer || '|' || (SELECT count(*) FROM graveyard WHERE account_id = h.account_id)
            FROM heroes h JOIN graveyard g ON g.hero_id = h.id WHERE h.id = '{fallen}'
            """));
        await player.PostOkAsync(Deep, DeepBody(player, other, "truth"));
    }

    [Fact]
    public async Task Death_Melt_PlusFour_NoStone()
    {
        var (player, fallen) = await DeathAsync();

        var melted = await player.PostOkAsync(Decide, new { state_version = player.Version, request_id = Guid.NewGuid(), hero_id = fallen, decision = "melt" });

        Assert.False(melted["locks"]!["pending_death_decision"]!.GetValue<bool>());
        Assert.Equal(new[] { "24|0" }, await KaralikAsync(player));
        Assert.Equal(new[] { "3|0" }, await QueryAsync($"SELECT h.status || '|' || (SELECT count(*) FROM graveyard WHERE hero_id = h.id) FROM heroes h WHERE h.id = '{fallen}'"));

        var again = await player.PostOkAsync(Decide, new { state_version = player.Version, request_id = Guid.NewGuid(), hero_id = fallen, decision = "bury" }, HttpStatusCode.Conflict);
        Assert.Equal("not_fallen", again["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task DuplicateRequest_ReturnsTheFirstResult_AndStartsOnce()
    {
        var player = await StartedAsync();
        var body = DeepBody(player, player.HeroId(0), "lie");

        var first = await player.PostOkAsync(Deep, body);
        Api.Time.Advance(TimeSpan.FromMinutes(30));
        var second = await player.PostOkAsync(Deep, body);

        // Aynı yanıt (sürüm ve sunucu saati dahil): ikinci kez başlatılmadı, yalan ikinci kez yazılmadı.
        Assert.Equal(first.ToJsonString(), second.ToJsonString());
        Assert.Equal(new[] { "22|1" }, await KaralikAsync(player));
        Assert.Equal(new[] { "2" }, await QueryAsync($"SELECT state_version FROM accounts WHERE id = '{player.AccountId}'"));

        // Reddedilen istek de yinelenince aynı reddi döner, sürümü eskimiş olsa bile.
        var rejected = DeepBody(player, player.HeroId(1), "truth");
        var r1 = await player.PostOkAsync(Deep, rejected, HttpStatusCode.Conflict);
        await player.SyncAsync(player.Version);
        var r2 = await player.PostOkAsync(Deep, rejected, HttpStatusCode.Conflict);
        Assert.Equal(r1.ToJsonString(), r2.ToJsonString());
        Assert.Equal("deep_slot_occupied", r2["error"]!.GetValue<string>());

        // Aynı kimlik başka bir eylemde: 422.
        var reused = await player.PostOkAsync(Collect, new { state_version = player.Version, request_id = body.request_id, kind = "deep" }, (HttpStatusCode)422);
        Assert.Equal("request_id_reused", reused["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task SameSeedSameInput_SameReturn()
    {
        var a = await RegisterAsync();
        var b = await RegisterAsync();
        await CopyKolSeedAsync(a, b);
        await a.SyncAsync(0);
        await b.SyncAsync(0);

        foreach (var p in new[] { a, b })
        {
            await p.PostOkAsync(Ordinary, OrdinaryBody(p, 600, p.HeroId(0), p.HeroId(2)));
            await p.PostOkAsync(Deep, DeepBody(p, p.HeroId(1), "lie"));
        }

        Api.Time.Advance(TimeSpan.FromMinutes(600));
        var results = new List<string>();
        foreach (var p in new[] { a, b })
        {
            var deep = (await p.PostOkAsync(Collect, new { state_version = p.Version, request_id = Guid.NewGuid(), kind = "deep" }))["collected"]!;
            var ordinary = (await p.PostOkAsync(Collect, new { state_version = p.Version, request_id = Guid.NewGuid(), kind = "ordinary", queue_index = 0 }))["collected"]!;
            results.Add(Comparable(deep) + Comparable(ordinary));
        }

        Assert.Equal(results[0], results[1]);
        Assert.Contains("\"items\":[{", results[0]);
    }

    [Fact]
    public async Task Responses_HaveNoHiddenFields()
    {
        var player = await StartedAsync();
        var secrets = await SecretsAsync(player);
        var responses = new List<JsonObject>
        {
            await player.PostOkAsync(Ordinary, OrdinaryBody(player, 300, player.HeroId(0))),
            await player.PostOkAsync(Deep, DeepBody(player, player.HeroId(1), "lie")),
        };
        // Karalık 67: kademe "master"; sayı hiçbir yanıtta görünmemeli.
        await ExecuteAsync(ConnectionString, $"UPDATE karalik SET value = 67 WHERE account_id = '{player.AccountId}'");
        Api.Time.Advance(TimeSpan.FromMinutes(300));
        responses.Add(await player.SyncAsync(player.Version));
        var instanceIds = await QueryAsync(
            $"SELECT jsonb_array_elements(loot)->>'instance_id' FROM ordinary_expeditions WHERE account_id = '{player.AccountId}'");
        responses.Add(await player.PostOkAsync(Collect, new { state_version = player.Version, request_id = Guid.NewGuid(), kind = "ordinary", queue_index = 0 }));
        instanceIds.AddRange(await QueryAsync($"SELECT instance_id FROM items WHERE account_id = '{player.AccountId}'"));
        Assert.NotEmpty(instanceIds);

        foreach (var body in responses)
        {
            AssertNoSecrets(body, secrets, instanceIds);
            _ = Standing(body);
        }

        Assert.Equal("master|fathers_lines", Standing(responses[^1]));
        Assert.Equal(ExpectedCollectPaths, Paths(responses[^1]).Where(p => p.StartsWith("collected", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
    }

    /// <summary>Dönüş özetinin alan yolları. Yeni alan eklenince bilerek güncellenir.</summary>
    private static readonly string[] ExpectedCollectPaths = new[]
    {
        "collected", "collected.defeated", "collected.embers", "collected.fallen", "collected.items", "collected.items[]",
        "collected.items[].affixes", "collected.items[].affixes[]", "collected.items[].affixes[].affix", "collected.items[].affixes[].value",
        "collected.items[].equipped_hero", "collected.items[].heirloom", "collected.items[].id", "collected.items[].item", "collected.items[].melt_embers",
        "collected.items[].rarity", "collected.items[].reroll_cost", "collected.items[].set", "collected.items[].slot",
        "collected.items[].trace", "collected.items[].trace.ancestor", "collected.items[].trace.erlik_generation", "collected.items[].trace.hero", "collected.items[].trace.kind", "collected.items[].trace.read", "collected.kind", "collected.queue_index",
        "collected.returned", "collected.returned[]", "collected.returned[].hero", "collected.returned[].status",
    }.Order(StringComparer.Ordinal).ToArray();

    private static void AssertNoSecrets(JsonObject body, IEnumerable<string> secrets, IEnumerable<string> instanceIds)
    {
        var text = body.ToJsonString();
        Assert.All(secrets, s => Assert.DoesNotContain(s, text, StringComparison.OrdinalIgnoreCase));
        Assert.All(instanceIds, id => Assert.DoesNotContain(id, text));
        // bark_seed (F3-03) istemciye bilerek giden günlük replik yaprağıdır; başka seed alanı yok.
        Assert.All(Paths(body).Where(p => p != "bark_seed"),
            p => Assert.DoesNotMatch("(?i)seed|kol|instance|blackening|value_raw|trust_raw", p.Replace("affixes[].value", "", StringComparison.Ordinal)));
    }

    /// <summary>kol_seed'in bütün yazımları ve Karalık sayısı.</summary>
    private async Task<string[]> SecretsAsync(Player player)
    {
        var kol = long.Parse((await QueryAsync($"SELECT kol_seed FROM accounts WHERE id = '{player.AccountId}'")).Single());
        return new[] { kol.ToString(), unchecked((ulong)kol).ToString(), unchecked((ulong)kol).ToString("x") };
    }

    /// <summary>Kimliklerden arındırılmış dönüş (iki hesabın kimlikleri farklı, içerik aynı olmalı).</summary>
    private static string Comparable(JsonNode collected)
    {
        var copy = collected.DeepClone().AsObject();
        foreach (var item in copy["items"]!.AsArray())
        {
            item!.AsObject().Remove("id");
            item.AsObject().Remove("equipped_hero");
        }

        foreach (var r in copy["returned"]!.AsArray())
        {
            r!.AsObject().Remove("hero");
        }

        copy["fallen"] = copy["fallen"] is null ? null : "fallen";
        return copy.ToJsonString();
    }

    private Task<List<string>> KaralikAsync(Player player) => QueryAsync($"""
        SELECT k.value || '|' || s.lies FROM karalik k JOIN generation_stats s ON s.generation_id = k.generation_id WHERE k.account_id = '{player.AccountId}'
        """);

    /// <summary>İlk sync'i yapılmış (kuşak açık) oyuncu.</summary>
    private async Task<Player> StartedAsync()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        return player;
    }

    /// <summary>Derin seferde kahramanı ölmüş, kararı bekleyen oyuncu.</summary>
    private async Task<(Player Player, Guid Fallen)> DeathAsync()
    {
        var player = await RegisterAsync();
        var (kol, name) = await DeadlySeedAsync();
        await ExecuteAsync(ConnectionString, $"UPDATE accounts SET kol_seed = {kol} WHERE id = '{player.AccountId}'");
        await player.SyncAsync(0);
        var hero = player.Last!["heroes"]!.AsArray().Single(h => h!["name"]!.GetValue<string>() == name)!["id"]!.GetValue<Guid>();

        await player.PostOkAsync(Deep, DeepBody(player, hero, "truth"));
        Api.Time.Advance(TimeSpan.FromMinutes(DeepRules.DurationMinutes));
        var collected = await player.PostOkAsync(Collect, new { state_version = player.Version, request_id = Guid.NewGuid(), kind = "deep" });

        Assert.Equal(hero, collected["collected"]!["fallen"]!.GetValue<Guid>());
        Assert.Equal("fallen", collected["collected"]!["returned"]![0]!["status"]!.GetValue<string>());
        return (player, hero);
    }

    private static Guid OtherHero(Player player, Guid not) =>
        player.Last!["heroes"]!.AsArray().Select(h => h!["id"]!.GetValue<Guid>()).First(id => id != not);

    private static OrdinaryStart OrdinaryBody(Player player, int minutes, params Guid[] heroes) =>
        new(player.Version, Guid.NewGuid(), 0, heroes, FirstLayerId, minutes);

    private static DeepStart DeepBody(Player player, Guid hero, string telling) => DeepTeam(player, telling, hero);

    private static DeepStart DeepTeam(Player player, string telling, params Guid[] heroes) =>
        new(player.Version, Guid.NewGuid(), heroes, FirstLayerId, telling);

    private static JsonNode Queue(JsonObject body) => body["queues"]!.AsArray().Single()!;

#pragma warning disable IDE1006, SA1300 // İstek gövdeleri snake_case.
    private sealed record OrdinaryStart(long state_version, Guid request_id, int queue_index, Guid[] hero_ids, string layer, int duration_minutes);

    private sealed record DeepStart(long state_version, Guid request_id, Guid[] hero_ids, string layer, string telling);
#pragma warning restore IDE1006, SA1300
}
