using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ErlikBorcu.Api.Tests.Auth;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Domain.Seeds;

namespace ErlikBorcu.Api.Tests.Sync;

/// <summary>
/// Night of Inheritance (F3-04; gerçek PostgreSQL, sahte saat, giriş açık). Adım makinesi sunucudadır: death → name →
/// first_hero → tutorial_expedition → first_melt → done; istemci yalnızca niyet gönderir.
/// </summary>
[Trait("Category", "Docker")]
public class IntroApiTests : PostgresApiTest
{
    private const string Advance = "/intro/advance";

    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["Intro:Enabled"] = "true" };

    [Fact]
    public async Task FirstSync_OpensTheIntro_WithAnEmptyRoster_AndNothingAtTheDoor()
    {
        var player = await RegisterAsync();
        var body = await player.SyncAsync(0);

        Assert.Equal("death", Step(body));
        Assert.Equal("first_generation", body["intro"]!["variant"]!.GetValue<string>());
        Assert.True(StoryMoment(body));
        Assert.Null(body["intro"]!["tutorial"]);
        Assert.Empty(body["heroes"]!.AsArray());
        Assert.Empty(body["lodge"]!["door"]!.AsArray());
        Assert.Equal(0, body["lodge"]!["roster"]!.GetValue<int>());
        Assert.Empty(body["ledger"]!["paid"]!.AsArray());
        Assert.Empty(body["ledger"]!["pages"]!.AsArray());
        // İlk kuşak 20 Blackening'le başlar: hitap Er.
        Assert.Equal("er|own_face", Standing(body));
        Assert.Equal(new[] { "0|0|∅" }, await QueryAsync(
            $"SELECT intro_step || '|' || intro_variant || '|' || coalesce(intro_hero_id::text, '∅') FROM generations WHERE account_id = '{player.AccountId}'"));
    }

    [Fact]
    public async Task TheFiveSteps_PlayInOrder_EndToEnd()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);

        Assert.Equal("name", Step(await IntroAsync(player, "witness_death")));
        var named = await IntroAsync(player, "accept_name");
        Assert.Equal("first_hero", Step(named));

        // Kapı çalınır: paketin ilk hikâyeli kahramanı dileğiyle (dilek yer tutucu).
        var story = Pack.Heroes.Where(h => h.Kind == HeroKind.Story).OrderBy(h => h.Id.Value, StringComparer.Ordinal).First();
        var door = Assert.Single(named["lodge"]!["door"]!.AsArray())!;
        Assert.Equal(("intro", story.Name, "[PH] " + story.Wish), (door["kind"]!.GetValue<string>(), door["name"]!.GetValue<string>(),
            door["wish"]!.GetValue<string>()));

        var accepted = await player.PostOkAsync("/door/accept", new { state_version = player.Version, request_id = Guid.NewGuid(), door_hero_id = Id(door) });
        Assert.Equal("tutorial_expedition", Step(accepted));
        var hero = Assert.Single(accepted["heroes"]!.AsArray())!;
        Assert.True(hero["story"]!.GetValue<bool>());
        Assert.Equal(story.Name, hero["name"]!.GetValue<string>());
        var tutorial = accepted["intro"]!["tutorial"]!;
        Assert.Equal(Id(hero), Id(tutorial["hero"]!));
        Assert.Equal(60, tutorial["duration_seconds"]!.GetValue<int>());
        Assert.Null(tutorial["started_at"]);

        var started = await IntroAsync(player, "start_tutorial");
        Assert.Equal(T0, started["intro"]!["tutorial"]!["started_at"]!.GetValue<DateTimeOffset>());
        Assert.Equal(T0.AddSeconds(60), started["intro"]!["tutorial"]!["ends_at"]!.GetValue<DateTimeOffset>());
        Assert.False(started["intro"]!["tutorial"]!["finished"]!.GetValue<bool>());

        Api.Time.Advance(TimeSpan.FromSeconds(60));
        var back = await IntroAsync(player, "collect_tutorial");
        Assert.Equal("first_melt", Step(back));
        var collected = back["collected"]!;
        Assert.Equal("tutorial", collected["kind"]!.GetValue<string>());
        Assert.False(collected["defeated"]!.GetValue<bool>());
        var layer = TutorialExpedition.LayerOf(Pack);
        Assert.Equal(ExpeditionBalance.EmbersPerKill(layer.Order), collected["embers"]!.GetValue<long>());
        var item = Assert.Single(collected["items"]!.AsArray())!;
        Assert.Equal("common", item["rarity"]!.GetValue<string>());
        Assert.Empty(item["affixes"]!.AsArray());
        // Garanti eşya seed ağacının intro dalından, Core'da: H(gen, INTRO).
        var kol = await KolAsync(player);
        var expected = TutorialExpedition.Run(Pack, kol.Gen(1).Intro()).Item;
        Assert.Equal(Snake(expected.Slot), item["slot"]!.GetValue<string>());
        Assert.Equal(new[] { $"{unchecked((long)expected.Id.Value)}" }, await QueryAsync($"SELECT instance_id FROM items WHERE account_id = '{player.AccountId}'"));
        Assert.Equal("alive", collected["returned"]!.AsArray().Single()!["status"]!.GetValue<string>());

        var melted = await player.PostOkAsync("/inventory/melt", new { state_version = player.Version, request_id = Guid.NewGuid(), item_id = Id(item) });
        Assert.Equal("done", Step(melted));
        Assert.Null(melted["intro"]!["tutorial"]);
        Assert.Empty(melted["inventory"]!.AsArray());
        var page = Assert.Single(melted["ledger"]!["pages"]!.AsArray())!;
        // Sayfa yazan eritme: örs yanıtı sayfanın numarasını taşır (F3-06, ekrandaki küçük işaret).
        Assert.Equal(1, melted["anvil"]!["page_written"]!.GetValue<int>());
        Assert.Equal((1, layer.Boss.Glossary.Id.Value), (page["number"]!.GetValue<int>(), page["ancestor"]!.GetValue<string>()));
        // F3-07: sayfa ilk katın efendisinin (Goldblack) ilk anısıdır; metin sunucuda değil, içerik paketinde.
        var memory = Pack.MemoriesOf(layer.Boss.Glossary.Id)[0];
        Assert.Equal(("ancestor_memory", memory.Id.Value, 1), (page["kind"]!.GetValue<string>(), page["memory"]!.GetValue<string>(),
            page["generation"]!.GetValue<int>()));
        Assert.Null(page["text"]);
        var paid = Assert.Single(melted["ledger"]!["paid"]!.AsArray())!;
        Assert.Equal((1, "first_melt", 1), (paid["number"]!.GetValue<int>(), paid["source"]!.GetValue<string>(), paid["page"]!.GetValue<int>()));
        Assert.Equal((Snake(expected.Slot), "common"), (paid["slot"]!.GetValue<string>(), paid["rarity"]!.GetValue<string>()));
        // Giriş bitti ama girişi izleyen ilk Ata Yurdu dönüşü de hikâye anıdır.
        Assert.True(StoryMoment(melted));
        Assert.Equal(new[] { $"1|1|{T0.AddSeconds(60):yyyy-MM-ddTHH:mm:ss}+00:00" }, await QueryAsync(
            $"SELECT (SELECT count(*) FROM ledger_pages WHERE account_id = '{player.AccountId}') || '|' || (SELECT count(*) FROM ledger_paid WHERE account_id = '{player.AccountId}') || '|' || to_char(intro_completed_at AT TIME ZONE 'UTC', 'YYYY-MM-DD\"T\"HH24:MI:SS\"+00:00\"') FROM generations WHERE account_id = '{player.AccountId}'"));

        // Kapının günlük kahramanı giriş bitince gelir.
        var after = await player.SyncAsync(player.Version);
        Assert.Equal("daily", Assert.Single(after["lodge"]!["door"]!.AsArray())!["kind"]!.GetValue<string>());
        Assert.Equal(409, (int)(await IntroStatusAsync(player, "witness_death", "intro_done")));
    }

    [Theory]
    [InlineData("accept_name")]
    [InlineData("start_tutorial")]
    [InlineData("collect_tutorial")]
    public async Task SkippingAStep_Is409(string intent)
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        await IntroStatusAsync(player, intent, "intro_step_mismatch");
        Assert.Equal("death", Step(await player.SyncAsync(player.Version)));
    }

    [Fact]
    public async Task UndoingAStep_AndRepeatingIt_Are409_ButTheSameRequestReplays()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        var request = Guid.NewGuid();
        var first = await player.PostOkAsync(Advance, new { state_version = player.Version, request_id = request, intent = "witness_death" });

        // Aynı istek kimliği: ilk yanıt birebir döner, adım yine ilerlemez.
        using (var replay = await player.PostAsync(Advance, new { state_version = 0, request_id = request, intent = "witness_death" }))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
            Assert.Equal(first.ToJsonString(), (await replay.Content.ReadFromJsonAsync<JsonObject>())!.ToJsonString());
        }

        // Yeni istekle tekrar (name'de death'in niyeti) ve geri alma (first_hero'da name'in niyeti).
        await IntroStatusAsync(player, "witness_death", "intro_step_mismatch");
        await IntroAsync(player, "accept_name");
        await IntroStatusAsync(player, "accept_name", "intro_step_mismatch");
        await IntroStatusAsync(player, "witness_death", "intro_step_mismatch");
        Assert.Equal("first_hero", Step(await player.SyncAsync(player.Version)));
        Assert.Single(await QueryAsync($"SELECT 1 FROM door_heroes WHERE account_id = '{player.AccountId}' AND kind = 2"));
    }

    [Theory]
    [InlineData("{\"intent\":\"skip_intro\"}", "invalid_intent")]
    [InlineData("{}", "intent_required")]
    public async Task UnknownIntent_Is400(string extra, string error)
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        var body = JsonNode.Parse(extra)!.AsObject();
        body["state_version"] = player.Version;
        body["request_id"] = Guid.NewGuid();
        var response = await player.PostOkAsync(Advance, body, HttpStatusCode.BadRequest);
        Assert.Equal(error, response["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task OtherActions_DuringTheIntro_Are409()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        await IntroAsync(player, "witness_death");
        var named = await IntroAsync(player, "accept_name");
        var door = Id(named["lodge"]!["door"]!.AsArray().Single()!);

        await Rejected(player, "/door/decline", new { door_hero_id = door }, "intro_in_progress");
        var accepted = await player.PostOkAsync("/door/accept", new { state_version = player.Version, request_id = Guid.NewGuid(), door_hero_id = door });
        var hero = Id(accepted["heroes"]!.AsArray().Single()!);

        await Rejected(player, "/expeditions/ordinary/start",
            new { queue_index = 0, hero_ids = new[] { hero }, layer = FirstLayerId, duration_minutes = 30 }, "intro_in_progress");
        await Rejected(player, "/expeditions/deep/start", new { hero_ids = new[] { hero }, layer = FirstLayerId, telling = "truth" }, "intro_in_progress");
        await Rejected(player, "/boss/start", new { hero_ids = new[] { hero }, layer = FirstLayerId }, "intro_in_progress");
        await IntroAsync(player, "start_tutorial");
        Api.Time.Advance(TimeSpan.FromSeconds(60));
        var back = await IntroAsync(player, "collect_tutorial");
        var item = Id(back["collected"]!["items"]!.AsArray().Single()!);

        // first_melt'te yalnızca eritme açık.
        await Rejected(player, "/inventory/equip", new { item_id = item, hero_id = hero, slot = back["collected"]!["items"]![0]!["slot"]!.GetValue<string>() },
            "intro_in_progress");
        await Rejected(player, "/inventory/reroll", new { item_id = item }, "intro_in_progress");
        await Rejected(player, "/expeditions/collect", new { kind = "ordinary", queue_index = 0 }, "intro_in_progress");
        Assert.Equal("first_melt", Step(await player.SyncAsync(player.Version)));
    }

    [Fact]
    public async Task TheIntro_ResumesWhereItStopped_AfterARestart()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        await IntroAsync(player, "witness_death");
        await IntroAsync(player, "accept_name");
        var door = Id(player.Last!["lodge"]!["door"]!.AsArray().Single()!);
        await player.PostOkAsync("/door/accept", new { state_version = player.Version, request_id = Guid.NewGuid(), door_hero_id = door });
        await IntroAsync(player, "start_tutorial");

        Restart();
        player = player.On(Client);
        Api.Time.Advance(TimeSpan.FromSeconds(30));
        var resumed = await player.SyncAsync(player.Version);
        Assert.Equal("tutorial_expedition", Step(resumed));
        Assert.False(resumed["intro"]!["tutorial"]!["finished"]!.GetValue<bool>());
        Assert.Single(resumed["heroes"]!.AsArray());

        Restart();
        player = player.On(Client);
        Api.Time.Advance(TimeSpan.FromSeconds(30));
        Assert.True((await player.SyncAsync(player.Version))["intro"]!["tutorial"]!["finished"]!.GetValue<bool>());
        Assert.Equal("first_melt", Step(await IntroAsync(player, "collect_tutorial")));
    }

    [Fact]
    public async Task TheTutorial_UsesNoBudget_NoIncense_AndCannotRunAgain()
    {
        var player = await RegisterAsync();
        await ToTutorialAsync(player);
        await IntroAsync(player, "start_tutorial");
        await IntroStatusAsync(player, "start_tutorial", "tutorial_already_started");
        await IntroStatusAsync(player, "collect_tutorial", "not_finished");

        Api.Time.Advance(TimeSpan.FromSeconds(60));
        var back = await IntroAsync(player, "collect_tutorial");
        await IntroStatusAsync(player, "start_tutorial", "intro_step_mismatch");
        await IntroStatusAsync(player, "collect_tutorial", "intro_step_mismatch");

        var queue = back["queues"]!.AsArray().Single()!;
        Assert.Equal(ExpeditionQueue.DailyBudgetMinutes, queue["budget_remaining_minutes"]!.GetValue<long>());
        Assert.Null(queue["expedition"]);
        Assert.Empty(await QueryAsync($"SELECT 1 FROM ordinary_expeditions WHERE account_id = '{player.AccountId}'"));
        Assert.Equal(new[] { "0|0" }, await QueryAsync(
            $"SELECT used_minutes || '|' || (SELECT coalesce(sum(lamp_incense), 0) FROM daily_counters WHERE account_id = '{player.AccountId}') FROM daily_budgets WHERE account_id = '{player.AccountId}'"));
        Assert.Equal(new[] { "0|false" }, await QueryAsync(
            $"SELECT incense_balance || '|' || well_lamp_permanent FROM account_resources WHERE account_id = '{player.AccountId}'"));
        Assert.Equal(new[] { "0" }, await QueryAsync($"SELECT expeditions_started FROM generations WHERE account_id = '{player.AccountId}'"));
        Assert.False(back["well_lamp"]!["active"]!.GetValue<bool>());

        var item = Id(back["collected"]!["items"]!.AsArray().Single()!);
        await player.PostOkAsync("/inventory/melt", new { state_version = player.Version, request_id = Guid.NewGuid(), item_id = item });
        await IntroStatusAsync(player, "start_tutorial", "intro_done");
    }

    [Fact]
    public async Task AfterTheIntro_TheFirstReturn_FillsTheRosterToBase_AndEndsTheStoryMomentOnTheSecond()
    {
        var player = await RegisterAsync();
        var hero = await FinishIntroAsync(player);

        var first = await ReturnAsync(player, hero);
        var door = first["lodge"]!["door"]!.AsArray();
        var floor = door.Where(d => d!["kind"]!.GetValue<string>() == "floor").ToArray();
        var baseRoster = first["lodge"]!["base_roster"]!.GetValue<int>();
        Assert.Equal(baseRoster - 1, floor.Length);
        Assert.True(StoryMoment(first));
        // Aynı dönüşün yaprağından sırayla: kol.Door(gün).Roster(dönüş_no), tek RNG akışı.
        Assert.Equal(Enumerable.Range(0, floor.Length).Select(i => $"1|{i}"), await QueryAsync(
            $"SELECT return_number || '|' || return_order FROM door_heroes WHERE account_id = '{player.AccountId}' AND kind = 1 ORDER BY number"));

        foreach (var d in floor)
        {
            await player.PostOkAsync("/door/accept", new { state_version = player.Version, request_id = Guid.NewGuid(), door_hero_id = Id(d!) });
        }

        Assert.Equal(baseRoster, player.Last!["lodge"]!["roster"]!.GetValue<int>());
        Assert.Equal(baseRoster, player.Last!["heroes"]!.AsArray().Count);

        var second = await ReturnAsync(player, hero);
        Assert.False(StoryMoment(second));
        Assert.DoesNotContain(second["lodge"]!["door"]!.AsArray(), d => d!["kind"]!.GetValue<string>() == "floor");
    }

    [Fact]
    public async Task IntroOff_OpensTheGameAsBefore_WithTheFullRoster_AndNoStoryMoment()
    {
        // Girişi kapalı sunucu (diğer testlerin sunucusu): F3-04'ten önceki hesaplar gibi, giriş bitmiş ve kadro içerikten.
        using var api = new TestApi(ConnectionString);
        api.Time.SetUtcNow(T0);
        using var client = api.CreateClient();
        using var guest = await client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });
        var tokens = await guest.Read<TokenBody>();
        var player = new Player(client, tokens.AccountId, tokens.AccessToken, tokens.RefreshToken);
        var body = await player.SyncAsync(0);
        Assert.Equal("done", Step(body));
        Assert.False(StoryMoment(body));
        Assert.Equal(Pack.Heroes.Count, body["heroes"]!.AsArray().Count);
        Assert.Equal(new[] { "5|∅" }, await QueryAsync(
            $"SELECT intro_step || '|' || coalesce(intro_returns_at_done::text, '∅') FROM generations WHERE account_id = '{player.AccountId}'"));
    }

    // ---- Yardımcılar ----

    private static string Step(JsonNode body) => body["intro"]!["step"]!.GetValue<string>();

    private static bool StoryMoment(JsonNode body) => body["intro"]!["story_moment"]!.GetValue<bool>();

    private static Guid Id(JsonNode node) => node is JsonValue ? node.GetValue<Guid>() : node["id"]!.GetValue<Guid>();

    private static string Snake(ItemSlot slot) => slot.ToString().ToLowerInvariant();

    private static Task<JsonObject> IntroAsync(Player player, string intent) =>
        player.PostOkAsync(Advance, new { state_version = player.Version, request_id = Guid.NewGuid(), intent });

    private static async Task<HttpStatusCode> IntroStatusAsync(Player player, string intent, string error)
    {
        await Rejected(player, Advance, new { intent }, error);
        return HttpStatusCode.Conflict;
    }

    /// <summary>İsteği yeni istek kimliği ve güncel sürümle gönderir; 409 ve hata kodunu doğrular.</summary>
    private static async Task Rejected(Player player, string path, object fields, string error)
    {
        var body = JsonSerializerNode(fields);
        body["state_version"] = player.Version;
        body["request_id"] = Guid.NewGuid();
        var response = await player.PostOkAsync(path, body, HttpStatusCode.Conflict);
        Assert.Equal(error, response["error"]!.GetValue<string>());
        Assert.Equal(player.Version, response["state_version"]!.GetValue<long>());
    }

    private static JsonObject JsonSerializerNode(object fields) =>
        System.Text.Json.JsonSerializer.SerializeToNode(fields, TestApi.Json)!.AsObject();

    private static async Task ToTutorialAsync(Player player)
    {
        await player.SyncAsync(0);
        await IntroAsync(player, "witness_death");
        var named = await IntroAsync(player, "accept_name");
        await player.PostOkAsync("/door/accept",
            new { state_version = player.Version, request_id = Guid.NewGuid(), door_hero_id = Id(named["lodge"]!["door"]!.AsArray().Single()!) });
    }

    /// <summary>Girişi baştan sona oynar; girişin kahramanını döner.</summary>
    private async Task<Guid> FinishIntroAsync(Player player)
    {
        await ToTutorialAsync(player);
        await IntroAsync(player, "start_tutorial");
        Api.Time.Advance(TimeSpan.FromSeconds(60));
        var back = await IntroAsync(player, "collect_tutorial");
        var melted = await player.PostOkAsync("/inventory/melt",
            new { state_version = player.Version, request_id = Guid.NewGuid(), item_id = Id(back["collected"]!["items"]!.AsArray().Single()!) });
        Assert.Equal("done", Step(melted));
        return Id(melted["heroes"]!.AsArray().Single()!);
    }

    /// <summary>Girişin kahramanıyla 30 dakikalık sıradan sefer: başlat, bekle, topla (Ata Yurdu dönüşü).</summary>
    private async Task<JsonObject> ReturnAsync(Player player, Guid hero)
    {
        await player.PostOkAsync("/expeditions/ordinary/start",
            new { state_version = player.Version, request_id = Guid.NewGuid(), queue_index = 0, hero_ids = new[] { hero }, layer = FirstLayerId, duration_minutes = 30 });
        Api.Time.Advance(TimeSpan.FromMinutes(30));
        return await player.PostOkAsync("/expeditions/collect", new { state_version = player.Version, request_id = Guid.NewGuid(), kind = "ordinary", queue_index = 0 });
    }

    private async Task<Core.Random.KolSeed> KolAsync(Player player) =>
        RootSeeds.KolFromStored(unchecked((ulong)long.Parse((await QueryAsync($"SELECT kol_seed FROM accounts WHERE id = '{player.AccountId}'")).Single())));
}
