using System.Net;
using System.Text.Json.Nodes;
using ErlikBorcu.Api.Tests.Auth;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Rules;
using ErlikBorcu.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErlikBorcu.Api.Tests.Sync;

/// <summary>
/// Ledger of Debt uçtan uca (F3-07): gerçek PostgreSQL, sahte saat. Her eritme Paid'e tikli bir satır yazar; izli eşya
/// atanın sıradaki anısını sayfa yapar (Core), anılar tükenince yalnızca satır. Sayfa yalnızca anının kimliğini taşır;
/// metin istemcinin içerik paketinde. Defter Succession'da korunur; iki cihaz aynı hesapla aynı defteri görür.
/// </summary>
[Trait("Category", "Docker")]
public sealed class LedgerApiTests : PostgresApiTest
{
    private const string Melt = "/inventory/melt";
    private const string Decide = "/expeditions/death-decision";

    private static GlossaryId Goldblack => Pack.Layers.Single(l => l.Order == 1).Boss.Glossary.Id;

    private static IReadOnlyList<string> GoldblackMemories => Pack.MemoriesOf(Goldblack).Select(m => m.Id.Value).ToList();

    /// <summary>Üreticiden koşula uyan ilk <paramref name="count"/> farklı eşya (sabit seed: her koşuda aynı).</summary>
    private static List<ItemInstance> Generate(Func<ItemInstance, bool> wanted, int count)
    {
        var generator = new ItemGenerator(Pack);
        var rng = new XorShift128Plus(7);
        var found = new List<ItemInstance>();
        for (var i = 0; i < 2_000_000 && found.Count < count; i++)
        {
            var item = generator.Generate(Pack.Layers[i % Pack.Layers.Count], rng);
            if (wanted(item) && found.All(f => f.Id != item.Id))
            {
                found.Add(item);
            }
        }

        Assert.Equal(count, found.Count);
        return found;
    }

    private static bool TracedTo(ItemInstance item, GlossaryId ancestor) =>
        item.Trace is { Kind: ItemTraceKind.Ancestor } trace && trace.Ancestor == ancestor;

    [Fact]
    public async Task TracedMelts_WriteTheAncestorsMemoriesInOrder_ThenOnlyPaid_AndEveryMeltTicksPaid()
    {
        Assert.Equal(3, GoldblackMemories.Count);
        var player = await StartedAsync();
        var traced = Generate(i => TracedTo(i, Goldblack), 4);
        // Kanon: her eşya bir iz taşır, kattan düşen eşya katın efendisinin izini. Kat 2'nin efendisinin anısı yok (Kat 1'de
        // yalnızca Goldblack): onun izli eşyası yalnızca Paid satırı yazar.
        var sage = Pack.Layers.Single(l => l.Order == 2).Boss.Glossary.Id;
        Assert.Empty(Pack.MemoriesOf(sage));
        var plain = Generate(i => TracedTo(i, sage), 1).Single();
        var ids = new List<Guid>();
        foreach (var item in traced.Append(plain))
        {
            ids.Add(await GiveAsync(player, item));
        }

        await player.SyncAsync(player.Version);
        var pagesWritten = new List<int?>();
        JsonObject last = null!;
        foreach (var id in ids)
        {
            last = await player.PostOkAsync(Melt, new { state_version = player.Version, request_id = Guid.NewGuid(), item_id = id });
            var anvil = last["anvil"]!;
            pagesWritten.Add(anvil["page_written"]?.GetValue<int>());
        }

        // Üç anı sırayla üç sayfa; dördüncü Goldblack izinde anılar tükendi, anısı olmayan atanın izi sayfa yazmaz.
        Assert.Equal(new int?[] { 1, 2, 3, null, null }, pagesWritten);
        var pages = last["ledger"]!["pages"]!.AsArray();
        Assert.Equal(GoldblackMemories, pages.Select(p => p!["memory"]!.GetValue<string>()));
        Assert.All(pages, p =>
        {
            Assert.Equal("ancestor_memory", p!["kind"]!.GetValue<string>());
            Assert.Equal(Goldblack.Value, p["ancestor"]!.GetValue<string>());
            Assert.Equal(1, p["generation"]!.GetValue<int>());
            Assert.Null(p["text"]);
        });
        Assert.Equal(new[] { 1, 2, 3 }, pages.Select(p => p!["number"]!.GetValue<int>()));

        var paid = last["ledger"]!["paid"]!.AsArray();
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, paid.Select(r => r!["number"]!.GetValue<int>()));
        Assert.All(paid, r => Assert.Equal("melt", r!["source"]!.GetValue<string>()));
        Assert.Equal(new int?[] { 1, 2, 3, null, null }, paid.Select(r => r!["page"]?.GetValue<int>()));
        Assert.Equal(traced.Append(plain).Select(i => i.Rarity.ToString().ToLowerInvariant()), paid.Select(r => r!["rarity"]!.GetValue<string>()));
        Assert.All(paid, r => Assert.NotNull(r!["slot"]));
        Assert.All(paid, r => Assert.Null(r!["hero"]));

