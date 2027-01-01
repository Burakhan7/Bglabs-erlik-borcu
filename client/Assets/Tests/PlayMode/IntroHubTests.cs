using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Client.Yard;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ErlikBorcu.Client.Tests
{
    /// <summary>
    /// F3-04: giriş avlunun üstünde oynar (ayrı sahne değil). Sahte sunucu adımları yürütür; ekran yalnızca dokunur ve niyeti
    /// gönderir. İki düzende uçtan uca; hikâye anı kilidi giriş ve ilk dönüş boyunca tutar.
    /// </summary>
    public class IntroHubTests
    {
        private static readonly Regex Sales = new Regex(@"satın|dükkan|dükkân|mağaza|paket|teklif|indirim|\bshop\b|\bstore\b|\boffer\b|purchase|\bbundle\b",
            RegexOptions.IgnoreCase);

        private YardContent _content;

        private YardContent Content => _content ?? (_content = YardContent.From(CoreSmokeTest.LoadContent()));

        private static YardHub Hub => Object.FindAnyObjectByType<YardHub>();

        /// <summary>Sunucu yerine: adımı tutar, yalnızca o adımın niyetini kabul eder (yanlış niyet reddedilir, adım değişmez).</summary>
        private sealed class FakeServer
        {
            private readonly YardContent _content;

            public FakeServer(YardContent content, string step = IntroScript.StepDeath)
            {
                _content = content;
                Step = step;
            }

            public string Step { get; set; }

            public int? TutorialSeconds { get; set; }

            public bool StoryMoment { get; set; } = true;

            public List<string> Sent { get; } = new List<string>();

            public int Refused { get; private set; }

            public YardInput Input()
            {
                var input = IntroDemo.Input(_content, Step, online: true, tutorialSeconds: TutorialSeconds);
                input.State.Intro.StoryMoment = StoryMoment;
                return input;
            }

            public void Apply(IntroCommand command)
            {
                var sent = command.Kind == IntroCommandKind.Intent ? command.Intent : command.Kind.ToString();
                Sent.Add(sent);
                switch (Step + ":" + sent)
                {
                    case "death:witness_death":
                        Step = IntroScript.StepName;
                        break;
                    case "name:accept_name":
                        Step = IntroScript.StepFirstHero;
                        break;
                    case "first_hero:AcceptDoor":
                        Step = IntroScript.StepTutorial;
                        break;
                    case "tutorial_expedition:start_tutorial":
                        TutorialSeconds = 30;
                        break;
                    case "tutorial_expedition:collect_tutorial":
                        Step = IntroScript.StepFirstMelt;
                        TutorialSeconds = null;
                        break;
                    case "first_melt:Melt":
                        Step = IntroScript.StepDone;
                        break;
                    default:
                        Refused++;
                        break;
                }
            }
        }

        private IEnumerator Load(YardHub.Layout layout, FakeServer server)
        {
            yield return SceneManager.LoadSceneAsync("AncestralYard");
            yield return null;
            var hub = Hub;
            Assert.IsNotNull(hub, "sahnede YardHub yok");
            hub.UseSource(server.Input, intro: server.Apply);
            hub.ForceLayout(layout);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Intro_PlaysEndToEnd_OverTheYard([Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout)
        {
            var server = new FakeServer(Content);
            yield return Load(layout, server);
            var hub = Hub;

            var scenes = new[] { "I · Ölüm", "II · Ad", "III · İlk kahraman", "IV · Öğretici sefer", "V · İlk eritme" };
            foreach (var title in scenes)
            {
                Assert.IsTrue(hub.IsIntroVisible, title);
                StringAssert.StartsWith(title, hub.IntroTitle);
                Assert.IsTrue(hub.IsYardVisible, "avlu karanlığın altında, ayrı sahne değil (dikeyde de)");
                Assert.IsFalse(hub.IsCrowVisible, "avlunun balonu susar; Crow sahneden konuşur");
                Assert.AreEqual(hub.transform.childCount - 1, hub.IntroRoot.GetSiblingIndex(), "katman her şeyin üstünde");
                Assert.IsFalse(hub.Model.Actions.Enabled, "avlunun eylemleri kapalı");
                Assert.IsTrue(hub.Model.StoryMoment);
                AssertNothingForSale(hub);

                yield return TapToTheLastPage(hub);
                if (title.StartsWith("IV"))
                {
                    Assert.AreEqual("Kuyuya indir", Label(hub.IntroAction));
                    hub.IntroAction.onClick.Invoke();
                    yield return null;
                    hub.Refresh();
                    Assert.IsFalse(hub.IntroAction.interactable, "sefer sürüyor");
                    Assert.AreEqual("Kuyuda…", Label(hub.IntroAction));

                    server.TutorialSeconds = 60;
                    hub.Refresh();
                    yield return null;
                    Assert.AreEqual("Dönüşü karşıla", Label(hub.IntroAction));
                }

                Assert.IsTrue(hub.IntroAction.interactable, Label(hub.IntroAction));
                hub.IntroAction.onClick.Invoke();
                yield return null;
                hub.Refresh();
                yield return null;
            }

            Assert.AreEqual(IntroScript.StepDone, server.Step);
            Assert.AreEqual(new[] { "witness_death", "accept_name", "AcceptDoor", "start_tutorial", "collect_tutorial", "Melt" }, server.Sent);
            Assert.AreEqual(0, server.Refused);

            // Eritmeden sonra: defterin ilk sayfası, sonra Crow. Son düğme yalnızca katmanı kapatır.
            Assert.IsTrue(hub.IsIntroVisible);
            StringAssert.StartsWith("Örs bir an parlar", hub.IntroText);
            yield return TapToTheLastPage(hub);
            Assert.IsTrue(Texts(hub).Contains("Crow: «Gördün mü? Bir satır daha ödendi.»"));
            Assert.AreEqual(IntroScript.CloseAction, Label(hub.IntroAction));
            hub.IntroAction.onClick.Invoke();
            yield return null;

            Assert.IsFalse(hub.IsIntroVisible);
            Assert.AreEqual(6, server.Sent.Count, "kapatmak sunucuya gitmez");
            Assert.AreEqual(layout == YardHub.Layout.Landscape, hub.IsYardVisible, "avlu olağan düzenine döner");
            Assert.IsTrue(hub.Model.Actions.Enabled, "avlu açıldı");
            Assert.IsTrue(hub.Model.StoryMoment, "ilk dönüş hâlâ hikâye anı");
            AssertNothingForSale(hub);
        }

        [UnityTest]
        public IEnumerator Tapping_TurnsThePage_WithAShortTransition()
        {
            yield return Load(YardHub.Layout.Portrait, new FakeServer(Content));
            var hub = Hub;
            yield return new WaitForSecondsRealtime(YardHub.IntroFadeSeconds + 0.1f);
            Assert.AreEqual(1f, hub.IntroAlpha);
            Assert.IsFalse(hub.IntroAction.gameObject.activeInHierarchy, "ilk sayfada düğme yok");

            hub.IntroTapArea.onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, hub.IntroFlow.Page);
            StringAssert.StartsWith("Er'in babası Silent Erlik", hub.IntroText);
            Assert.Less(hub.IntroAlpha, 1f, "geçiş sürüyor");
            yield return new WaitForSecondsRealtime(YardHub.IntroFadeSeconds + 0.1f);
            Assert.AreEqual(1f, hub.IntroAlpha);
        }

        [UnityTest]
        public IEnumerator OrientationChange_KeepsThePage()
        {
            yield return Load(YardHub.Layout.Portrait, new FakeServer(Content, IntroScript.StepName));
            var hub = Hub;
            hub.IntroTapArea.onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, hub.IntroFlow.Page);
            Assert.IsTrue(Texts(hub).Any(t => t.Contains("√")), "Paid sütunu");

            hub.ForceLayout(YardHub.Layout.Landscape);
            yield return null;
            Assert.AreEqual(1, hub.IntroFlow.Page);
            StringAssert.StartsWith("Defteri açar", hub.IntroText);
            Assert.IsTrue(hub.IsIntroVisible);

            hub.ForceLayout(YardHub.Layout.Portrait);
            yield return null;
            Assert.AreEqual(1, hub.IntroFlow.Page);
        }

        [UnityTest]
        public IEnumerator StoryMomentLock_HoldsInBothLayouts_UntilTheServerLiftsIt([Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout)
        {
            var server = new FakeServer(Content, IntroScript.StepFirstHero);
            yield return Load(layout, server);
            var hub = Hub;
            Assert.IsTrue(hub.Model.StoryMoment, "girişte");
            AssertNothingForSale(hub);

            server.Step = IntroScript.StepDone;
            hub.Refresh();
            yield return null;
            Assert.IsFalse(hub.IsIntroVisible, "eritmeyi bu oturumda görmedi: katman yok");
            Assert.IsTrue(hub.Model.StoryMoment, "girişi izleyen ilk dönüş");
            foreach (var tab in YardMap.Tabs)
            {
                hub.TabButton(tab).onClick.Invoke();
                yield return null;
                AssertNothingForSale(hub);
            }

            server.StoryMoment = false;
            hub.Refresh();
            yield return null;
            Assert.IsFalse(hub.Model.StoryMoment, "sunucu kaldırınca kilit açılır");
            Assert.IsTrue(StoryMomentLock.Allows(server.Input().State));
        }

        // ---- Yardımcılar ----

        private static IEnumerator TapToTheLastPage(YardHub hub)
        {
            for (var i = 0; i < 10 && !hub.IntroAction.gameObject.activeInHierarchy; i++)
            {
                hub.IntroTapArea.onClick.Invoke();
                yield return null;
            }

            Assert.IsTrue(hub.IntroAction.gameObject.activeInHierarchy, "son sayfada sahnenin düğmesi");
        }

        private static void AssertNothingForSale(YardHub hub)
        {
            foreach (var text in Texts(hub))
            {
                Assert.IsFalse(Sales.IsMatch(text), text);
            }
        }

        private static string[] Texts(YardHub hub) =>
            hub.GetComponentsInChildren<Text>(false).Where(t => t.gameObject.activeInHierarchy).Select(t => t.text).ToArray();

        private static string Label(Button button) => button.GetComponentInChildren<Text>(true).text;
    }
}
