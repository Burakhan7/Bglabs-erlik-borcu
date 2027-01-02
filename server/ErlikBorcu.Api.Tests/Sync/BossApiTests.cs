using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Trust;
using ErlikBorcu.Domain.Seeds;

namespace ErlikBorcu.Api.Tests.Sync;

/// <summary>
/// Boss oturumu uçtan uca (F2-06): gerçek PostgreSQL, sahte saat. Sunucu seed verir, istemci (burada Core'un otomatik
/// oyuncusu, gerçek bir istemcinin yapacağı gibi yalnızca yanıttaki boss_seed ve takımla) girdi kaydını gönderir, sunucu
/// yeniden oynatıp doğrular. Uydurma sonuç ve hash ödül almaz (Faz 2 kapısı).
/// </summary>
[Trait("Category", "Docker")]
public sealed class BossApiTests : PostgresApiTest
{
    private const string Start = "/boss/start";
    private const string Submit = "/boss/submit";
    private const string Abandon = "/boss/abandon";

    private static string Layer => FirstLayerId;

    // ---- Kazanılan savaş ----

    [Fact]
    public async Task AutoPlayerLog_Victory_IsReplayed_AndRewarded()
    {
        var (player, session) = await OpenAsync(win: true);
        var (log, result) = BossClient.Play(Pack, session);
        Assert.True(result.Won);
        var embers = await EmbersAsync(player);
        var items = await ItemCountAsync(player);

        var body = await player.PostOkAsync(Submit, SubmitBody(player, session, log, "victory", result.Hash));

        var r = body["boss_result"]!;
        Assert.Equal("won", r["status"]!.GetValue<string>());
        Assert.Equal(result.Hash, r["hash"]!.GetValue<string>());
        Assert.True(r["floor_cleared"]!.GetValue<bool>());
        Assert.Null(body["boss_session"]);
        // Ödül (yer tutucu): kor = kat sırası × 100 × kor çarpanı (1.0), bir eşya.
        Assert.Equal(BattleBalance.VictoryEmbersPerLayer, r["embers"]!.GetValue<long>());
        Assert.Equal(embers + BattleBalance.VictoryEmbersPerLayer, await EmbersAsync(player));
        Assert.Single(r["items"]!.AsArray());
        Assert.Equal(items + 1, await ItemCountAsync(player));
        var floor = Floor(body);
        Assert.True(floor["boss_defeated"]!.GetValue<bool>());
        Assert.False(floor["boss_gate_open"]!.GetValue<bool>());
        Assert.Equal(new[] { $"1|{result.Hash}|10000|true" }, await QueryAsync($"""
            SELECT s.status || '|' || s.result_hash || '|' || f.depth || '|' || f.boss_defeated
            FROM boss_sessions s JOIN floor_progress f ON f.generation_id = s.generation_id AND f.layer_id = s.layer_id
            WHERE s.account_id = '{player.AccountId}'
            """));
        // Zafer güveni (Core: BossVictory): takımın herkesi +1.
        Assert.All(body["heroes"]!.AsArray(), h => Assert.Equal(1, h!["trust"]!.GetValue<int>()));
    }

    // ---- Doğrulama retleri ----

    [Fact]
    public async Task OneChangedInput_IsRejected_NoReward()
    {
        var (player, session) = await OpenAsync(win: true);
        var (log, result) = BossClient.Play(Pack, session);
        var embers = await EmbersAsync(player);
        var items = await ItemCountAsync(player);
        // Tek girdi değişir: 3. girdinin sahibi başka kahraman (sıra onda değil).
        var forged = log.ToArray();
        var parts = forged[2].Split(' ');
        var other = session["team"]!.AsArray().Select(m => m!["combat_id"]!.GetValue<string>()).First(id => id != parts[0]);
        forged[2] = $"{other} {parts[1]} {parts[2]}";

        var body = await player.PostOkAsync(Submit, SubmitBody(player, session, forged, "victory", result.Hash));

        var r = body["boss_result"]!;
        Assert.Equal("rejected", r["status"]!.GetValue<string>());
        Assert.Equal("not_your_turn", r["error"]!.GetValue<string>());
        Assert.Equal(2, r["error_index"]!.GetValue<int>());
        Assert.Null(r["hash"]);
        Assert.Equal(0, r["embers"]!.GetValue<long>());
        Assert.Empty(r["items"]!.AsArray());
        Assert.All(r["returned"]!.AsArray(), h => Assert.Equal("wounded", h!["status"]!.GetValue<string>()));
        await AssertNoRewardAsync(player, embers, items, status: 3);
    }

