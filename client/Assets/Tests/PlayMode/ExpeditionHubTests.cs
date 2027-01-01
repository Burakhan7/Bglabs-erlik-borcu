using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Client.Yard;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ErlikBorcu.Client.Tests
{
    /// <summary>
    /// F3-05: sefer ekranları sahnede, iki düzende. Sahte sunucu (sahte saatli) hub'ın eylemlerini alır: formdan başlat → tütsü →
    /// saat ilerler → topla → Crow'un "sen yokken" satırlı dönüş raporu. Rapor kapatılmadan sahne yeniden açılırsa yine gelir;
    /// kapatılınca gelmez.
    /// </summary>
    public class ExpeditionHubTests
    {
        private YardContent _content;

        private YardContent Content => _content ?? (_content = YardContent.From(CoreSmokeTest.LoadContent()));

        private static YardHub Hub => UnityEngine.Object.FindAnyObjectByType<YardHub>();

        /// <summary>Sunucu gibi davranan durum: tek kuyruk, sahte saat, eldeki iki tütsü. Kural yok; yalnızca yanıtın biçimi.</summary>
        private sealed class FakeServer
        {
            public FakeServer(YardContent content)
            {
                Content = content;
                State = YardDemo.State();
                State.Queues = new List<QueueView> { new QueueView { Index = 0, BudgetRemainingMinutes = 1440, IncenseClosed = Values.NoRunningExpedition } };
                State.Floors = new List<FloorView>();
                Reports = new ReturnReports(null, () => null);
            }

            public YardContent Content { get; }

            public SyncResponse State { get; }

            public ReturnReports Reports { get; }

            public List<YardActionKind> Sent { get; } = new List<YardActionKind>();

            public YardInput Input() => new YardInput
            {
                State = State, HasAccount = true, ServerNow = State.ServerTime, Content = Content, Reports = Reports,
            };

            public bool Apply(YardAction action)
            {
                Sent.Add(action.Kind);
                var queue = State.Queues[0];
                switch (action.Kind)
                {
                    case YardActionKind.Start:
                        var start = action.Start;
                        queue.Expedition = new ExpeditionView
                        {
                            Layer = start.Layer, Team = start.Team.ToList(), DurationMinutes = start.Minutes, Depth = 0, Loot = new List<LootView>(),
                        };
                        queue.IncenseClosed = null;
                        queue.IncenseMinutes = 120;
                        return true;
                    case YardActionKind.Incense:
                        queue.Expedition.MinutesElapsed += 120;
                        queue.BudgetRemainingMinutes -= 120;
                        State.Incense.Held--;
                        return true;
                    case YardActionKind.CollectOrdinary:
                        var before = Copy();
                        State.StateVersion++;
                        State.Collected = new CollectedView
                        {
                            Kind = Values.Ordinary, QueueIndex = 0, Embers = 1440,
                            Items = YardDemo.Report().Collected.Items,
                            Returned = queue.Expedition.Team.Select(h => new HeroReturnView { Hero = h, Status = Values.Wounded }).ToList(),
                        };
                        queue.Expedition = null;
                        queue.IncenseClosed = Values.NoRunningExpedition;
                        Reports.Add(ReturnReport.From(before, State, Guid.NewGuid()));
                        return true;
                    default:
                        return false;
                }
            }

            /// <summary>Sahte saat: sunucu zamanı ilerler, sefer o kadar yürür (bitti bilgisi sunucudan).</summary>
            public void Advance(TimeSpan span)
            {
                State.ServerTime += span;
                var e = State.Queues[0].Expedition;
                if (e != null)
                {
                    e.MinutesElapsed = Math.Min(e.DurationMinutes, e.MinutesElapsed + (int)span.TotalMinutes);
                    e.Finished = e.MinutesElapsed >= e.DurationMinutes;
                    e.Depth = e.MinutesElapsed * 10000 / e.DurationMinutes;
                }
            }

            private SyncResponse Copy() => ErlikJson.Deserialize<SyncResponse>(ErlikJson.Serialize(State));
        }

        private static IEnumerator Load(YardHub.Layout layout, FakeServer server)
        {
            yield return SceneManager.LoadSceneAsync("AncestralYard");
            yield return null;
            var hub = Hub;
            Assert.IsNotNull(hub, "sahnede YardHub yok");
            hub.UseSource(server.Input);
            hub.Intercept = server.Apply;
            hub.ForceLayout(layout);
            hub.Refresh();
            yield return null;
        }

        private static IEnumerator Click(YardHub hub, string name)
        {
            hub.Refresh();
            var button = hub.PanelButton(name);
            Assert.IsNotNull(button, name + " düğmesi yok: " + string.Join(" | ", hub.PanelTexts()));
            Assert.IsTrue(button.interactable, name + " kapalı: " + string.Join(" | ", hub.PanelTexts()));
            button.onClick.Invoke();
            yield return null;
            hub.Refresh();
            yield return null;
        }

        [UnityTest]
        public IEnumerator StartAdvanceReturn_ShowsTheReportOnce([Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout)
        {
            var server = new FakeServer(Content);
            yield return Load(layout, server);
            var hub = Hub;
            Assert.AreEqual(YardTab.Expedition, hub.Navigation.Tab);

            // Form: kahraman seçilmeden başlatılamaz, nedeni düz metin.
            Assert.IsFalse(hub.PanelButton("Start expedition").interactable);
            Assert.IsTrue(hub.PanelTexts().Contains(ExpeditionScreens.TeamEmpty));
            yield return Click(hub, "Pick Kaan");
            yield return Click(hub, "Pick Börü");
            yield return Click(hub, "Start expedition");
            CollectionAssert.AreEqual(new[] { YardActionKind.Start }, server.Sent);
            Assert.AreEqual(ExpeditionScreens.OrdinaryMinutes, server.State.Queues[0].Expedition.DurationMinutes);
            Assert.AreEqual(0, hub.Navigation.Draft.Team.Count, "başlayınca form boşalır");
            StringAssert.Contains("Kaan, Börü", hub.StripText);
            StringAssert.Contains("kalan ≈ 24 sa", hub.StripText);

            // Tütsü: not önce, sonra düğme; sunucu 120 dakika tamamlar.
            Assert.IsTrue(hub.PanelTexts().Contains("Seferin 120 dakikası anında tamamlanır."));
            yield return Click(hub, "Incense 0");
            StringAssert.Contains("kalan ≈ 22 sa", hub.StripText);

            // Sahte saat: sunucu zamanı ilerler, kalan süre sunucu saatiyle.
            server.Advance(TimeSpan.FromHours(10));
            hub.Refresh();
            StringAssert.Contains("kalan ≈ 12 sa", hub.StripText);
            server.Advance(TimeSpan.FromHours(12));
            yield return Click(hub, "Topla");

            Assert.IsTrue(hub.IsReportVisible, "dönüş raporu");
            Assert.AreEqual("Dönüş raporu", hub.PanelTitle);
            Assert.IsFalse(hub.CloseButton.gameObject.activeSelf, "rapor kendi düğmesiyle kapanır");
            Assert.IsFalse(hub.IsCrowVisible, "rapor açıkken avlunun balonu susar");
            var texts = hub.PanelTexts().ToList();
            Assert.IsTrue(texts.Any(t => t.StartsWith("Crow: «", StringComparison.Ordinal)), string.Join(" | ", texts));
            Assert.IsTrue(texts.Contains("Kor +1.440"));
            Assert.IsTrue(texts.Contains("Kaan yaralı döndü."));
            Assert.IsTrue(texts.Any(t => t.StartsWith("İz: ", StringComparison.Ordinal)));
            Assert.IsTrue(server.Reports.Unseen.CrowChosen);
            var crow = server.Reports.Unseen.Crow;

            // Rapor kapatılmadan uygulama kapanır: sahne yeniden açılınca yine gelir, aynı satırla.
            yield return Load(layout, server);
            hub = Hub;
            Assert.IsTrue(hub.IsReportVisible);
            Assert.IsTrue(hub.PanelTexts().Contains(YardModels.CrowText(crow)));

            yield return Click(hub, "Report close");
            Assert.IsFalse(hub.IsReportVisible);
            Assert.IsTrue(server.Reports.All.Single().Seen);
            yield return Load(layout, server);
            Assert.IsFalse(Hub.IsReportVisible, "görülen rapor bir daha kendiliğinden gelmez");

            // Defter'den yeniden açılır.
            Hub.TabButton(YardTab.Ledger).onClick.Invoke();
            yield return null;
            yield return Click(Hub, "Report " + server.Reports.All.Single().Id);
            Assert.IsTrue(Hub.IsReportVisible);
            Assert.IsNotNull(Hub.PanelButton("Report close"));
        }

        [UnityTest]
        public IEnumerator DeepForm_NeedsConsent_AndIncenseIsHiddenInAStoryMoment()
        {
            var server = new FakeServer(Content);
            yield return Load(YardHub.Layout.Portrait, server);
            var hub = Hub;

            yield return Click(hub, "Kind deep");
            Assert.IsTrue(hub.Navigation.Draft.RiskAsked, "Crow'un risk satırı soruldu");
            yield return Click(hub, "Pick Kaan");
            Assert.IsFalse(hub.PanelButton("Start expedition").interactable);
            Assert.IsTrue(hub.PanelTexts().Contains(ExpeditionScreens.TellingMissing));
            yield return Click(hub, "Tell truth");
            Assert.IsTrue(hub.PanelButton("Start expedition").interactable);

            // Hikâye anı: tütsü düğmesi yok.
            yield return Click(hub, "Kind ordinary");
            yield return Click(hub, "Start expedition");
            Assert.IsNotNull(hub.PanelButton("Incense 0"));
            server.State.Intro.StoryMoment = true;
            hub.Refresh();
            Assert.IsNull(hub.PanelButton("Incense 0"));
        }
    }
}
