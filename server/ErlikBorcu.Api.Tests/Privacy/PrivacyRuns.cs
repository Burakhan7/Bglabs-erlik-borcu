using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using ErlikBorcu.Api.Tests.Auth;
using ErlikBorcu.Api.Tests.Sync;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Core.Lineage;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace ErlikBorcu.Api.Tests.Privacy;

/// <summary>
/// Gizlilik taramasının (F2-07) koşuları. Aynı senaryo takımı, karalığı farklı birkaç hesapta koşar:
/// <list type="bullet">
///   <item>Her hesabın karalık günlüğü, Core'un yeniden oynatmasıyla tutan gerçek olaylardan kurulur. Böylece sunucu
///   karalığı kendi yazıyormuş gibi okur ve olayla değişen yollar da bozulmaz.</item>
///   <item>Hesapların kol_seed'i ve saati aynıdır. Zafer oturumundan önce kol_seed takımın haline göre yeniden seçilir;
///   hal her koşuda aynı olduğu için seçilen değer de aynıdır. Karalık dışında her şey aynı, yanıtlar da aynı olmalıdır.</item>
///   <item>Ortam Production'dır, istemcinin gördüğü odur. Günlük düzeyi Debug'dır, EF Core komutları dahil.</item>
/// </list>
/// Her istek (gövde, başlıklar) ve her günlük kaydı saklanır; testler bunları tarar.
/// </summary>
public sealed class PrivacyRuns : IAsyncLifetime
{
    /// <summary>
    /// Karalık değerleri: kademe sınırlarının iki yanı (25/26, 60/61, 85/86), ayırt edici değerler (37, 63, 88) ve yan
    /// kanal çifti (41/49, ikisi de erlik; senaryonun gömme kararı -3 ile 38 ve 46, yine erlik).
    /// </summary>
    public static readonly int[] Values = { 25, 26, 37, 41, 49, 60, 61, 63, 85, 86, 88 };

    public const int SideChannelA = 41;
    public const int SideChannelB = 49;

    /// <summary>Bir oyun gününün 01:10 UTC'si; gelecekte, çünkü sahte saat geri gidemez.</summary>
    private static readonly DateTimeOffset T0 = DateTimeOffset.FromUnixTimeSeconds(new GameDay(30_000).StartUtcSeconds).AddMinutes(10);

    /// <summary>
    /// Günlük kurmak için olay paletleri: deltalar koşudan koşuya değişsin ki her sayı (delta da) en az bir koşunun
    /// değer kümesinde olmasın. Tek seferlik olaylar bir kez, diğerleri gerektiği kadar; kalan 2 ve 1 ile kapanır.
    /// </summary>
    private static readonly Step[][] Palettes =
    {
        new[] { Step.Floor6, Step.Sacrifice, Step.Melt },
        new[] { Step.Sacrifice, Step.Set },
        new[] { Step.Floor6, Step.Set, Step.Melt },
        new[] { Step.Melt },
        new[] { Step.Set, Step.Lie },
    };

    private string _admin = "";
    private string _database = "";

    public IReadOnlyList<Run> Runs { get; private set; } = Array.Empty<Run>();

    /// <summary>Uygulamanın eşlediği bütün uçlar (yöntem ve yol kalıbı).</summary>
    public IReadOnlyList<(string Method, string Pattern)> Endpoints { get; private set; } = Array.Empty<(string, string)>();

    public ContentPack Pack { get; private set; } = null!;

    private string ConnectionString => new NpgsqlConnectionStringBuilder(_admin) { Database = _database }.ConnectionString;