    [Fact]
    public async Task ClientClaimedVictory_AndForgedHash_AreRejected()
    {
        // Faz 2 kapısı: kaybedilen savaşı "kazandım" diye bildirmek ve hash uydurmak ödül almaz.
        var (player, session) = await OpenAsync(win: false);
        var (log, result) = BossClient.Play(Pack, session);
        Assert.False(result.Won);
        var embers = await EmbersAsync(player);
        var items = await ItemCountAsync(player);

        var lie = await player.PostOkAsync(Submit, SubmitBody(player, session, log, "victory", result.Hash));
        Assert.Equal("rejected", lie["boss_result"]!["status"]!.GetValue<string>());
        Assert.Equal("result_mismatch", lie["boss_result"]!["error"]!.GetValue<string>());
        Assert.Null(lie["boss_result"]!["error_index"]);
        await AssertNoRewardAsync(player, embers, items, status: 3);

        // Yeni oturum (yeni seed): uydurma hash ve tek satırlık uydurma kayıt.
        var second = (await player.PostOkAsync(Start, StartBody(player)))["boss_session"]!;
        var fake = await player.PostOkAsync(Submit, SubmitBody(player, second, BossClient.Play(Pack, second).Log, "victory", new string('a', 64)));
        Assert.Equal("result_mismatch", fake["boss_result"]!["error"]!.GetValue<string>());
        var third = (await player.PostOkAsync(Start, StartBody(player)))["boss_session"]!;
        var shortLog = await player.PostOkAsync(Submit, SubmitBody(player, third, new[] { "hero_0001 Attack boss" }, "victory", new string('a', 64)));
        Assert.Equal("rejected", shortLog["boss_result"]!["status"]!.GetValue<string>());
        Assert.NotEqual("result_mismatch", shortLog["boss_result"]!["error"]!.GetValue<string>());

        Assert.Equal(new[] { "3", "3", "3" }, await QueryAsync($"SELECT status FROM boss_sessions WHERE account_id = '{player.AccountId}' ORDER BY number"));
        Assert.Equal(embers, await EmbersAsync(player));
        Assert.Equal(items, await ItemCountAsync(player));
        Assert.Equal(new[] { "False" }, await QueryAsync($"SELECT boss_defeated FROM floor_progress WHERE account_id = '{player.AccountId}'"));
    }