        // Aynı hesap yeniden açtığında (sync) aynı defter; veritabanında metin yok, anı bir kez.
        var again = await player.SyncAsync(player.Version);
        Assert.Equal(last["ledger"]!.ToJsonString(), again["ledger"]!.ToJsonString());
        Assert.Equal(new[] { "3|3" }, await QueryAsync(
            $"SELECT count(*) || '|' || count(DISTINCT memory_id) FROM ledger_pages WHERE account_id = '{player.AccountId}'"));
    }

    [Fact]
    public async Task HeroMelt_TicksPaid_WithoutAPage_AndBurialWritesNothing()
    {
        var player = await StartedAsync();
        var melted = await AddFallenHeroAsync(player, "Düşen");
        var buried = await AddFallenHeroAsync(player, "Gömülen");
        await player.SyncAsync(player.Version);

        var body = await player.PostOkAsync(Decide, new { state_version = player.Version, request_id = Guid.NewGuid(), hero_id = buried, decision = "bury" });
        Assert.Empty(body["ledger"]!["paid"]!.AsArray());
        body = await player.PostOkAsync(Decide, new { state_version = player.Version, request_id = Guid.NewGuid(), hero_id = melted, decision = "melt" });

        var row = Assert.Single(body["ledger"]!["paid"]!.AsArray())!;
        Assert.Equal(("hero_melt", "Düşen", 1), (row["source"]!.GetValue<string>(), row["hero"]!.GetValue<string>(), row["generation"]!.GetValue<int>()));
        Assert.Null(row["page"]);
        Assert.Null(row["item"]);
        Assert.Empty(body["ledger"]!["pages"]!.AsArray());
    }

    [Fact]
    public async Task Succession_KeepsEveryPage_AndTheNextGenerationContinuesTheSameLedger()
    {
        var player = await StartedAsync();
        var traced = Generate(i => TracedTo(i, Goldblack), 2);
        var first = await GiveAsync(player, traced[0]);
        await player.SyncAsync(player.Version);
        await player.PostOkAsync(Melt, new { state_version = player.Version, request_id = Guid.NewGuid(), item_id = first });

        await SucceedAsync(player);
        var second = await GiveAsync(player, traced[1]);
        var after = await player.SyncAsync(player.Version);
        Assert.Equal(2, after["generation"]!["number"]!.GetValue<int>());
        var kept = Assert.Single(after["ledger"]!["pages"]!.AsArray())!;
        Assert.Equal((GoldblackMemories[0], 1), (kept["memory"]!.GetValue<string>(), kept["generation"]!.GetValue<int>()));
        Assert.Equal(1, Assert.Single(after["ledger"]!["paid"]!.AsArray())!["generation"]!.GetValue<int>());

        // Yeni kuşağın eritmesi aynı defterin sıradaki anısını yazar (anı kola aittir, kuşakla sıfırlanmaz).
        var melted = await player.PostOkAsync(Melt, new { state_version = player.Version, request_id = Guid.NewGuid(), item_id = second });
        Assert.Equal(2, melted["anvil"]!["page_written"]!.GetValue<int>());
        var pages = melted["ledger"]!["pages"]!.AsArray();
        Assert.Equal(new[] { (GoldblackMemories[0], 1), (GoldblackMemories[1], 2) },
            pages.Select(p => (p!["memory"]!.GetValue<string>(), p["generation"]!.GetValue<int>())));
        Assert.Equal(new[] { 1, 2 }, melted["ledger"]!["paid"]!.AsArray().Select(r => r!["generation"]!.GetValue<int>()));
    }

    [Fact]
    public async Task TwoDevices_WithTheSameAccount_SeeTheSamePages()
    {
        var secret = TestApi.NewInstallSecret();
        using var registered = await Client.PostJson("/auth/guest", new { install_secret = secret });
        var tokens = await registered.Read<TokenBody>();
        var phone = new Player(Client, tokens.AccountId, tokens.AccessToken, tokens.RefreshToken);
        await phone.SyncAsync(0);
        var item = await GiveAsync(phone, Generate(i => TracedTo(i, Goldblack), 1).Single());
        await phone.SyncAsync(phone.Version);
        var melted = await phone.PostOkAsync(Melt, new { state_version = phone.Version, request_id = Guid.NewGuid(), item_id = item });

        using var tablet = Api.CreateClient();
        using var login = await tablet.PostJson("/auth/login", new { account_id = tokens.AccountId, install_secret = secret });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var second = await login.Read<TokenBody>();
        Assert.NotEqual(tokens.AccessToken, second.AccessToken);
        var other = new Player(tablet, second.AccountId, second.AccessToken, second.RefreshToken);
        // İkinci cihaz sürümü bilmez: sunucu 409 ile güncel sürümü söyler, cihaz onunla eşitler.
        var stale = await other.PostOkAsync("/sync", new { state_version = 0, heir_name = Heir }, HttpStatusCode.Conflict);
        var seen = await other.SyncAsync(stale["state_version"]!.GetValue<long>());

        Assert.Equal(melted["ledger"]!.ToJsonString(), seen["ledger"]!.ToJsonString());
        Assert.Equal(GoldblackMemories[0], Assert.Single(seen["ledger"]!["pages"]!.AsArray())!["memory"]!.GetValue<string>());
    }

    [Fact]
    public async Task NoResponse_NamesOwed()
    {
        var player = await StartedAsync();
        var item = await GiveAsync(player, Generate(i => TracedTo(i, Goldblack), 1).Single());
        await player.SyncAsync(player.Version);
        var melted = await player.PostOkAsync(Melt, new { state_version = player.Version, request_id = Guid.NewGuid(), item_id = item });

        var text = melted.ToJsonString();
        Assert.DoesNotMatch(Privacy.PrivacyScan.ForbiddenOwed, text);
        Assert.DoesNotContain(Paths(melted), p => Privacy.PrivacyScan.ForbiddenName.IsMatch(p));
    }

    private async Task<Player> StartedAsync()
    {
        var player = await RegisterAsync();
        await player.SyncAsync(0);
        return player;
    }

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

    private async Task<Guid> AddFallenHeroAsync(Player player, string name)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErlikDbContext>();
        var generation = db.Generations.Single(g => g.AccountId == player.AccountId && g.EndedAt == null);
        var hero = new Domain.Game.Hero(Guid.NewGuid(), player.AccountId, generation.Id, "hero_0099", name, HeroClass.Wolf, isStory: false, Api.Time.GetUtcNow());
        HeroRules.Fall(hero, FirstLayerId);
        db.Heroes.Add(hero);
        await db.SaveChangesAsync();
        return hero.Id;
    }

    /// <summary>
    /// Kuşak Değişimi (testin kurulumu; uç F6'da): açık kuşak kapanır, ikinci kuşak açılır. Defter satırlarına dokunulmaz.
    /// </summary>
    private async Task SucceedAsync(Player player)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErlikDbContext>();
        var generation = await db.Generations.SingleAsync(g => g.AccountId == player.AccountId && g.EndedAt == null);
        var succession = LineageRules.Succeed(generation, Blackening.FirstGeneration(), Ending.Defiance, HeirLetter.TellTheTruth, "Ay Kız", null,
            Api.Time.GetUtcNow());
        db.Generations.Add(succession.Next.Generation);
        db.Set<Karalik>().Add(succession.Next.Karalik);
        db.GenerationStats.Add(succession.Next.Stats);
        await db.SaveChangesAsync();
    }
}
