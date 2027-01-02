using System.Net;
using System.Text.Json.Nodes;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;

namespace ErlikBorcu.Api.Tests.Sync;

/// <summary>
/// F3-08: Kat 1 (Golden Pit) sunucuda. Kuşağın ilk inişinde Goldblack'in ilk boss oturumu yüzleşmeyi (PC sahnesi ve mobil özeti)
/// açar; yenilip yeniden denemek onu tekrar açmaz. Redescent'te sahnenin yerine karşılama gelir: 2. inişte "Yine mi sen?", 3.
/// inişte susar, yüksek Blackening'de "Sen de benim gibisin.". Seçimi sunucu yapar; yanıtta yalnızca satır kimlikleri vardır,
/// Blackening ya da kademe yoktur. Seferin şeridi için sunucu dalgayı ve boss'a kalan dalgayı verir.
/// </summary>
[Trait("Category", "Docker")]
public sealed class ConfrontationApiTests : PostgresApiTest
{
    private const string Start = "/boss/start";

    private static string Layer => FirstLayerId;

    private static Boss Goldblack => Pack.GetLayer(new LayerId(FirstLayerId)).Boss;

    private static string[] Ids(ConfrontationSection section, GreetingSituation? situation = null) =>
        Pack.ConfrontationOf(Goldblack.Glossary.Id, section, situation).Select(l => l.Id.Value).ToArray();

    [Fact]
    public async Task FirstSession_OpensTheSceneAndItsSummary_ARetryAfterDefeat_DoesNotReopenIt()
    {
        var player = await GateOpenAsync();
        var session = (await player.PostOkAsync(Start, StartBody(player)))["boss_session"]!;
        var confrontation = session["confrontation"]!;

        Assert.Equal("scene", confrontation["kind"]!.GetValue<string>());
        Assert.Equal(Ids(ConfrontationSection.Scene), Strings(confrontation["lines"]));
        Assert.Equal(Ids(ConfrontationSection.Summary), Strings(confrontation["summary"]));
        Assert.Equal("Sen de mi borcu ödemeye geldin? Ben de öyle başladım.",
            Pack.GetConfrontationLine(new ConfrontationLineId(Strings(confrontation["lines"])[0])).Text);
        Assert.Equal(session["id"]!.GetValue<Guid>(), confrontation["session"]!.GetValue<Guid>());
        Assert.Equal((Goldblack.Id.Value, 1, 0), (confrontation["boss"]!.GetValue<string>(), confrontation["generation"]!.GetValue<int>(),
            confrontation["descent"]!.GetValue<int>()));

        // Yenilgi (bırakma da yenilgidir), sonra yeni oturum: yüzleşme bu inişte tekrar açılmaz ama okunabilir kalır.
        await player.PostOkAsync("/boss/abandon", new { state_version = player.Version, request_id = Guid.NewGuid(), session_id = session["id"]!.GetValue<Guid>() });
        var retry = (await player.PostOkAsync(Start, StartBody(player)))["boss_session"]!;
        Assert.NotEqual(session["id"]!.GetValue<Guid>(), retry["id"]!.GetValue<Guid>());
        Assert.Null(retry["confrontation"]);
        var kept = player.Last!["confrontations"]!.AsArray();
        Assert.Equal(Ids(ConfrontationSection.Scene), Strings(Assert.Single(kept)!["lines"]));
        Assert.Equal(new[] { "1" }, await QueryAsync($"SELECT count(*) FROM confrontations WHERE account_id = '{player.AccountId}'"));
    }

    [Theory]
    [InlineData(1, 0, GreetingSituation.SecondDescent)]
    [InlineData(2, 0, GreetingSituation.LaterDescent)]
    [InlineData(5, 20, GreetingSituation.LaterDescent)]
    [InlineData(1, 67, GreetingSituation.Resembling)]
    [InlineData(2, 90, GreetingSituation.Resembling)]
    public async Task Redescent_GreetsInsteadOfTheScene(int descentNumber, int blackening, GreetingSituation expected)
    {
        var player = await GateOpenAsync(descentNumber, blackening);
        var confrontation = (await player.PostOkAsync(Start, StartBody(player)))["boss_session"]!["confrontation"]!;

        Assert.Equal("greeting", confrontation["kind"]!.GetValue<string>());
        Assert.Equal(Ids(ConfrontationSection.Greeting, expected), Strings(confrontation["lines"]));
        Assert.Equal(Strings(confrontation["lines"]), Strings(confrontation["summary"]));
        Assert.Equal(descentNumber, confrontation["descent"]!.GetValue<int>());
        var first = Pack.GetConfrontationLine(new ConfrontationLineId(Strings(confrontation["lines"])[0]));
        Assert.Equal(expected switch
        {
            GreetingSituation.SecondDescent => "Yine mi sen?",
            GreetingSituation.Resembling => "Sen de benim gibisin.",
            _ => "Goldblack susar.",
        }, first.Text);
    }

