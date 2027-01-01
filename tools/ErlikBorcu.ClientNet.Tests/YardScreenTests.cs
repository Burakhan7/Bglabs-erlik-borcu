using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Screens;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ErlikBorcu.ClientNet.Tests
{
    /// <summary>
    /// F3-02: Ancestral Yard'ın ekran modeli gerçek sunucu yanıtlarından kurulur (istemci katmanı → model; ekranda kural yok).
    /// Üst bar, kadro, kapı, Kuyu ve çevrimdışı hal; modelde Karalık alanı yok.
    /// </summary>
    [Trait("Category", "Docker")]
    public sealed class YardScreenTests : ClientHarness
    {
        private readonly CancellationToken _ct = CancellationToken.None;

        private readonly YardContent _content = YardContent.From(Pack);

        private readonly YardNavigation _navigation = new YardNavigation();

        private YardModel Model() => YardModels.Build(YardInput.From(Game, _content, busy: false), _navigation);

        [Fact]
        public async Task YardModel_ComesFromTheServer_AndItsButtonsDriveTheClient()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            var state = Game.State;
            var model = Model();

            Assert.True(model.HasState);
            Assert.True(model.Actions.Enabled, model.Actions.Reason);
            var first = Pack.Layers.OrderBy(l => l.Order).First();
            Assert.Equal("Kat " + first.Order + " · " + first.Name, model.Top.Floor);
            Assert.Equal("Kor " + YardModels.Group(state.Generation.Embers), model.Top.Embers);
            Assert.NotNull(model.Mirror.Tier);
            // Crow (F3-03): sunucunun bark_seed'i ve hitabıyla Core motoru satır seçer; ilk kuşak "Er" hitabındadır.
            Assert.Null(model.Crow);
            var crow = new CrowVoice(Pack).Observe(YardInput.From(Game, _content, busy: false));
            Assert.NotNull(crow);
            Assert.StartsWith("[PH] hub_enter · er · ", crow.Text);
            Assert.False(crow.Low);
            Assert.Equal(state.Heroes.Select(h => h.Name), model.Lodge.Roster.Select(r => r.Name));
            Assert.Empty(model.Graveyard.Stones);
            Assert.Empty(PrivacyGuard.Violations(JToken.FromObject(model)));

            // Kapı: bekleyen varsa adları sunucudan, kabul konakta yer varsa açık; kabul modeldeki kimlikle gider.
            Assert.Equal(state.Lodge.Door.Select(d => d.Name), model.Door.Waiting.Select(r => r.Name));
            Assert.Equal(state.Lodge.Door.Count > 0, model.Place(YardPlace.Door).HasWork);
            foreach (var row in model.Door.Waiting.ToList())
            {
                var current = Model().Door.Waiting.Single(r => r.Id == row.Id);
                var room = Game.State.Lodge.Roster < Game.State.Lodge.Slots;
                Assert.Equal(room, current.Accept.Enabled);
                Ok(room ? await Game.AcceptDoorAsync(current.Id, _ct) : await Game.DeclineDoorAsync(current.Id, _ct), "kapı");
            }

            model = Model();
            Assert.Empty(model.Door.Waiting);
            Assert.False(model.Place(YardPlace.Door).HasWork);
            Assert.Equal(Game.State.Heroes.Count, model.Lodge.Roster.Count);

            // Kuyu (F3-05): başlatma formu; takım kadrodan seçilir, sefer 24 saat.
            Assert.Equal(ExpeditionScreens.TeamEmpty, model.Well.StartForm.Start.Reason);
            Assert.Equal(first.Id.Value, model.Well.StartForm.Layers.Single(l => l.Selected).Id);
            Ok(await StartFromFormAsync(_content, _navigation), "sefer başlat");
            var team = Game.State.Queues[0].Expedition.Team.ToList();
            Assert.NotEmpty(team);

            model = Model();
            var queue = model.Well.Queues[0];
            Assert.True(queue.HasExpedition);
            Assert.Equal("Kalan ≈ 24 sa", queue.Remaining);
            Assert.False(queue.Collect.Enabled);
            StringAssert(model.Strip, first.Name);
            Assert.Equal(team.Count, model.Lodge.Roster.Count(r => r.Activity == "seferde"));
            Assert.All(model.Lodge.Roster.Where(r => team.Contains(r.Id)), r => Assert.Equal("seferde", r.Activity));

            // Kalan süre sunucu saatiyle azalır (yeni istek olmadan); bitti bilgisi sunucudan gelir.
            AdvanceBoth(TimeSpan.FromMinutes(30));
            Assert.Equal("Kalan ≈ 23 sa 30 dk", Model().Well.Queues[0].Remaining);
            AdvanceBoth(TimeSpan.FromHours(12));
            Ok(await Game.SyncAsync(null, _ct), "sync");
            AdvanceBoth(TimeSpan.FromHours(12));
            Ok(await Game.SyncAsync(null, _ct), "sync");
            model = Model();
            Assert.Equal("Bitti: dönüş bekliyor.", model.Well.Queues[0].Remaining);
            Assert.True(model.Well.Queues[0].Collect.Enabled);
            Assert.True(model.Place(YardPlace.Well).HasWork);

            // Çevrimdışı: son bilinen durum görünür, eylemler kapalı ve nedeni yazılı.
            Transport.Drop = _ => true;
            await Game.SyncAsync(null, _ct);
            Transport.Drop = null;
            model = Model();
            Assert.True(Game.Offline);
            Assert.False(model.Actions.Enabled);
            Assert.StartsWith("Çevrimdışı", model.Actions.Reason);
            Assert.False(model.Well.Queues[0].Collect.Enabled);
            Assert.True(model.Well.Queues[0].HasExpedition);

            Ok(await Game.SyncAsync(null, _ct), "yeniden çevrimiçi");
            Assert.True(Model().Actions.Enabled);
        }

        private static void StringAssert(string text, string expected) => Assert.Contains(expected, text);
    }
}
