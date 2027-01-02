using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ErlikBorcu.ClientNet.Tests
{
    /// <summary>
    /// F3-07: defter ekranı gerçek sunucuya karşı. Goldblack izli eritmeler sırayla onun anılarını yazar; sunucu yalnızca anının
    /// kimliğini verir, ekranın metni içerikten. Anılar bitince eritme yalnızca Paid satırı yazar. Her eritme bir Paid tiki.
    /// </summary>
    [Trait("Category", "Docker")]
    public sealed class LedgerScreenTests : ClientHarness
    {
        private readonly CancellationToken _ct = CancellationToken.None;

        private readonly YardContent _content = YardContent.From(Pack);

        private readonly YardNavigation _navigation = new YardNavigation();

        private YardModel Model() => YardModels.Build(YardInput.From(Game, _content, busy: false), _navigation);

        private Guid Account => Game.Auth.AccountId!.Value;

        [Fact]
        public async Task GoldblackMelts_OpenTheLordsMemoriesInOrder_ThenOnlyTickPaid()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            var goldblack = Pack.Layers[0].Boss.Glossary.Id;
            var memories = Pack.MemoriesOf(goldblack);
            var items = Goldblack(memories.Count + 1);
            var ids = new Guid[items.Length];
            for (var i = 0; i < items.Length; i++)
            {
                ids[i] = await GiveAsync(items[i]);
            }

            Ok(await Game.SyncAsync(null, _ct), "sync");
            Assert.Equal("Paid 0", Model().Top.Ledger);
            Assert.Empty(Model().Ledger.Pages);

            for (var i = 0; i < ids.Length; i++)
            {
                Ok(await Game.MeltAsync(ids[i], _ct), "erit " + (i + 1));
                Assert.Equal(i < memories.Count ? i + 1 : (int?)null, Game.State.Anvil.PageWritten);
            }

            var ledger = Model().Ledger;
            Assert.Equal(memories.Select(m => m.Id.Value), Game.State.Ledger.Pages.Select(p => p.Memory));
            Assert.Equal(memories.Count, ledger.Pages.Count);
            Assert.Equal(ids.Length, ledger.Paid.Count);
            Assert.All(ledger.Paid, r => Assert.StartsWith(LedgerScreens.Tick + " ", r.Text));
            Assert.Null(ledger.Paid.Last().Page);
            Assert.Equal("Paid " + ids.Length, Model().Top.Ledger);

            // Son sayfa açık; eritmenin sonucundan "Deftere geç" o sayfayı açar. Metin içerikten, sunucudan değil.
            Assert.Equal(memories.Last().Text, ledger.Open.Text);
            _navigation.OpenLedgerPage(1);
            Assert.Equal(YardPlace.Ledger, _navigation.OpenPlace);
            var first = Model().Ledger.Open;
            Assert.Equal(memories[0].Text, first.Text);
            Assert.Equal("1. kuşak", first.Meta);
        }

        /// <summary>Kat 1 ganimeti: hepsi Goldblack izli (üreticiden, sabit seed).</summary>
        private static ItemInstance[] Goldblack(int count)
        {
            var generator = new ItemGenerator(Pack);
            var rng = new XorShift128Plus(7);
            return Enumerable.Range(0, count).Select(_ => generator.Generate(Pack.Layers[0], rng)).ToArray();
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
    }
}
