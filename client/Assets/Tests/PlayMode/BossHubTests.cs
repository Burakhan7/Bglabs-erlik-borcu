using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Client.Yard;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ErlikBorcu.Client.Tests
{
    /// <summary>
    /// F3-08: Kat 1 sahnede, iki düzende. Kuyu'daki kapıdan takımla inilir; ilk oturum yüzleşmeyi açar (PC'de sahne satır satır,
    /// mobilde özet), sonra savaş: PC'de elle, mobilde otomatik izlenir. Kayıt sahte sunucuya gider; o da sunucu gibi Core'da
    /// yeniden oynatır. Uydurma kayıt reddedilir, ödül yok, yeniden denenir (yüzleşme tekrar açılmaz). Redescent'te karşılama.
    /// </summary>
    public class BossHubTests
    {
        private const string CanonFirstLine = "Sen de mi borcu ödemeye geldin? Ben de öyle başladım.";

        private static ContentPack _pack;

        private static ContentPack Pack => _pack ?? (_pack = CoreSmokeTest.LoadContent());

        private static YardHub Hub => UnityEngine.Object.FindAnyObjectByType<YardHub>();

        /// <summary>
        /// Sunucu gibi davranan durum: başlatmada oturum (örnek seed, örnek takım), ilk oturumda yüzleşme; gönderimde kaydı Core'da
        /// yeniden oynatıp karar verir (<see cref="YardDemo.BossVerdict"/>). <see cref="Tamper"/> yoldaki kaydı bozar (uydurma kayıt).
        /// </summary>
        private sealed class FakeServer
        {
            private readonly ulong _seed;
            private int _sessions;

            public FakeServer(YardContent content, ulong seed, ConfrontationView first)
            {
                _seed = seed;
                First = first;
                Content = content;
                State = YardDemo.BossInput(content).State;
                State.Confrontations = new List<ConfrontationView>();
            }

            public YardContent Content { get; }

            public SyncResponse State { get; }

            public ConfrontationView First { get; }

            public bool Tamper { get; set; }

            public List<BossPlay> Sent { get; } = new List<BossPlay>();

            public List<List<Guid>> Teams { get; } = new List<List<Guid>>();

            public YardInput Input() => new YardInput { State = State, HasAccount = true, ServerNow = State.ServerTime, Content = Content };

            public bool Apply(YardAction action)
            {
                switch (action.Kind)
                {
                    case YardActionKind.BossStart:
                        Teams.Add(action.BossTeam);
                        var confrontation = _sessions++ == 0 ? First : null;
                        var session = YardDemo.BossSession(Pack, confrontation, _seed + (ulong)(_sessions - 1));
                        session.Id = Guid.NewGuid();
                        if (confrontation != null)
                        {
                            confrontation.Session = session.Id;
                            State.Confrontations.Add(confrontation);
                        }

                        State.BossSession = session;
                        action.BossSession = session;
                        return true;
                    case YardActionKind.BossSubmit:
                        var play = action.BossPlay;
                        Sent.Add(play);
                        if (Tamper)
                        {
                            var log = play.Log.ToList();
                            var actor = log[0].Split(' ')[0];
                            log[0] = log[0].Contains(" Defend ") ? actor + " Attack boss" : actor + " Defend -";
                            play = new BossPlay(log, play.Outcome, play.Hash, play.Rounds);
                        }

                        var verdict = YardDemo.BossVerdict(Pack, State.BossSession, play);
                        State.BossSession = null;
                        if (verdict.Status == Values.Won)
                        {
                            State.Generation.Embers += verdict.Embers;
                            State.Floors[0].BossDefeated = true;
                        }

                        action.BossResult = verdict;
                        return true;
                    default:
                        return false;
                }
            }
        }

        private static IEnumerator Load(YardHub.Layout layout, FakeServer server, BossControl control)
        {
            yield return SceneManager.LoadSceneAsync("AncestralYard");
            yield return null;
            var hub = Hub;
            Assert.IsNotNull(hub, "sahnede YardHub yok");
            hub.UseSource(server.Input);
            hub.Intercept = server.Apply;
            hub.ForceLayout(layout);
            hub.ForceBossControl(control);
            hub.BossAutoDelay = 0.01f;
            hub.Navigation.Select(YardTab.Expedition);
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

        private static string Texts(YardHub hub) => string.Join(" | ", hub.PanelTexts());

        /// <summary>Kapıdan iner: Kuyu'daki satır, takım (önerilen), "in".</summary>
        private static IEnumerator Descend(YardHub hub)
        {
            yield return Click(hub, "Boss door");
            Assert.AreEqual(BossStep.Gate, hub.Model.Boss.Step);
            yield return Click(hub, "Boss start");
        }

        /// <summary>Sonuç gelene kadar bekler (otomatik savaş ya da gönderim).</summary>
        private static IEnumerator UntilResult(YardHub hub, int frames = 3000)
        {
            for (var i = 0; i < frames && hub.Navigation.Boss.Step != BossStep.Result; i++)
            {
                yield return null;
            }

            hub.Refresh();
            yield return null;
            Assert.AreEqual(BossStep.Result, hub.Navigation.Boss.Step, Texts(hub));
        }

        /// <summary>Elle savaş: her sırada, otomatik oyuncunun seçeceği girdinin düğmesine basılır (aynı girdiler).</summary>
        private static IEnumerator PlayByHand(YardHub hub)
        {
            for (var turn = 0; turn < 500 && hub.Navigation.Boss.Step == BossStep.Battle && !hub.Navigation.Boss.Battle.IsOver; turn++)
            {
                hub.Refresh();
                var wanted = AutoPlayer.Choose(hub.Navigation.Boss.Battle.State);
                var action = hub.Model.Boss.Battle.Actions.Single(a => a.Input.Equals(wanted));
                yield return Click(hub, "Battle " + action.Name);
            }
        }

        [UnityTest]
        public IEnumerator Pc_SceneThenManualBattle_BeatsGoldblack_TheServerVerifies(
            [Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout)
        {
            var content = YardContent.From(Pack);
            var seed = YardDemo.BossSeedFor(Pack, win: true);
            var server = new FakeServer(content, seed, YardDemo.Confrontation(Pack, greeting: false));
            yield return Load(layout, server, BossControl.Manual);
            var hub = Hub;
            StringAssert.Contains("Goldblack'in kapısı açık", Texts(hub));

            yield return Descend(hub);
            Assert.AreEqual(BossStep.Confrontation, hub.Model.Boss.Step);
            StringAssert.Contains(CanonFirstLine, Texts(hub));
            var lines = server.First.Lines.Count;
            for (var i = 1; i < lines; i++)
            {
                yield return Click(hub, "Confrontation next");
            }

            Assert.IsNull(hub.PanelButton("Confrontation next"));
            yield return Click(hub, "Confrontation fight");
            Assert.AreEqual(BossStep.Battle, hub.Model.Boss.Step);
            Assert.IsNotNull(hub.PanelButton("Battle Attack"), "PC'de eylem düğmeleri var");
            StringAssert.Contains("Boss savaşında tütsü yanmaz.", Texts(hub));

            yield return PlayByHand(hub);
            yield return UntilResult(hub);
            var expected = BossRunner.Play(Pack, YardDemo.BossSession(Pack, null, seed));
            Assert.AreEqual(expected.Log, server.Sent.Single().Log);
            Assert.AreEqual(expected.Hash, server.Sent.Single().Hash);
            Assert.AreEqual("Zafer", hub.Model.Boss.Result.Title);
            StringAssert.Contains("Kat 1 · Golden Pit temizlendi.", Texts(hub));
            StringAssert.Contains("Crow: «", Texts(hub));

            yield return Click(hub, "Boss done");
            Assert.IsNull(hub.Model.Boss);
            Assert.AreEqual("Kat 1 · Golden Pit", hub.Model.Top.Floor, "sonraki kat görünmez");
            StringAssert.Contains("Goldblack yenildi", Texts(hub));
            Assert.AreEqual(1, hub.Model.Well.BossDoor.Confrontations.Count, "yüzleşme yeniden okunur");
        }

        [UnityTest]
        public IEnumerator Mobile_SummaryThenAutoBattle_SameLogAsTheManualPath_NoButtons(
            [Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout)
        {
            var content = YardContent.From(Pack);
            var seed = YardDemo.BossSeedFor(Pack, win: true);
            var server = new FakeServer(content, seed, YardDemo.Confrontation(Pack, greeting: false));
            yield return Load(layout, server, BossControl.Auto);
            var hub = Hub;

            yield return Descend(hub);
            Assert.AreEqual(BossStep.Confrontation, hub.Model.Boss.Step);
            Assert.That(hub.Model.Boss.Confrontation.Lines.Count, Is.InRange(1, 2));
            StringAssert.Contains(CanonFirstLine, Texts(hub));
            Assert.IsNull(hub.PanelButton("Confrontation next"), "mobilde özet bir kerede");
            yield return Click(hub, "Confrontation fight");

            Assert.AreEqual(BossStep.Battle, hub.Model.Boss.Step);
            Assert.IsNull(hub.PanelButton("Battle Attack"), "mobilde eylem düğmesi yok");
            StringAssert.Contains(BossScreens.AutoNote, Texts(hub));
            yield return UntilResult(hub);

            var expected = BossRunner.Play(Pack, YardDemo.BossSession(Pack, null, seed));
            Assert.AreEqual(expected.Log, server.Sent.Single().Log);
            Assert.AreEqual(expected.Outcome, server.Sent.Single().Outcome);
            Assert.AreEqual(expected.Hash, server.Sent.Single().Hash);
            Assert.AreEqual("Zafer", hub.Model.Boss.Result.Title);
        }

        [UnityTest]
        public IEnumerator AForgedLog_IsRejected_NoReward_RetryGoesStraightToTheBattle(
            [Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout)
        {
            var content = YardContent.From(Pack);
            var server = new FakeServer(content, YardDemo.BossSeedFor(Pack, win: true), YardDemo.Confrontation(Pack, greeting: false)) { Tamper = true };
            yield return Load(layout, server, BossControl.Auto);
            var hub = Hub;
            var embers = server.State.Generation.Embers;

            yield return Descend(hub);
            yield return Click(hub, "Confrontation fight");
            yield return UntilResult(hub);
            Assert.AreEqual("Sunucu savaşı doğrulamadı", hub.Model.Boss.Result.Title);
            Assert.AreEqual(embers, server.State.Generation.Embers);
            Assert.IsFalse(server.State.Floors[0].BossDefeated);
            Assert.IsNull(hub.Model.Boss.Result.Embers);
            StringAssert.DoesNotContain("Crow: «", Texts(hub));

            server.Tamper = false;
            yield return Click(hub, "Boss retry");
            Assert.AreEqual(BossStep.Gate, hub.Model.Boss.Step);
            yield return Click(hub, "Boss start");
            Assert.AreEqual(BossStep.Battle, hub.Model.Boss.Step, "yüzleşme aynı inişte tekrar açılmaz");
            StringAssert.DoesNotContain(CanonFirstLine, Texts(hub));
        }

        [UnityTest]
        public IEnumerator Redescent_GreetsInsteadOfTheScene(
            [Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout,
            [Values(BossControl.Manual, BossControl.Auto)] BossControl control)
        {
            var content = YardContent.From(Pack);
            var greeting = YardDemo.Confrontation(Pack, greeting: true, descent: 1);
            var server = new FakeServer(content, YardDemo.BossSeed, greeting);
            yield return Load(layout, server, control);
            var hub = Hub;

            yield return Descend(hub);
            Assert.AreEqual(BossStep.Confrontation, hub.Model.Boss.Step);
            StringAssert.Contains("Yine mi sen?", Texts(hub));
            StringAssert.DoesNotContain(CanonFirstLine, Texts(hub));
            StringAssert.Contains("karşılama", Texts(hub));
            yield return Click(hub, "Confrontation fight");
            Assert.AreEqual(BossStep.Battle, hub.Model.Boss.Step);
        }

        [UnityTest]
        public IEnumerator LayoutChange_KeepsTheBattle()
        {
            var content = YardContent.From(Pack);
            var server = new FakeServer(content, YardDemo.BossSeed, null);
            yield return Load(YardHub.Layout.Portrait, server, BossControl.Manual);
            var hub = Hub;
            yield return Descend(hub);
            Assert.AreEqual(BossStep.Battle, hub.Model.Boss.Step);
            var battle = hub.Navigation.Boss.Battle;
            var wanted = AutoPlayer.Choose(battle.State);
            yield return Click(hub, "Battle " + hub.Model.Boss.Battle.Actions.Single(a => a.Input.Equals(wanted)).Name);
            var log = battle.Log.Count;

            hub.ForceLayout(YardHub.Layout.Landscape);
            hub.Refresh();
            yield return null;
            Assert.AreSame(battle, hub.Navigation.Boss.Battle);
            Assert.AreEqual(log, battle.Log.Count);
            Assert.AreEqual(BossStep.Battle, hub.Model.Boss.Step);
        }
    }
}
