using System.Text.Json.Nodes;

namespace ErlikBorcu.Api.Tests.Sync;

/// <summary>
/// Envanter ve kadro bütün yanıtlarda tek ve kararlı bir sırayla döner (F3-01): eylem yanıtı bellekteki durumdan, /sync
/// veritabanından kurulsa da sıra aynıdır. İstemciler listeyi kendisi sıralamaz, sıra numarasıyla başvuru kaymaz.
/// </summary>
[Trait("Category", "Docker")]
public class ResponseOrderTests : PostgresApiTest
{
    [Fact]
    public async Task ItemsDroppedTogether_KeepTheirOrder_BetweenTheCollectResponseAndSync()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        var heroes = player.Last!["heroes"]!.AsArray().Select(h => h!["id"]!.GetValue<Guid>()).ToArray();
        await player.PostOkAsync("/expeditions/ordinary/start", new
        {
            state_version = player.Version, request_id = Guid.NewGuid(), queue_index = 0, hero_ids = heroes, layer = FirstLayerId,
            duration_minutes = 240,
        });
        Api.Time.Advance(TimeSpan.FromMinutes(240));

        var collect = await player.PostOkAsync("/expeditions/collect",
            new { state_version = player.Version, request_id = Guid.NewGuid(), kind = "ordinary", queue_index = 0 });
        var dropped = Ids(collect["collected"]!["items"]);
        // Aynı anda düşen birden fazla eşya olmalı, yoksa test sırayı sınamaz.
        Assert.True(dropped.Count >= 5, $"yalnızca {dropped.Count} eşya düştü");
        var afterCollect = Ids(collect["inventory"]);
        Assert.Equal(dropped, afterCollect.Where(dropped.Contains).ToList());

        var sync = await player.SyncAsync(player.Version);
        Assert.Equal(afterCollect, Ids(sync["inventory"]));
        Assert.Equal(Ids(collect["heroes"]), Ids(sync["heroes"]));

        // İkinci okuma da aynı sırayı verir.
        var again = await player.SyncAsync(player.Version);
        Assert.Equal(afterCollect, Ids(again["inventory"]));
    }

    [Fact]
    public async Task Roster_KeepsItsOrder_BetweenTheDoorResponseAndSync()
    {
        var player = await RegisterAsync();
        var first = await player.SyncAsync(0);
        var door = first["lodge"]!["door"]!.AsArray();
        Assert.NotEmpty(door);

        var accept = await player.PostOkAsync("/door/accept",
            new { state_version = player.Version, request_id = Guid.NewGuid(), door_hero_id = door[0]!["id"]!.GetValue<Guid>() });
        var roster = Ids(accept["heroes"]);
        Assert.Equal(Ids(first["heroes"]).Count + 1, roster.Count);
        Assert.Equal(Ids(first["heroes"]), roster.Take(roster.Count - 1).ToList());
        Assert.Equal(roster, Ids((await player.SyncAsync(player.Version))["heroes"]));
    }

    [Fact]
    public async Task StartingRoster_HasNoEmptyOrContentIdName()
    {
        // F3-01: şablon satırından gelen başlangıç kahramanı (hero_0003) adını sınıf havuzundan alır.
        var player = await RegisterAsync();
        var heroes = (await player.SyncAsync(0))["heroes"]!.AsArray();
        Assert.All(heroes, h =>
        {
            var name = h!["name"]!.GetValue<string>();
            Assert.False(string.IsNullOrWhiteSpace(name));
            Assert.DoesNotMatch("^hero_[0-9]+", name);
        });
        Assert.Contains(heroes, h => h!["name"]!.GetValue<string>() == "Sarya");
    }

    private static List<Guid> Ids(JsonNode? list) => list!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()).ToList();
}