    [Fact]
    public async Task TheConfrontation_NamesNoBlackeningOrTier_OnlyItsLinesDiffer()
    {
        var low = await GateOpenAsync(descentNumber: 1, blackening: 10);
        var high = await GateOpenAsync(descentNumber: 1, blackening: 95);
        var a = (await low.PostOkAsync(Start, StartBody(low)))["boss_session"]!["confrontation"]!.AsObject();
        var b = (await high.PostOkAsync(Start, StartBody(high)))["boss_session"]!["confrontation"]!.AsObject();

        var keys = new[] { "session", "boss", "generation", "descent", "kind", "lines", "summary", "opened_at" };
        Assert.Equal(keys, a.Select(p => p.Key));
        Assert.Equal(keys, b.Select(p => p.Key));
        foreach (var key in new[] { "boss", "generation", "descent", "kind" })
        {
            Assert.Equal(a[key]!.ToJsonString(), b[key]!.ToJsonString());
        }

        Assert.NotEqual(Strings(a["lines"]), Strings(b["lines"]));
        foreach (var node in new JsonNode[] { a, b, low.Last!["confrontations"]!, high.Last!["confrontations"]! })
        {
            var text = node.ToJsonString();
            Assert.DoesNotMatch("(?i)kara|black|dark|abyss|master|erlik|tier|kademe|benzer|resembl|situation|durum", text);
        }
    }

    [Fact]
    public async Task Expedition_CarriesItsWave_AndTheWavesLeftToTheBoss()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        var heroes = player.Last!["heroes"]!.AsArray().Select(h => h!["id"]!.GetValue<Guid>()).ToArray();
        var started = await player.PostOkAsync("/expeditions/ordinary/start", new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), queue_index = 0, hero_ids = heroes, layer = Layer, duration_minutes = 120,
        });
        var layer = Pack.GetLayer(new LayerId(Layer));
        var first = started["queues"]![0]!["expedition"]!;
        Assert.Equal((layer.Waves[0].Id.Value, layer.Waves.Count), (first["wave"]!.GetValue<string>(), first["waves_left"]!.GetValue<int>()));

        Api.Time.Advance(TimeSpan.FromMinutes(60));
        var middle = (await player.SyncAsync(player.Version))["queues"]![0]!["expedition"]!;
        var expected = ExpeditionWaves.At(layer, middle["depth"]!.GetValue<int>());
        Assert.InRange(expected.Number, 2, layer.Waves.Count);
        Assert.Equal((expected.Current!.Id.Value, expected.Left), (middle["wave"]!.GetValue<string>(), middle["waves_left"]!.GetValue<int>()));

        Api.Time.Advance(TimeSpan.FromMinutes(60));
        var done = (await player.SyncAsync(player.Version))["queues"]![0]!["expedition"]!;
        Assert.Null(done["wave"]);
        Assert.Equal(0, done["waves_left"]!.GetValue<int>());
    }

    // ---- Yardımcılar ----

    /// <summary>
    /// Kapısı açılmış oyuncu (gerçek yolla: 120 dakikalık sefer, dönüş toplanır). İniş ve Blackening testin kurulumu olarak SQL ile
    /// verilir: Redescent henüz yok (iniş_no'yu o görev artıracak).
    /// </summary>
    private async Task<Player> GateOpenAsync(int descentNumber = 0, int blackening = -1)
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        if (descentNumber > 0)
        {
            await ExecuteAsync(ConnectionString, $"UPDATE generations SET descent_number = {descentNumber} WHERE account_id = '{player.AccountId}' AND ended_at IS NULL");
        }

        if (blackening >= 0)
        {
            await ExecuteAsync(ConnectionString, $"UPDATE karalik SET value = {blackening} WHERE account_id = '{player.AccountId}'");
        }

        await player.SyncAsync(player.Version);
        var heroes = player.Last!["heroes"]!.AsArray().Select(h => h!["id"]!.GetValue<Guid>()).ToArray();
        await player.PostOkAsync("/expeditions/ordinary/start", new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), queue_index = 0, hero_ids = heroes, layer = Layer, duration_minutes = 120,
        });
        Api.Time.Advance(TimeSpan.FromMinutes(120));
        await player.PostOkAsync("/expeditions/collect",
            new { state_version = player.Version, request_id = Guid.NewGuid(), kind = "ordinary", queue_index = 0 });
        Assert.True(player.Last!["floors"]!.AsArray().Single(f => f!["layer"]!.GetValue<string>() == Layer)!["boss_gate_open"]!.GetValue<bool>());
        return player;
    }

    private static object StartBody(Player player) => new
    {
        state_version = player.Version, request_id = Guid.NewGuid(), layer = Layer,
        hero_ids = player.Last!["heroes"]!.AsArray().Select(h => h!["id"]!.GetValue<Guid>()).ToArray(),
    };

    private static string[] Strings(JsonNode? array) => array!.AsArray().Select(n => n!.GetValue<string>()).ToArray();
}