    [Fact]
    public async Task Validation()
    {
        var (player, session) = await OpenAsync(win: true);
        var id = session["id"]!.GetValue<Guid>();
        Assert.Equal("session_id_log_and_hash_required", await ErrorAsync(player, Submit,
            new { state_version = player.Version, request_id = Guid.NewGuid(), session_id = id, outcome = "victory" }, HttpStatusCode.BadRequest));
        Assert.Equal("outcome_must_be_victory_or_defeat", await ErrorAsync(player, Submit,
            new { state_version = player.Version, request_id = Guid.NewGuid(), session_id = id, log = new[] { "x" }, outcome = "win", hash = "x" },
            HttpStatusCode.BadRequest));
        Assert.Equal("log_too_long", await ErrorAsync(player, Submit, SubmitBody(player, session,
            Enumerable.Repeat("hero_0001 Attack boss", 1001).ToArray(), "victory", "x"), HttpStatusCode.BadRequest));
        Assert.Equal("boss_session_not_open", await ErrorAsync(player, Submit, new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), session_id = Guid.NewGuid(), log = Array.Empty<string>(),
            outcome = "victory", hash = "x",
        }, HttpStatusCode.Conflict));
        Assert.Equal("hero_ids_and_layer_required", await ErrorAsync(player, Start,
            new { state_version = player.Version, request_id = Guid.NewGuid(), layer = Layer }, HttpStatusCode.BadRequest));
        Assert.Equal("session_id_required", await ErrorAsync(player, Abandon,
            new { state_version = player.Version, request_id = Guid.NewGuid() }, HttpStatusCode.BadRequest));
        // Oturum hâlâ açık: reddedilen istekler hiçbir şey yazmadı.
        Assert.Equal(new[] { "0" }, await QueryAsync($"SELECT status FROM boss_sessions WHERE account_id = '{player.AccountId}'"));
    }

    // ---- Başlatma retleri ----

    [Fact]
    public async Task Start_IsRejected_WhileDepthIsNotFull()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        Assert.Equal("depth_not_full", await ErrorAsync(player, Start, StartBody(player), HttpStatusCode.Conflict));

        // Yarım derinlik de yetmez (60 dakika × 84 = %50,4).
        await ExpeditionAsync(player, 60);
        Assert.Equal(5040, Floor(player.Last!)["depth"]!.GetValue<int>());
        Assert.False(Floor(player.Last!)["boss_gate_open"]!.GetValue<bool>());
        Assert.Equal("depth_not_full", await ErrorAsync(player, Start, StartBody(player), HttpStatusCode.Conflict));
        Assert.Equal(new[] { "0" }, await QueryAsync($"SELECT count(*) FROM boss_sessions WHERE account_id = '{player.AccountId}'"));
    }

    [Fact]
    public async Task SecondStart_WhileASessionIsOpen_IsRejected()
    {
        var (player, session) = await OpenAsync(win: true);
        Assert.Equal("boss_session_open", await ErrorAsync(player, Start, StartBody(player), HttpStatusCode.Conflict));
        Assert.Equal(new[] { session["id"]!.GetValue<Guid>().ToString() },
            await QueryAsync($"SELECT id FROM boss_sessions WHERE account_id = '{player.AccountId}'"));
    }

    // ---- Bırakma ve süre dolumu ----

    [Fact]
    public async Task AbandonAndExpiry_AreDefeats_AndBumpTheSessionNumber()
    {
        var (player, first) = await OpenAsync(win: true);
        var kol = await KolAsync(player);

        var abandoned = await player.PostOkAsync(Abandon,
            new { state_version = player.Version, request_id = Guid.NewGuid(), session_id = first["id"]!.GetValue<Guid>() });
        Assert.Equal("abandoned", abandoned["boss_result"]!["status"]!.GetValue<string>());
        Assert.All(abandoned["heroes"]!.AsArray(), h => Assert.Equal("wounded", h!["status"]!.GetValue<string>()));

        // Yeni oturum: yeni oturum_no, yeni seed (tekrar deneme kovalamaya kapı yok).
        var second = (await player.PostOkAsync(Start, StartBody(player)))["boss_session"]!;
        Assert.Equal(BossClient.Hex(kol.Gen(1).Descent(0).Boss(1, 1)), second["boss_seed"]!.GetValue<string>());
        Assert.NotEqual(first["boss_seed"]!.GetValue<string>(), second["boss_seed"]!.GetValue<string>());
        Assert.True(second["team"]!.AsArray().All(m => m!["injured"]!.GetValue<bool>())); // yaralı %20 zayıf girer

        // 24 saat (yer tutucu) dolunca bir sonraki istekte yenilgi olarak kapanır.
        Api.Time.Advance(TimeSpan.FromHours(24));
        var synced = await player.SyncAsync(player.Version);
        Assert.Null(synced["boss_session"]);
        Assert.Equal(new[] { "0|4", "1|5" }, await QueryAsync(
            $"SELECT number || '|' || status FROM boss_sessions WHERE account_id = '{player.AccountId}' ORDER BY number"));
        Assert.Equal("boss_session_expired", await ErrorAsync(player, Submit,
            SubmitBody(player, second, BossClient.Play(Pack, second).Log, "victory", "x"), HttpStatusCode.Conflict));

        var third = (await player.PostOkAsync(Start, StartBody(player)))["boss_session"]!;
        Assert.Equal(BossClient.Hex(kol.Gen(1).Descent(0).Boss(1, 2)), third["boss_seed"]!.GetValue<string>());
        Assert.Equal(new[] { "3" }, await QueryAsync($"SELECT boss_sessions_started FROM floor_progress WHERE account_id = '{player.AccountId}'"));
    }

    // ---- Yinelenen istek ----

    [Fact]
    public async Task DuplicateSubmit_ReturnsTheFirstResult_RewardWrittenOnce()
    {
        var (player, session) = await OpenAsync(win: true);
        var (log, result) = BossClient.Play(Pack, session);
        var embers = await EmbersAsync(player);
        var items = await ItemCountAsync(player);
        var body = SubmitBody(player, session, log, "victory", result.Hash);

        using var first = await player.PostAsync(Submit, body);
        using var second = await player.PostAsync(Submit, body);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
        Assert.Equal(embers + BattleBalance.VictoryEmbersPerLayer, await EmbersAsync(player));
        Assert.Equal(items + 1, await ItemCountAsync(player));
        Assert.Equal(new[] { "1" }, await QueryAsync($"SELECT count(*) FROM boss_sessions WHERE account_id = '{player.AccountId}'"));
    }

    // ---- Gizli alanlar ----

    [Fact]
    public async Task Responses_CarryNoSeedButTheBossSeed_AndNoKaralikNumber()
    {
        var (player, session) = await OpenAsync(win: true);
        var start = player.Last!;
        var kol = await KolAsync(player);
        var descent = kol.Gen(1).Descent(0);
        Assert.Equal(BossClient.Hex(descent.Boss(1, 0)), session["boss_seed"]!.GetValue<string>());

        var (log, result) = BossClient.Play(Pack, session);
        var submit = await player.PostOkAsync(Submit, SubmitBody(player, session, log, "victory", result.Hash));
        var stored = unchecked((ulong)long.Parse((await QueryAsync($"SELECT kol_seed FROM accounts WHERE id = '{player.AccountId}'")).Single()));
        var hidden = new ulong[]
        {
            stored, kol.Gen(1).Value, descent.Value, descent.BossLoot(1, 0).Value, descent.Boss(1, 1).Value, descent.Sefer(0).Value,
        };
        var lootIds = await QueryAsync($"SELECT instance_id FROM items WHERE account_id = '{player.AccountId}'");
        Assert.NotEmpty(lootIds);
        foreach (var (name, body) in new[] { ("start", start), ("submit", submit) })
        {
            var text = body.ToJsonString();
            foreach (var value in hidden)
            {
                Assert.DoesNotContain(value.ToString(CultureInfo.InvariantCulture), text);
                Assert.DoesNotContain(value.ToString("x16", CultureInfo.InvariantCulture), text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(unchecked((long)value).ToString(CultureInfo.InvariantCulture), text);
            }

            Assert.All(lootIds, id => Assert.DoesNotContain(id, text));
            Assert.Equal("er|own_face", Standing(body));
            Assert.DoesNotContain(Paths(body), p => p.Contains("seed", StringComparison.Ordinal) && p != "boss_session.boss_seed" && p != "bark_seed");
            Assert.Equal(kol.Gen(1).Bark(body["game_day"]!.GetValue<ulong>()).Value.ToString("x16", CultureInfo.InvariantCulture),
                body["bark_seed"]!.GetValue<string>());
            Assert.True(name == "start" || !text.Contains(BossClient.Hex(descent.Boss(1, 0)), StringComparison.Ordinal), "kapanan oturumun seed'i yanıtta");
        }

        Assert.Equal(new[]
            {
                "boss_session", "boss_session.boss", "boss_session.boss_max_hp", "boss_session.boss_name", "boss_session.boss_seed",
                "boss_session.confrontation", "boss_session.confrontation.boss", "boss_session.confrontation.descent",
                "boss_session.confrontation.generation", "boss_session.confrontation.kind", "boss_session.confrontation.lines",
                "boss_session.confrontation.lines[]", "boss_session.confrontation.opened_at", "boss_session.confrontation.session",
                "boss_session.confrontation.summary", "boss_session.confrontation.summary[]", "boss_session.difficulty", "boss_session.expires_at", "boss_session.id", "boss_session.incense_closed", "boss_session.layer", "boss_session.opened_at",
                "boss_session.team", "boss_session.team[]", "boss_session.team[].class", "boss_session.team[].combat_id",
                "boss_session.team[].damage", "boss_session.team[].equipment", "boss_session.team[].hero", "boss_session.team[].injured",
                "boss_session.team[].max_hp", "boss_session.team[].speed", "boss_session.team[].toughness", "boss_session.team[].trust",
            },
            Paths(start).Where(p => p.StartsWith("boss_session", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        // Ganimetin affix'i olmayabilir; affix satırları hariç tutulur.
        Assert.Equal(new[]
            {
                "boss_result", "boss_result.embers", "boss_result.error", "boss_result.error_index", "boss_result.floor_cleared",
                "boss_result.hash", "boss_result.items", "boss_result.items[]", "boss_result.items[].affixes", "boss_result.items[].equipped_hero",
                "boss_result.items[].heirloom", "boss_result.items[].id", "boss_result.items[].item", "boss_result.items[].melt_embers", "boss_result.items[].rarity", "boss_result.items[].reroll_cost",
                "boss_result.items[].set", "boss_result.items[].slot",
                "boss_result.items[].trace", "boss_result.items[].trace.ancestor", "boss_result.items[].trace.erlik_generation", "boss_result.items[].trace.hero", "boss_result.items[].trace.kind", "boss_result.items[].trace.read", "boss_result.returned", "boss_result.returned[]",
                "boss_result.returned[].hero", "boss_result.returned[].status", "boss_result.session", "boss_result.status",
            },
            Paths(submit).Where(p => p.StartsWith("boss_result", StringComparison.Ordinal) &&
                !p.StartsWith("boss_result.items[].affixes[]", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
    }

    // ---- İniş başına (F2-06'dan devreden denetim, F2-07) ----

    /// <summary>
    /// "Yenilmiş boss yeniden dövüşülemez" kuralı kat ilerlemesiyle birlikte iniş başına tutulur
    /// (floor_progress: kuşak, iniş, kat). Yeni inişte boss yeniden açılır: derinlik sıfırdan dolar, oturum numarası 0'dan
    /// başlar, seed yeni descent_seed'in yaprağıdır. Yeniden İniş uç noktası henüz yok; iniş numarası onun yazacağı gibi
    /// doğrudan artırılır.
    /// </summary>
    [Fact]
    public async Task DefeatedBoss_IsPerDescent_ANewDescentReopensItWithANewSeed()
    {
        var (player, session) = await OpenAsync(win: true);
        var (log, result) = BossClient.Play(Pack, session);
        await player.PostOkAsync(Submit, SubmitBody(player, session, log, "victory", result.Hash));
        Assert.Equal("boss_already_defeated", await ErrorAsync(player, Start, StartBody(player), HttpStatusCode.Conflict));

        await ExecuteAsync(ConnectionString, $"UPDATE generations SET descent_number = 1 WHERE account_id = '{player.AccountId}' AND ended_at IS NULL");
        var floor = Floor(await player.SyncAsync(player.Version));
        Assert.Equal((0, false, false), (floor["depth"]!.GetValue<int>(), floor["boss_gate_open"]!.GetValue<bool>(), floor["boss_defeated"]!.GetValue<bool>()));
        Assert.Equal("depth_not_full", await ErrorAsync(player, Start, StartBody(player), HttpStatusCode.Conflict));

        await ExpeditionAsync(player, 120);
        var reopened = (await player.PostOkAsync(Start, StartBody(player)))["boss_session"]!;

        var kol = await KolAsync(player);
        Assert.Equal(BossClient.Hex(kol.Gen(1).Descent(1).Boss(1, 0)), reopened["boss_seed"]!.GetValue<string>());
        Assert.NotEqual(session["boss_seed"]!.GetValue<string>(), reopened["boss_seed"]!.GetValue<string>());
        Assert.Equal(new[] { "0|true|1", "1|false|1" }, await QueryAsync($"""
            SELECT descent_number || '|' || boss_defeated || '|' || boss_sessions_started FROM floor_progress
            WHERE account_id = '{player.AccountId}' ORDER BY descent_number
            """));
    }

    // ---- Yardımcılar ----

    /// <summary>
    /// Kapısı açılmış (gerçek yolla: 120 dakikalık sefer, dönüş toplanır) ve oturumu açılmış oyuncu. Hesabın kol_seed'i,
    /// ilk oturumun otomatik oyuncuyla kazanıldığı (ya da kaybedildiği) bir değere ayarlanır; arama sabit olduğu için her
    /// koşuda aynı değer bulunur. Yanıttaki boss_seed'in o kol_seed'in Core yaprağı olduğu ayrıca doğrulanır.
    /// </summary>
    private async Task<(Player Player, JsonNode Session)> OpenAsync(bool win)
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        await ExpeditionAsync(player, 120);
        Assert.True(Floor(player.Last!)["boss_gate_open"]!.GetValue<bool>());

        var heroes = player.Last!["heroes"]!.AsArray();
        var kol = BossClient.FindKol(Pack, i => heroes[i]!["status"]!.GetValue<string>() == "wounded", 0, win);
        await ExecuteAsync(ConnectionString, $"UPDATE accounts SET kol_seed = {unchecked((long)kol)} WHERE id = '{player.AccountId}'");
        var session = (await player.PostOkAsync(Start, StartBody(player)))["boss_session"]!;
        Assert.Equal(BossClient.Hex(RootSeeds.KolFromStored(kol).Gen(1).Descent(0).Boss(1, 0)), session["boss_seed"]!.GetValue<string>());
        Assert.Equal(win, BossClient.Play(Pack, session).Result.Won);
        return (player, session);
    }

    /// <summary>Bütün kadroyla kat 1'e sıradan sefer, süre dolunca dönüşü toplar.</summary>
    private async Task ExpeditionAsync(Player player, int minutes)
    {
        var heroes = player.Last!["heroes"]!.AsArray().Select(h => h!["id"]!.GetValue<Guid>()).ToArray();
        await player.PostOkAsync("/expeditions/ordinary/start", new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), queue_index = 0, hero_ids = heroes, layer = Layer,
            duration_minutes = minutes,
        });
        Api.Time.Advance(TimeSpan.FromMinutes(minutes));
        await player.PostOkAsync("/expeditions/collect",
            new { state_version = player.Version, request_id = Guid.NewGuid(), kind = "ordinary", queue_index = 0 });
    }

    private async Task AssertNoRewardAsync(Player player, long embers, int items, int status)
    {
        Assert.Equal(embers, await EmbersAsync(player));
        Assert.Equal(items, await ItemCountAsync(player));
        Assert.Equal(new[] { $"{status}|false" }, await QueryAsync($"""
            SELECT s.status || '|' || f.boss_defeated
            FROM boss_sessions s JOIN floor_progress f ON f.generation_id = s.generation_id AND f.layer_id = s.layer_id
            WHERE s.account_id = '{player.AccountId}'
            """));
    }

    private async Task<KolSeed> KolAsync(Player player) =>
        RootSeeds.KolFromStored(unchecked((ulong)long.Parse((await QueryAsync($"SELECT kol_seed FROM accounts WHERE id = '{player.AccountId}'")).Single())));

    private async Task<long> EmbersAsync(Player player) =>
        long.Parse((await QueryAsync($"SELECT embers FROM generations WHERE account_id = '{player.AccountId}' AND ended_at IS NULL")).Single());

    private async Task<int> ItemCountAsync(Player player) =>
        int.Parse((await QueryAsync($"SELECT count(*) FROM items WHERE account_id = '{player.AccountId}'")).Single());

    private static JsonNode Floor(JsonObject body) => body["floors"]!.AsArray().Single(f => f!["layer"]!.GetValue<string>() == Layer)!;

    private static async Task<string> ErrorAsync(Player player, string path, object body, HttpStatusCode expected) =>
        (await player.PostOkAsync(path, body, expected))["error"]!.GetValue<string>();

    private static object StartBody(Player player) => new
    {
        state_version = player.Version, request_id = Guid.NewGuid(), layer = Layer,
        hero_ids = player.Last!["heroes"]!.AsArray().Select(h => h!["id"]!.GetValue<Guid>()).ToArray(),
    };

    private static object SubmitBody(Player player, JsonNode session, string[] log, string outcome, string hash) => new
    {
        state_version = player.Version, request_id = Guid.NewGuid(), session_id = session["id"]!.GetValue<Guid>(), log, outcome, hash,
    };
}
