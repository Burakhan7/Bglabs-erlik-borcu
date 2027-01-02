using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Core.Anvil;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Ledger;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ErlikBorcu.ClientNet.Tests
{
    /// <summary>
    /// F3-06: örs ekranı gerçek sunucuya karşı. Fiyatlar sunucudan (Core'un değerleri), reroll sonucu sunucu seed'inden: her dokunuş
    /// yeni istek kimliğidir ve uygulamayı kapatıp açmak sonucu değiştirmez. Art arda reroll'da Crow'un tonu 9/10/20/21 sınırlarında
    /// değişir; 21. reroll'dan sonra da yanıtta sayaç ya da Karalık alanı yoktur. Eritme koru ekranın söylediği kadardır.
    /// </summary>
    [Trait("Category", "Docker")]
    public sealed class AnvilScreenTests : ClientHarness
    {
        private static readonly Regex Hidden = new Regex("kara|black|dark|reroll_count|instance|seed", RegexOptions.IgnoreCase);

        private readonly CancellationToken _ct = CancellationToken.None;

        private readonly YardContent _content = YardContent.From(Pack);

        private readonly YardNavigation _navigation = new YardNavigation();

        private YardModel Model() => YardModels.Build(YardInput.From(Game, _content, busy: false), _navigation);

        private Guid Account => Game.Auth.AccountId!.Value;

        [Fact]
        public async Task Reroll_IsTheSameAfterRestart_AndEveryTapIsANewRequest()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            var core = Rare();
            var id = await GiveAsync(core);
            await RichAsync();
            Ok(await Game.SyncAsync(null, _ct), "sync");

            _navigation.SelectAnvilItem(id);
            var anvil = Model().Anvil;
            var blackAnvil = new BlackAnvil(Pack);
            Assert.Equal("Erit · +" + YardModels.Group(blackAnvil.MeltValue(core)) + " kor", anvil.Melt.Label);
            Assert.Equal("Döv · " + YardModels.Group(blackAnvil.RerollCost(core)) + " kor", anvil.Reroll.Label);
            Assert.True(anvil.Reroll.Enabled, anvil.Reroll.Reason);

            Ok(await Game.RerollAsync(id, _ct), "reroll 1");
            Ok(await Game.RerollAsync(id, _ct), "reroll 2");
            var requests = Transport.Calls.Where(c => c.Path == "/inventory/reroll").Select(c => (string)JObject.Parse(c.Body)["request_id"]).ToList();
            Assert.Equal(2, requests.Distinct().Count());
            var after = Affixes(Game.State.Inventory.Single(i => i.Id == id));
            Assert.Equal(Affixes(Game.State.Anvil.Result), after);

            // Uygulama kapanıp açılır: sonuç aynı, yeni bir reroll olmadı.
            Build(Secrets);
            Assert.True(Game.LoadCache());
            Ok(await Game.SyncAsync(null, _ct), "yeniden açılış");
            Assert.Equal(after, Affixes(Game.State.Inventory.Single(i => i.Id == id)));
            Assert.Equal(new[] { "2" }, await QueryAsync($"SELECT reroll_count FROM items WHERE id = '{id}'"));

            // Yanıt kaybolursa istemci aynı istek kimliğiyle yeniden gönderir: sunucu ikinci kez dövmez.
            Transport.LoseResponse = call => call.Path == "/inventory/reroll";
            var lost = await Game.RerollAsync(id, _ct);
            Assert.False(lost.Ok);
            Transport.LoseResponse = null;
            Ok(await Game.RetryPendingAsync(_ct), "yeniden gönder");
            Assert.Equal(new[] { "3" }, await QueryAsync($"SELECT reroll_count FROM items WHERE id = '{id}'"));
            var ids = Transport.Calls.Where(c => c.Path == "/inventory/reroll").Select(c => (string)JObject.Parse(c.Body)["request_id"]).ToList();
            Assert.Equal(ids[^2], ids[^1]);
        }

        [Fact]
        public async Task TwentyFiveRerolls_ToneFollowsTheThresholds_AndNothingHiddenComesBack()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            var id = await GiveAsync(Rare());
            await RichAsync();
            Ok(await Game.SyncAsync(null, _ct), "sync");

            var tones = new List<string>();
            for (var n = 1; n <= 25; n++)
            {
                var response = await Game.RerollAsync(id, _ct);
                Ok(response, "reroll " + n);
                tones.Add(Game.State.Anvil.CrowTone);
                var body = JToken.Parse(response.Body);
                Assert.Empty(PrivacyGuard.Violations(body));
                Assert.DoesNotContain(Paths(body), p => Hidden.IsMatch(p) && p != "bark_seed");
            }

            Assert.All(tones.Take(9), t => Assert.Equal("mocking", t));
            Assert.All(tones.Skip(9).Take(11), t => Assert.Equal("waning", t));
            Assert.All(tones.Skip(20), t => Assert.Equal("uneasy", t));

            // Ekran: Crow'un satırı yalnızca bandı görür; sayaç hiçbir metinde yok.
            var voice = new CrowVoice(Pack);
            var line = voice.SpeakReroll(Game.State.Anvil.CrowTone, YardInput.From(Game, _content, busy: false));
            Assert.EndsWith("tedirginlik", line.Text);
            _navigation.ShowReroll(new RerollShown { Item = id, After = Game.State.Anvil.Result, Spent = Game.State.Anvil.EmbersSpent, Crow = line });
            var texts = JToken.FromObject(Model()).SelectTokens("$..*").OfType<JValue>().Where(v => v.Type == JTokenType.String).Select(v => (string)v);
            Assert.DoesNotContain(texts, t => Regex.IsMatch(t, @"(?i)karal|blackening|sayaç|\b25\b"));
            Assert.Empty(PrivacyGuard.Violations(JToken.FromObject(Model())));
        }

        [Fact]
        public async Task Melt_GivesWhatTheScreenSaid_AndReportsThePageItWrote()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            var core = Rare();
            var id = await GiveAsync(core);
            Ok(await Game.SyncAsync(null, _ct), "sync");
            _navigation.SelectAnvilItem(id);
            var promised = Game.State.Inventory.Single(i => i.Id == id).MeltEmbers;
            var embers = Game.State.Generation.Embers;
            Assert.Equal("Erit · +" + YardModels.Group(promised) + " kor", Model().Anvil.Melt.Label);

            Ok(await Game.MeltAsync(id, _ct), "erit");

            Assert.Equal(promised, Game.State.Anvil.EmbersGained);
            Assert.Equal(embers + promised, Game.State.Generation.Embers);
            // Sayfa, eşyanın izindeki atanın sıradaki anısı varsa (F3-07; kuralı Core tutar).
            var memory = LedgerMemories.OnMelt(Pack, core, Array.Empty<MemoryId>());
            Assert.Equal(memory == null ? (int?)null : 1, Game.State.Anvil.PageWritten);
            Assert.Equal(memory?.Id.Value, Game.State.Ledger.Pages.SingleOrDefault()?.Memory);
            Assert.Equal(Game.State.Anvil.PageWritten, Game.State.Ledger.Paid.Single().Page);
            Assert.Null(Game.State.Anvil.CrowTone);
            Assert.DoesNotContain(Game.State.Inventory, i => i.Id == id);
            Assert.Null(Model().Anvil.Selected);
        }

        // ---- Kurulum ----

        /// <summary>Üreticiden Rare silah; sabit seed, her çağrıda aynı eşya.</summary>
        private static ItemInstance Rare()
        {
            var generator = new ItemGenerator(Pack);
            var rng = new XorShift128Plus(1);
            for (var i = 0; i < 300_000; i++)
            {
                var item = generator.Generate(Pack.Layers[i % Pack.Layers.Count], rng);
                if (item.Rarity == Rarity.Rare && item.Slot == ItemSlot.Weapon && !item.IsSetPiece)
                {
                    return item;
                }
            }

            throw new InvalidOperationException("Eşya bulunamadı.");
        }

        /// <summary>Eşyayı açık kuşağın envanterine koyar (testin kurulumu; oyunda ganimetten gelir).</summary>
        private async Task<Guid> GiveAsync(ItemInstance item)
        {
            await using var scope = Api.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ErlikDbContext>();
            var generation = db.Generations.Single(g => g.AccountId == Account && g.EndedAt == null);
            var stored = new InventoryItem(Guid.NewGuid(), Account, generation.Id, item, Api.Time.GetUtcNow());
            db.Items.Add(stored);
            await db.SaveChangesAsync();
            return stored.Id;
        }

        /// <summary>Kuşağa kor yazar (testin kurulumu; satın alma yok).</summary>
        private Task RichAsync() =>
            ExecuteAsync(ConnectionString, $"UPDATE generations SET embers = 100000 WHERE account_id = '{Account}' AND ended_at IS NULL");

        /// <summary>Yanıttaki alan yolları (diziler []), Api testlerindeki gibi.</summary>
        private static IEnumerable<string> Paths(JToken token, string prefix = "") => token switch
        {
            JObject o => o.Properties().SelectMany(p => new[] { prefix + p.Name }.Concat(Paths(p.Value, prefix + p.Name + "."))),
            JArray a => a.SelectMany(x => Paths(x, prefix.TrimEnd('.') + "[].")),
            _ => Enumerable.Empty<string>(),
        };

        private static string Affixes(ItemView item) => string.Join(",", item.Affixes.Select(a => a.Affix + "=" + a.Value));
    }
}
