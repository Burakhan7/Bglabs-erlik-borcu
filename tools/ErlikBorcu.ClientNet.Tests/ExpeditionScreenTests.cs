using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ErlikBorcu.ClientNet.Tests
{
    /// <summary>
    /// F3-05: sefer ekranları gerçek sunucuya karşı. Sıradan sefer formdan 24 saatle başlar, kalan süre sunucu saatiyle azalır,
    /// Yol Tütsüsü "yalnızca X dakika" der ve sunucunun tamamladığı kadar ilerletir; dönüş raporu bir kez gelir. Derin sefer
    /// onayla başlar, tütsü orada kapalıdır, rapor kapatılmadan uygulama kapanırsa yeniden açılışta yine gelir. Bütçe bitince
    /// başlatma reddedilir (ekran önceden söyler, sunucu da reddeder).
    /// </summary>
    [Trait("Category", "Docker")]
    public sealed class ExpeditionScreenTests : ClientHarness
    {
        private readonly CancellationToken _ct = CancellationToken.None;

        private readonly YardContent _content = YardContent.From(Pack);

        private readonly YardNavigation _navigation = new YardNavigation();

        private YardModel Model() => YardModels.Build(YardInput.From(Game, _content, busy: false), _navigation);

        private Guid Account => Game.Auth.AccountId!.Value;

        [Fact]
        public async Task Ordinary_FormStartsTwentyFourHours_IncenseCompletes_ReportComesOnce()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            Ok(await StartFromFormAsync(_content, _navigation, heroes: 2), "sefer başlat");
            Assert.Equal(1440, Game.State.Queues[0].Expedition.DurationMinutes);
            Assert.Contains("boss kapısına %", Model().Strip);
            Assert.Contains("kalan ≈ 24 sa", Model().Strip);

            // Eldeki tütsü yokken düğme yok; SQL ile bir tütsü (satın alma yok).
            Assert.Null(Model().Well.Queues[0].Incense);
            await ExecuteAsync(ConnectionString, $"UPDATE account_resources SET incense_balance = 1 WHERE account_id = '{Account}'");
            AdvanceBoth(TimeSpan.FromHours(12));
            Ok(await Game.SyncAsync(null, _ct), "sync");
            var incense = Model().Well.Queues[0].Incense;
            Assert.Equal("Seferin 120 dakikası anında tamamlanır.", incense.Note);
            Assert.True(incense.Use.Enabled, incense.Use.Reason);
            var left = Model().Well.Queues[0].Remaining;
            Ok(await Game.UseIncenseAsync(0, _ct), "tütsü");
            Assert.Equal(120, Game.State.IncenseUsed.Minutes);
            Assert.Equal(Values.Completed, Game.State.IncenseUsed.Status);
            Assert.Null(Model().Well.Queues[0].Incense);
            Assert.Equal("Kalan ≈ 12 sa", left);
            Assert.Equal("Kalan ≈ 10 sa", Model().Well.Queues[0].Remaining);

            AdvanceBoth(TimeSpan.FromHours(10).Add(TimeSpan.FromMinutes(1)));
            Ok(await Game.SyncAsync(null, _ct), "sync");
            Assert.True(Model().Well.Queues[0].Collect.Enabled);
            Ok(await Game.CollectOrdinaryAsync(0, _ct), "dönüş");

            var report = Model().Report;
            Assert.NotNull(report);
            Assert.True(report.Fresh);
            Assert.StartsWith("Sefer dönüşü · Kat 1", report.Title);
            Assert.Equal("Kor +" + YardModels.Group(Game.State.Collected.Embers), report.Embers);
            Assert.Equal(Game.State.Collected.Items.Count, report.Loot.Count);
            Assert.All(report.Loot, card => Assert.StartsWith("İz", card.Trace));
            Assert.Null(Model().Crow);
            Assert.Empty(PrivacyGuard.Violations(JToken.FromObject(Model())));

            Game.Reports.MarkSeen(report.Id);
            Assert.Null(Model().Report);
            Assert.Single(Model().Reports);

            // Uygulama yeniden açılır: görülen rapor kendiliğinden gelmez, listede kalır.
            Build(Secrets);
            Assert.True(Game.LoadCache());
            Ok(await Game.SyncAsync(null, _ct), "yeniden açılış");
            Assert.Null(Model().Report);
            Assert.Single(Model().Reports);
        }

        [Fact]
        public async Task Deep_NeedsConsent_IncenseIsClosed_UnseenReportReturnsOnRelaunch()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            _navigation.SelectKind(StartKind.Deep);
            _navigation.ToggleHero(Game.State.Heroes[0].Id);
            Assert.Equal(ExpeditionScreens.TellingMissing, Model().Well.StartForm.Start.Reason);
            Ok(await StartFromFormAsync(_content, _navigation, StartKind.Deep, heroes: 1), "derin sefer");
            Assert.Equal(Values.DeepExpedition, Game.State.Deep.IncenseClosed);

            await ExecuteAsync(ConnectionString, $"UPDATE account_resources SET incense_balance = 1 WHERE account_id = '{Account}'");
            Ok(await Game.SyncAsync(null, _ct), "sync");
            var incense = Model().Well.Deep.Incense;
            Assert.False(incense.Use.Enabled);
            Assert.Equal("Derin seferde tütsü yanmaz.", incense.Use.Reason);
            Assert.Equal(ExpeditionScreens.DeepBusy, Model().Well.StartForm.Start.Reason);

            AdvanceBoth(TimeSpan.FromMinutes(121));
            Ok(await Game.SyncAsync(null, _ct), "sync");
            Ok(await Game.CollectDeepAsync(_ct), "derin dönüş");
            var report = Model().Report;
            Assert.StartsWith("Derin sefer dönüşü", report.Title);
            if (Game.State.Collected.Fallen is Guid fallen)
            {
                Assert.Equal(fallen, report.Death.Hero);
                _navigation.SelectKind(StartKind.Deep);
                Assert.Equal(ExpeditionScreens.DeathPending, Model().Well.StartForm.Start.Reason);
            }
            else
            {
                Assert.Null(report.Death);
            }

            // Rapor kapatılmadan uygulama kapanır: yeniden açılışta yine gelir.
            Build(Secrets);
            Assert.True(Game.LoadCache());
            Ok(await Game.SyncAsync(null, _ct), "yeniden açılış");
            Assert.Equal(report.Id, Model().Report.Id);
        }

        [Fact]
        public async Task BudgetSpent_TheFormSaysSo_AndTheServerRejects()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            await ExecuteAsync(ConnectionString, $"UPDATE daily_budgets SET used_minutes = 1440 WHERE account_id = '{Account}'");
            Ok(await Game.SyncAsync(null, _ct), "sync");

            var hero = Game.State.Heroes[0].Id;
            _navigation.ToggleHero(hero);
            var form = Model().Well.StartForm;
            Assert.False(form.Start.Enabled);
            Assert.Equal(ExpeditionScreens.BudgetSpent, form.Start.Reason);
            Assert.StartsWith("Bugün kalan yol: 0 / 1.440 dk", form.Budget);

            var rejected = await Game.StartOrdinaryAsync(0, new[] { hero }, form.Layers.Single(l => l.Selected).Id, ExpeditionScreens.OrdinaryMinutes, _ct);
            Assert.Equal(409, rejected.Status);
            Assert.Equal(Values.BudgetExhausted, rejected.ErrorCode);
        }
    }
}