    public async Task InitializeAsync()
    {
        _admin = AuthApiPostgresTests.AdminConnectionString();
        _database = "erlik_test_" + Guid.NewGuid().ToString("N");
        await ExecuteAsync(_admin, $"CREATE DATABASE \"{_database}\"");
        // Migration'lar koşulardan önce uygulanır: yoksa yalnızca ilk koşunun günlüğünde DDL olur (ör. "status BETWEEN
        // 0 AND 4"), koşular aynı açılışı görmez.
        using (var warmUp = new TestApi(ConnectionString))
        {
            Pack = warmUp.Services.GetRequiredService<ContentPack>();
        }

        var runs = new List<Run>();
        for (var i = 0; i < Values.Length; i++)
        {
            runs.Add(await RunAsync(Values[i], Palettes[i % Palettes.Length]));
        }

        Runs = runs;
    }

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await ExecuteAsync(_admin, $"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)");
    }

    public Run Of(int value) => Runs.Single(r => r.Value == value);

    // ---- Bir koşu ----

    private async Task<Run> RunAsync(int value, Step[] palette)
    {
        var healthy = new StrongBox<bool>(true);
        var settings = new Dictionary<string, string?>
        {
            ["Logging:LogLevel:Default"] = "Debug",
            ["Logging:LogLevel:Microsoft.AspNetCore"] = "Debug",
            ["Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command"] = "Debug",
        };
        using var api = new TestApi(ConnectionString, settings, "Production", services => services.Configure<HealthCheckServiceOptions>(o =>
        {
            // Test ortamında Redis yok (TestApi kapalı bir porta bağlar); /health'in 200'ü için Redis denetimi çıkarılır,
            // 503'ü için denetimi elle düşürülebilen bir anahtar eklenir. PostgreSQL denetimi gerçektir.
            foreach (var redis in o.Registrations.Where(r => r.Name == "redis").ToList())
            {
                o.Registrations.Remove(redis);
            }

            o.Registrations.Add(new HealthCheckRegistration("switch",
                _ => new SwitchCheck(healthy), failureStatus: null, tags: null));
        }));
        api.Time.SetUtcNow(T0);
        var recorder = new Recorder();
        using var http = api.CreateDefaultClient(recorder);
        var c = new RunClient(http, recorder);
        var layer = Pack.Layers.OrderBy(l => l.Order).First().Id.Value;

        // Kimlik.
        var secret = TestApi.NewInstallSecret();
        var guest = await c.CallAsync("guest", HttpMethod.Post, "/auth/guest", new { install_secret = secret }, 201, auth: false);
        c.Tokens(guest!);
        var accountId = guest!["account_id"]!.GetValue<Guid>();
        await c.CallAsync("guest_invalid_secret", HttpMethod.Post, "/auth/guest", new { install_secret = "kisa" }, 400, auth: false);
        await c.CallAsync("guest_already_registered", HttpMethod.Post, "/auth/guest", new { install_secret = secret }, 409, auth: false);
        var login = await c.CallAsync("login", HttpMethod.Post, "/auth/login", new { account_id = accountId, install_secret = secret }, 200, auth: false);
        await c.CallAsync("login_invalid", HttpMethod.Post, "/auth/login",
            new { account_id = accountId, install_secret = TestApi.NewInstallSecret() }, 401, auth: false);
        await c.CallAsync("refresh_invalid", HttpMethod.Post, "/auth/refresh", new { refresh_token = "yok" }, 401, auth: false);
        await c.CallAsync("logout", HttpMethod.Post, "/auth/logout", new { refresh_token = login!["refresh_token"]!.GetValue<string>() }, 204, auth: false);
        await c.CallAsync("logout_malformed", HttpMethod.Post, "/auth/logout", null, 400, auth: false, raw: "{");
        await c.CallAsync("me", HttpMethod.Get, "/me", null, 200);
        await c.CallAsync("me_unauthenticated", HttpMethod.Get, "/me", null, 401, auth: false);

        // Hesap: sabit kol_seed (her koşuda aynı oyun), ilk sync, sonra karalık günlüğü.
        await KolAsync(accountId, BossClient.SearchFrom);
        await c.CallAsync("sync_first", HttpMethod.Post, "/sync", new { state_version = 0, heir_name = "Er" }, 200);
        var crafted = await CraftAsync(accountId, value, palette);
        var tier = await c.CallAsync("sync_tier", HttpMethod.Post, "/sync", new { state_version = c.Version }, 200);
        await c.CallAsync("sync_stale", HttpMethod.Post, "/sync", new { state_version = 0 }, 409);
        await c.CallAsync("sync_missing_version", HttpMethod.Post, "/sync", new { }, 400);
        await c.CallAsync("sync_malformed", HttpMethod.Post, "/sync", null, 400, raw: "{\"state_version\":");
        await c.CallAsync("sync_unauthenticated", HttpMethod.Post, "/sync", new { state_version = c.Version }, 401, auth: false);

        // Sefer ve boss kapısı.
        await c.CallAsync("boss_start_depth_not_full", HttpMethod.Post, "/boss/start", BossStart(c, layer), 409);
        await c.CallAsync("ordinary_start", HttpMethod.Post, "/expeditions/ordinary/start", Ordinary(c, layer), 200);
        await c.CallAsync("ordinary_start_busy", HttpMethod.Post, "/expeditions/ordinary/start", Ordinary(c, layer), 409);
        await c.CallAsync("ordinary_start_unknown_layer", HttpMethod.Post, "/expeditions/ordinary/start", Ordinary(c, "kat_9999"), 400);
        await c.CallAsync("collect_not_finished", HttpMethod.Post, "/expeditions/collect", Collect(c, "ordinary"), 409);
        // Yol Tütsüsü (F3-05): satın alma yok, eldeki tütsü SQL ile verilir. 120 dakikalık seferi anında tamamlar; saat
        // yine 120 dakika ilerler, böylece sonraki senaryolar tütsüsüz koşudakiyle aynı saatte oynar.
        await ExecuteAsync(ConnectionString, $"UPDATE account_resources SET incense_balance = 1 WHERE account_id = '{accountId}'");
        await c.CallAsync("incense_unknown_queue", HttpMethod.Post, "/expeditions/incense", Incense(c, 7), 400);
        await c.CallAsync("incense", HttpMethod.Post, "/expeditions/incense", Incense(c), 200);
        await c.CallAsync("incense_none", HttpMethod.Post, "/expeditions/incense", Incense(c), 409);
        api.Time.Advance(TimeSpan.FromMinutes(120));
        await c.CallAsync("collect_ordinary", HttpMethod.Post, "/expeditions/collect", Collect(c, "ordinary"), 200);

        // Boss: ret, bırakma, zafer ve idempotent tekrar.
        var first = (await c.CallAsync("boss_start", HttpMethod.Post, "/boss/start", BossStart(c, layer), 200))!["boss_session"]!;
        await c.CallAsync("boss_start_session_open", HttpMethod.Post, "/boss/start", BossStart(c, layer), 409);
        await c.CallAsync("boss_submit_missing_log", HttpMethod.Post, "/boss/submit",
            new { state_version = c.Version, request_id = Guid.NewGuid(), session_id = Id(first) }, 400);
        var tampered = BossClient.Play(Pack, first).Log.ToArray();
        tampered[0] = tampered[0].Replace("Attack", "Defend", StringComparison.Ordinal).Replace("Skill", "Attack", StringComparison.Ordinal);
        var rejected = await c.CallAsync("boss_submit_rejected", HttpMethod.Post, "/boss/submit",
            Submit(c, first, tampered, "victory", new string('0', 64)), 200);
        Assert.Equal("rejected", rejected!["boss_result"]!["status"]!.GetValue<string>());
        await c.CallAsync("boss_abandon_closed", HttpMethod.Post, "/boss/abandon", Abandon(c, first), 409);
        var second = (await c.CallAsync("boss_start_second", HttpMethod.Post, "/boss/start", BossStart(c, layer), 200))!["boss_session"]!;
        await c.CallAsync("boss_abandon", HttpMethod.Post, "/boss/abandon", Abandon(c, second), 200);
        // Ret ve bırakma takımı yaraladı; 30 dakikalık bir sefer dönüşte iyileştirir. Üçüncü oturumun (numara 2) otomatik
        // oyuncuyla kazanılması için kol_seed takımın o anki haline göre seçilir: hal her koşuda aynı, seçim de aynı.
        await c.CallAsync("ordinary_start_heal", HttpMethod.Post, "/expeditions/ordinary/start", Ordinary(c, layer, 30), 200);
        api.Time.Advance(TimeSpan.FromMinutes(30));
        await c.CallAsync("collect_heal", HttpMethod.Post, "/expeditions/collect", Collect(c, "ordinary"), 200);
        var statuses = c.Last!["heroes"]!.AsArray().Select(h => h!["status"]!.GetValue<string>()).ToArray();
        await KolAsync(accountId, BossClient.FindKol(Pack, i => statuses[i] == "wounded", 2, win: true));
        var third = (await c.CallAsync("boss_start_third", HttpMethod.Post, "/boss/start", BossStart(c, layer), 200))!["boss_session"]!;
        var (log, result) = BossClient.Play(Pack, third);
        Assert.True(result.Won, "Üçüncü oturum kazanılmalıydı (kol_seed araması).");
        var won = Submit(c, third, log, "victory", result.Hash);
        await c.CallAsync("boss_submit_won", HttpMethod.Post, "/boss/submit", won, 200);
        await c.CallAsync("boss_submit_repeat", HttpMethod.Post, "/boss/submit", won, 200, keepLast: false);

        // Envanter. Reroll bedeli için kor eklenir (her koşuda aynı miktar).
        await ExecuteAsync(ConnectionString, $"UPDATE generations SET embers = embers + 10000 WHERE account_id = '{accountId}' AND ended_at IS NULL");
        await c.CallAsync("sync_before_inventory", HttpMethod.Post, "/sync", new { state_version = c.Version }, 200);
        // Reroll edilebilsin: affix'i olan (Common olmayan) kuşanılmamış ilk eşya.
        var item = c.Last!["inventory"]!.AsArray().First(i => i!["equipped_hero"] is null && i["affixes"]!.AsArray().Count > 0)!;
        var itemId = item["id"]!.GetValue<Guid>();
        var hero = c.Last!["heroes"]!.AsArray()[0]!["id"]!.GetValue<Guid>();
        await c.CallAsync("equip", HttpMethod.Post, "/inventory/equip", Equip(c, itemId, hero, item["slot"]!.GetValue<string>()), 200);
        await c.CallAsync("equip_unknown_item", HttpMethod.Post, "/inventory/equip", Equip(c, Guid.NewGuid(), hero, "weapon"), 400);
        await c.CallAsync("unequip", HttpMethod.Post, "/inventory/unequip", ItemBody(c, itemId), 200);
        await c.CallAsync("unequip_not_equipped", HttpMethod.Post, "/inventory/unequip", ItemBody(c, itemId), 409);
        await c.CallAsync("reroll", HttpMethod.Post, "/inventory/reroll", ItemBody(c, itemId), 200);
        await c.CallAsync("reroll_unknown_item", HttpMethod.Post, "/inventory/reroll", ItemBody(c, Guid.NewGuid()), 400);
        await c.CallAsync("melt", HttpMethod.Post, "/inventory/melt", ItemBody(c, itemId), 200);
        await c.CallAsync("melt_gone", HttpMethod.Post, "/inventory/melt", ItemBody(c, itemId), 400);

        // Derin sefer ve ölüm kararı (kahraman dönüşte düşmemişse SQL ile düşürülür; her koşuda aynı).
        await c.CallAsync("deep_start", HttpMethod.Post, "/expeditions/deep/start", Deep(c, hero, layer), 200);
        await c.CallAsync("deep_start_busy", HttpMethod.Post, "/expeditions/deep/start", Deep(c, hero, layer), 409);
        api.Time.Advance(TimeSpan.FromMinutes(DeepRules.DurationMinutes));
        await c.CallAsync("collect_deep", HttpMethod.Post, "/expeditions/collect", Collect(c, "deep"), 200);
        await ExecuteAsync(ConnectionString, $"UPDATE heroes SET status = 4, fallen_layer_id = '{layer}' WHERE id = '{hero}' AND status <> 4");
        await c.CallAsync("sync_fallen", HttpMethod.Post, "/sync", new { state_version = c.Version }, 200);
        await c.CallAsync("death_decision", HttpMethod.Post, "/expeditions/death-decision", Decision(c, hero), 200);
        await c.CallAsync("death_decision_not_fallen", HttpMethod.Post, "/expeditions/death-decision", Decision(c, hero), 409);

        // Kapı (F2-08): günlük kahraman ilk sync'te, alt sınır kahramanları her dönüşte geldi (kadro temel sayının altında).
        var door = c.Last!["lodge"]!["door"]!.AsArray();
        var daily = door.First(d => d!["kind"]!.GetValue<string>() == "daily")!["id"]!.GetValue<Guid>();
        var floor = door.Where(d => d!["kind"]!.GetValue<string>() == "floor").Select(d => d!["id"]!.GetValue<Guid>()).ToArray();
        Assert.True(floor.Length >= 3, $"Kapıda {floor.Length} alt sınır kahramanı var.");
        await c.CallAsync("door_accept", HttpMethod.Post, "/door/accept", DoorBody(c, daily), 200);
        await c.CallAsync("door_accept_not_waiting", HttpMethod.Post, "/door/accept", DoorBody(c, daily), 409);
        await c.CallAsync("door_decline", HttpMethod.Post, "/door/decline", DoorBody(c, floor[0]), 200);
        await c.CallAsync("door_decline_unknown", HttpMethod.Post, "/door/decline", DoorBody(c, Guid.NewGuid()), 400);
        var leaving = c.Last!["heroes"]!.AsArray().First(h => h!["status"]!.GetValue<string>() != "fallen")!["id"]!.GetValue<Guid>();
        await c.CallAsync("door_replace", HttpMethod.Post, "/door/replace", Replace(c, floor[1], leaving), 200);
        await c.CallAsync("door_replace_unknown_hero", HttpMethod.Post, "/door/replace", Replace(c, floor[2], Guid.NewGuid()), 400);

        // Yüzleşme (F3-08): Redescent karşılaması. İniş ve yeni inişin dolu derinliği SQL ile kurulur (Redescent'in kendisi
        // sonraki bir görevde). Karşılama kademeye göre seçilir (yüksek kademede başka satır); yanıtta yalnızca satır kimlikleri
        // vardır, durum ya da Karalık yoktur. İlk yüzleşme (sahne) yukarıdaki ilk oturumda açıldı.
        await ExecuteAsync(ConnectionString, $"""
            UPDATE generations SET descent_number = 1 WHERE account_id = '{accountId}' AND ended_at IS NULL;
            INSERT INTO floor_progress (generation_id, descent_number, layer_id, account_id, depth, boss_defeated, boss_sessions_started)
            SELECT id, 1, '{layer}', account_id, 10000, false, 0 FROM generations WHERE account_id = '{accountId}' AND ended_at IS NULL;
            """);
        await c.CallAsync("sync_redescent", HttpMethod.Post, "/sync", new { state_version = c.Version }, 200);
        var fighters = c.Last!["heroes"]!.AsArray().Where(h => h!["status"]!.GetValue<string>() != "fallen").Select(h => h!["id"]!.GetValue<Guid>()).ToArray();
        await c.CallAsync("boss_start_unknown_hero", HttpMethod.Post, "/boss/start",
            new { state_version = c.Version, request_id = Guid.NewGuid(), hero_ids = new[] { Guid.NewGuid() }, layer }, 400);
        var greeted = (await c.CallAsync("boss_start_greeting", HttpMethod.Post, "/boss/start",
            new { state_version = c.Version, request_id = Guid.NewGuid(), hero_ids = fighters, layer }, 200))!["boss_session"]!;
        Assert.Equal("greeting", greeted["confrontation"]!["kind"]!.GetValue<string>());
        await c.CallAsync("boss_abandon_greeting", HttpMethod.Post, "/boss/abandon", Abandon(c, greeted), 200);

        // Giriş (F3-04): giriş açık ikinci bir sunucu (aynı veritabanı, aynı ortam ve günlük düzeyi) ve yeni bir misafir.
        // Diğer senaryolar girişi kapalı sunucuda hazır kadroyla oynar; girişin kendisi burada, baştan sona.
        var introLogs = await IntroAsync(settings, recorder, layer);

        // Sağlık.
        await c.CallAsync("health", HttpMethod.Get, "/health", null, 200, auth: false);
        healthy.Value = false;
        await c.CallAsync("health_unhealthy", HttpMethod.Get, "/health", null, 503, auth: false);

        Endpoints = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? new[] { "*" })
                .Select(m => (m, e.RoutePattern.RawText ?? "")))
            .Order().ToArray();

        var numbers = await NumbersAsync(accountId, crafted.Count);
        return new Run(value, crafted, numbers, recorder.Exchanges, api.Logs.Records.Concat(introLogs).ToList(),
            tier!["crow_address"]!.GetValue<string>() + "|" + tier["mirror_face"]!.GetValue<string>());
    }

    /// <summary>
    /// Girişin senaryoları: her adımın niyeti, atlama, geri alma, bilinmeyen niyet, giriş sürerken başka eylem, öğretici
    /// seferin ikinci başlatılması ve erken toplanması, ilk eritme ve bitmiş giriş. Hesabın kol_seed'i ve saati her koşuda
    /// aynıdır; girişte karalık 20'dir (kanon sabiti), koşudan koşuya değişmez.
    /// </summary>
    private async Task<IReadOnlyList<LogRecord>> IntroAsync(Dictionary<string, string?> settings, Recorder recorder, string layer)
    {
        using var api = new TestApi(ConnectionString, new Dictionary<string, string?>(settings) { ["Intro:Enabled"] = "true" }, "Production");
        api.Time.SetUtcNow(T0);
        var introRecorder = new Recorder(recorder.Exchanges);
        using var http = api.CreateDefaultClient(introRecorder);
        var c = new RunClient(http, introRecorder);
        var guest = await c.CallAsync("intro_guest", HttpMethod.Post, "/auth/guest", new { install_secret = TestApi.NewInstallSecret() }, 201, auth: false);
        c.Tokens(guest!);
        await KolAsync(guest!["account_id"]!.GetValue<Guid>(), BossClient.SearchFrom);
        await c.CallAsync("intro_sync_first", HttpMethod.Post, "/sync", new { state_version = 0, heir_name = "Er" }, 200);
        await c.CallAsync("intro_witness_death", HttpMethod.Post, "/intro/advance", Intro(c, "witness_death"), 200);
        await c.CallAsync("intro_skip", HttpMethod.Post, "/intro/advance", Intro(c, "collect_tutorial"), 409);
        await c.CallAsync("intro_invalid_intent", HttpMethod.Post, "/intro/advance", Intro(c, "skip_intro"), 400);
        await c.CallAsync("intro_accept_name", HttpMethod.Post, "/intro/advance", Intro(c, "accept_name"), 200);
        await c.CallAsync("intro_undo", HttpMethod.Post, "/intro/advance", Intro(c, "witness_death"), 409);
        var door = c.Last!["lodge"]!["door"]!.AsArray().Single()!["id"]!.GetValue<Guid>();
        await c.CallAsync("intro_door_accept", HttpMethod.Post, "/door/accept", DoorBody(c, door), 200);
        await c.CallAsync("intro_ordinary_start", HttpMethod.Post, "/expeditions/ordinary/start", Ordinary(c, layer), 409);
        await c.CallAsync("intro_start_tutorial", HttpMethod.Post, "/intro/advance", Intro(c, "start_tutorial"), 200);
        await c.CallAsync("intro_start_tutorial_again", HttpMethod.Post, "/intro/advance", Intro(c, "start_tutorial"), 409);
        await c.CallAsync("intro_collect_not_finished", HttpMethod.Post, "/intro/advance", Intro(c, "collect_tutorial"), 409);
        api.Time.Advance(TimeSpan.FromSeconds(60));
        var collected = await c.CallAsync("intro_collect_tutorial", HttpMethod.Post, "/intro/advance", Intro(c, "collect_tutorial"), 200);
        var item = collected!["collected"]!["items"]!.AsArray().Single()!["id"]!.GetValue<Guid>();
        await c.CallAsync("intro_first_melt", HttpMethod.Post, "/inventory/melt", ItemBody(c, item), 200);
        await c.CallAsync("intro_done", HttpMethod.Post, "/intro/advance", Intro(c, "witness_death"), 409);
        return api.Logs.Records;
    }

    private static object Intro(RunClient c, string intent) => new { state_version = c.Version, request_id = Guid.NewGuid(), intent };

    /// <summary>
    /// Karalığı <paramref name="value"/>'ya getiren gerçek olaylar: ilk kuşak 20'den başlar, palet olayları sırayla,
    /// kalanı 2 ve 1 kapatır. Satırlar ve karalık satırı, sunucunun kendi yazacağı gibi yazılır.
    /// </summary>
    private async Task<IReadOnlyList<Crafted>> CraftAsync(Guid accountId, int value, Step[] palette)
    {
        var generation = (await QueryAsync($"SELECT generation_id FROM karalik WHERE account_id = '{accountId}'")).Single();
        var steps = new List<Step>();
        var rest = value - 20;
        foreach (var step in palette.Concat(new[] { Step.Lie, Step.Reroll }))
        {
            var times = step.Once ? (rest >= step.Delta ? 1 : 0) : rest / step.Delta;
            steps.AddRange(Enumerable.Repeat(step, times));
            rest -= times * step.Delta;
        }

        Assert.Equal(0, rest);
        var crafted = new List<Crafted>();
        var current = 20;
        var sql = new StringBuilder();
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var entry = new Crafted(step.Kind, step.Subject(i), step.Delta, current, current + step.Delta);
            crafted.Add(entry);
            current = entry.After;
            sql.Append(CultureInfo.InvariantCulture, $"""
                INSERT INTO karalik_log (account_id, generation_id, sequence, event, subject, delta, before, after, created_at)
                VALUES ('{accountId}', '{generation}', {i}, {(int)entry.Kind}, '{entry.Subject}', {entry.Delta}, {entry.Before}, {entry.After}, '{T0:O}');
                """);
        }

        sql.Append(CultureInfo.InvariantCulture, $"UPDATE karalik SET value = {value}, recorded_changes = {steps.Count} WHERE generation_id = '{generation}';");
        await ExecuteAsync(ConnectionString, sql.ToString());
        return crafted;
    }

    /// <summary>
    /// Koşunun karalık sayıları: şimdiki değer, günlükteki bütün önce/sonra değerleri ve kurulan olayların deltaları.
    /// İki sayı bilerek dışarıda: ilk kuşağın başlangıcı 20 (kanon sabiti, her hesapta aynı, bilgi taşımaz) ve
    /// senaryonun kendi gömme kararının deltası -3 (Core'da public sabit, istemci kararı kendisi verir). Gömmenin
    /// önce/sonra değerleri kümededir.
    /// </summary>
    private async Task<IReadOnlySet<long>> NumbersAsync(Guid accountId, int crafted)
    {
        var numbers = new HashSet<long>();
        numbers.UnionWith((await QueryAsync($"SELECT value FROM karalik WHERE account_id = '{accountId}'")).Select(long.Parse));
        var rows = await QueryAsync($"SELECT sequence, delta, before, after FROM karalik_log WHERE account_id = '{accountId}'", 4);
        for (var i = 0; i < rows.Count; i += 4)
        {
            if (int.Parse(rows[i], CultureInfo.InvariantCulture) < crafted)
            {
                numbers.Add(Math.Abs(long.Parse(rows[i + 1], CultureInfo.InvariantCulture)));
            }

            numbers.Add(long.Parse(rows[i + 2], CultureInfo.InvariantCulture));
            numbers.Add(long.Parse(rows[i + 3], CultureInfo.InvariantCulture));
        }

        numbers.Remove(20);
        return numbers;
    }

    // ---- İstek gövdeleri ----

    private static Guid Id(JsonNode session) => session["id"]!.GetValue<Guid>();

    private static Guid[] Heroes(RunClient c) => c.Last!["heroes"]!.AsArray().Select(h => h!["id"]!.GetValue<Guid>()).ToArray();

    private static object BossStart(RunClient c, string layer) =>
        new { state_version = c.Version, request_id = Guid.NewGuid(), hero_ids = Heroes(c), layer };

    private static object Submit(RunClient c, JsonNode session, string[] log, string outcome, string hash) =>
        new { state_version = c.Version, request_id = Guid.NewGuid(), session_id = Id(session), log, outcome, hash };

    private static object Abandon(RunClient c, JsonNode session) => new { state_version = c.Version, request_id = Guid.NewGuid(), session_id = Id(session) };

    private static object Ordinary(RunClient c, string layer, int minutes = 120) => new
    {
        state_version = c.Version, request_id = Guid.NewGuid(), queue_index = 0, hero_ids = Heroes(c), layer, duration_minutes = minutes,
    };

    private static object Incense(RunClient c, int queue = 0) => new { state_version = c.Version, request_id = Guid.NewGuid(), queue_index = queue };

    private static object Collect(RunClient c, string kind) => kind == "deep"
        ? new { state_version = c.Version, request_id = Guid.NewGuid(), kind }
        : (object)new { state_version = c.Version, request_id = Guid.NewGuid(), kind, queue_index = 0 };

    private static object Deep(RunClient c, Guid hero, string layer) =>
        new { state_version = c.Version, request_id = Guid.NewGuid(), hero_ids = new[] { hero }, layer, telling = "truth" };

    private static object Decision(RunClient c, Guid hero) => new { state_version = c.Version, request_id = Guid.NewGuid(), hero_id = hero, decision = "bury" };

    private static object Equip(RunClient c, Guid item, Guid hero, string slot) =>
        new { state_version = c.Version, request_id = Guid.NewGuid(), item_id = item, hero_id = hero, slot };

    private static object ItemBody(RunClient c, Guid item) => new { state_version = c.Version, request_id = Guid.NewGuid(), item_id = item };

    private static object DoorBody(RunClient c, Guid door) => new { state_version = c.Version, request_id = Guid.NewGuid(), door_hero_id = door };

    private static object Replace(RunClient c, Guid door, Guid hero) =>
        new { state_version = c.Version, request_id = Guid.NewGuid(), door_hero_id = door, hero_id = hero };

    // ---- Veritabanı ----

    private Task KolAsync(Guid accountId, ulong kol) =>
        ExecuteAsync(ConnectionString, $"UPDATE accounts SET kol_seed = {unchecked((long)kol)} WHERE id = '{accountId}'");

    private async Task<List<string>> QueryAsync(string sql, int columns = 1)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            for (var i = 0; i < columns; i++)
            {
                rows.Add(Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)!);
            }
        }

        return rows;
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    // ---- Türler ----

    private sealed record Step(BlackeningEvent Kind, int Delta, bool Once, string Prefix)
    {
        public static readonly Step Floor6 = new(BlackeningEvent.Floor6Bargain, 15, true, "");
        public static readonly Step Sacrifice = new(BlackeningEvent.Floor3Sacrifice, 10, true, "");
        public static readonly Step Set = new(BlackeningEvent.FullAncestorSet, 5, false, "set_9");
        public static readonly Step Melt = new(BlackeningEvent.MeltFallenHero, 4, false, "hero_9");
        public static readonly Step Lie = new(BlackeningEvent.LieToHero, 2, false, "hero_8");
        public static readonly Step Reroll = new(BlackeningEvent.ExcessiveReroll, 1, false, "");

        /// <summary>"Bir kez" kuralına takılmasın diye her satırın konusu ayrı; paketteki gerçek kimliklerle çakışmaz.</summary>
        public string Subject(int index) => Kind switch
        {
            BlackeningEvent.ExcessiveReroll => (0xF000 + index).ToString("x", CultureInfo.InvariantCulture),
            _ when Prefix.Length > 0 => Prefix + index.ToString("000", CultureInfo.InvariantCulture),
            _ => "",
        };
    }

    private sealed class SwitchCheck(StrongBox<bool> healthy) : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(healthy.Value ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy());
    }

    /// <summary>
    /// Her isteği ve yanıtını (durum, başlıklar, gövde) o anki senaryo adıyla saklar. İkinci sunucunun kaydedicisi aynı
    /// listeye yazar (işleyici tek bir istemciye bağlanabilir).
    /// </summary>
    private sealed class Recorder(List<Exchange>? exchanges = null) : DelegatingHandler
    {
        public string Scenario { get; set; } = "";

        public List<Exchange> Exchanges { get; } = exchanges ?? new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var headers = response.Headers.Concat(response.Content.Headers)
                .Select(h => new KeyValuePair<string, string>(h.Key, string.Join(",", h.Value))).ToArray();
            Exchanges.Add(new Exchange(Scenario, request.Method.Method, request.RequestUri!.AbsolutePath, (int)response.StatusCode, headers, body));
            return response;
        }
    }

    /// <summary>Senaryo istemcisi: her yetkili istekten önce refresh (sahte saat saatlerce ilerler, JWT 15 dakika).</summary>
    private sealed class RunClient(HttpClient http, Recorder recorder)
    {
        private string _access = "";
        private string _refresh = "";

        public JsonObject? Last { get; private set; }

        public long Version => Last!["state_version"]!.GetValue<long>();

        public void Tokens(JsonNode tokens)
        {
            _access = tokens["access_token"]!.GetValue<string>();
            _refresh = tokens["refresh_token"]!.GetValue<string>();
        }

        public async Task<JsonNode?> CallAsync(string scenario, HttpMethod method, string path, object? body, int expected, bool auth = true,
            string? raw = null, bool keepLast = true)
        {
            if (auth)
            {
                Tokens((await SendAsync("refresh:" + scenario, HttpMethod.Post, "/auth/refresh", new { refresh_token = _refresh }, 200, null, null))!);
            }

            var json = await SendAsync(scenario, method, path, body, expected, auth ? _access : null, raw);
            if (keepLast && expected == 200 && json is JsonObject o && o.ContainsKey("state_version") && o.ContainsKey("heroes"))
            {
                Last = o;
            }

            return json;
        }

        private async Task<JsonNode?> SendAsync(string scenario, HttpMethod method, string path, object? body, int expected, string? access, string? raw)
        {
            using var request = new HttpRequestMessage(method, path);
            if (raw != null)
            {
                request.Content = new StringContent(raw, Encoding.UTF8, "application/json");
            }
            else if (body != null)
            {
                request.Content = JsonContent.Create(body, options: TestApi.Json);
            }

            if (access != null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
            }

            recorder.Scenario = scenario;
            using var response = await http.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(expected == (int)response.StatusCode, $"{scenario} {path}: {(int)response.StatusCode} {text}");
            return PrivacyScan.Parse(text);
        }
    }
}

/// <summary>Bir koşu: karalık değeri, kurulan günlük, koşunun karalık sayıları, istekler, günlük kayıtları.</summary>
public sealed record Run(int Value, IReadOnlyList<Crafted> Crafted, IReadOnlySet<long> Numbers, IReadOnlyList<Exchange> Exchanges,
    IReadOnlyList<LogRecord> Logs, string StandingAtStart);

public sealed record Crafted(BlackeningEvent Kind, string Subject, int Delta, int Before, int After);

public sealed record Exchange(string Scenario, string Method, string Path, int Status, IReadOnlyList<KeyValuePair<string, string>> Headers, string Body);
