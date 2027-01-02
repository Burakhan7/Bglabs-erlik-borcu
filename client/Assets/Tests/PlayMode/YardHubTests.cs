using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Client.Yard;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ErlikBorcu.Client.Tests
{
    /// <summary>F3-02: Ancestral Yard sahnesi iki düzende; yedi yer açılıp kapanır, yön değişince gezinme durumu korunur.</summary>
    public class YardHubTests
    {
        private static readonly Regex Sales = new Regex(@"satın|dükkan|dükkân|mağaza|paket|teklif|indirim|\bshop\b|\bstore\b|\boffer\b|purchase|\bbundle\b",
            RegexOptions.IgnoreCase);

        private YardContent _content;

        private YardContent Content => _content ?? (_content = YardContent.From(CoreSmokeTest.LoadContent()));

        private IEnumerator LoadHub(YardHub.Layout layout, bool online)
        {
            yield return SceneManager.LoadSceneAsync("AncestralYard");
            yield return null;
            var hub = Hub;
            Assert.IsNotNull(hub, "sahnede YardHub yok");
            hub.UseSource(() => YardDemo.Input(Content, online));
            hub.ForceLayout(layout);
            yield return null;
        }

        private static YardHub Hub => Object.FindAnyObjectByType<YardHub>();

        [UnityTest]
        public IEnumerator SevenPlaces_OpenAndClose([Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout)
        {
            yield return LoadHub(layout, online: true);
            var hub = Hub;

            Assert.AreEqual(layout, hub.CurrentLayout);
            Assert.AreEqual(YardTab.Expedition, hub.Navigation.Tab, "açılışta Sefer seçili");
            Assert.AreEqual("Kuyu", hub.PanelTitle);
            var scaler = hub.GetComponent<CanvasScaler>();
            Assert.AreEqual(layout == YardHub.Layout.Portrait ? new Vector2(360, 640) : new Vector2(640, 360), scaler.referenceResolution);

            foreach (var place in YardMap.Places)
            {
                hub.TabButton(YardTab.Yard).onClick.Invoke();
                yield return null;
                Assert.IsNull(hub.Navigation.OpenPlace);
                Assert.IsTrue(hub.IsYardVisible, "Kuyu sekmesi avlunun kendisi");
                Assert.AreEqual(layout == YardHub.Layout.Landscape, hub.IsPanelVisible);

                var art = hub.PlaceArt(place);
                Assert.IsTrue(art.Button.interactable);
                StringAssert.StartsWith(YardMap.TitleOf(place), art.Label);
                art.Button.onClick.Invoke();
                yield return null;

                Assert.AreEqual(place, hub.Navigation.OpenPlace);
                Assert.AreEqual(YardMap.TitleOf(place), hub.PanelTitle);
                Assert.IsTrue(hub.IsPanelVisible, place.ToString());
                Assert.AreEqual(layout == YardHub.Layout.Landscape, hub.IsYardVisible, "dikeyde panel avlunun yerini alır");
                AssertNothingForSale(hub);
                if (place == YardPlace.Mirror)
                {
                    AssertOnlyFace(hub, MirrorFaceTier.AnvilSoot);
                }

                hub.CloseButton.onClick.Invoke();
                yield return null;
                Assert.IsNull(hub.Navigation.OpenPlace);
                Assert.IsTrue(hub.IsYardVisible);
            }
        }

        [UnityTest]
        public IEnumerator Tabs_AreShortcuts([Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout)
        {
            yield return LoadHub(layout, online: true);
            var hub = Hub;

            foreach (var tab in new[] { YardTab.Gear, YardTab.Anvil, YardTab.Ledger, YardTab.Expedition })
            {
                hub.TabButton(tab).onClick.Invoke();
                yield return null;
                Assert.AreEqual(YardMap.PlaceOf(tab), hub.Navigation.OpenPlace);
                Assert.AreEqual(YardMap.TitleOf(YardMap.PlaceOf(tab).Value), hub.PanelTitle);
            }

            hub.TabButton(YardTab.Anvil).onClick.Invoke();
            yield return null;
            Assert.IsTrue(Texts(hub).Contains(AnvilScreens.PickHint));
            hub.TabButton(YardTab.Ledger).onClick.Invoke();
            yield return null;
            Assert.IsTrue(Texts(hub).Contains(LedgerScreens.PaidTitle));
        }

        [UnityTest]
        public IEnumerator OrientationChange_KeepsTheState()
        {
            yield return LoadHub(YardHub.Layout.Portrait, online: true);
            var hub = Hub;
            hub.TabButton(YardTab.Yard).onClick.Invoke();
            yield return null;
            hub.PlaceArt(YardPlace.Door).Button.onClick.Invoke();
            yield return null;
            hub.Navigation.SelectHero(YardDemo.Aybike);
            FindButton("Birinin yerine al", hub).onClick.Invoke();
            yield return null;
            Assert.IsTrue(Texts(hub).Contains("Kimin yerine?"));

            hub.ForceLayout(YardHub.Layout.Landscape);
            yield return null;

            Assert.AreEqual(YardHub.Layout.Landscape, hub.CurrentLayout);
            Assert.AreEqual(new Vector2(640, 360), hub.GetComponent<CanvasScaler>().referenceResolution);
            AssertDoorReplacing(hub);
            Assert.IsTrue(hub.IsYardVisible);

            hub.ForceLayout(YardHub.Layout.Portrait);
            yield return null;

            Assert.AreEqual(new Vector2(360, 640), hub.GetComponent<CanvasScaler>().referenceResolution);
            AssertDoorReplacing(hub);
            Assert.IsFalse(hub.IsYardVisible);

            hub.TabButton(YardTab.Gear).onClick.Invoke();
            yield return null;
            hub.ForceLayout(YardHub.Layout.Landscape);
            yield return null;
            Assert.AreEqual(YardPlace.Lodge, hub.Navigation.OpenPlace);
            Assert.AreEqual(YardDemo.Aybike, hub.Navigation.SelectedHero, "seçili kahraman da korunur");
            Assert.IsTrue(Texts(hub).Any(t => t.StartsWith("Silah: ")));
        }

        [UnityTest]
        public IEnumerator WithoutAnAccount_ActionsAreDisabledAndTheReasonShows()
        {
            yield return LoadHub(YardHub.Layout.Portrait, online: false);
            var hub = Hub;
            hub.TabButton(YardTab.Yard).onClick.Invoke();
            yield return null;
            hub.PlaceArt(YardPlace.Door).Button.onClick.Invoke();
            yield return null;

            Assert.IsFalse(FindButton("Kabul et", hub).interactable);
            Assert.IsFalse(FindButton("Geri çevir", hub).interactable);
            Assert.IsTrue(Texts(hub).Any(t => t.StartsWith("Hesap yok")));
            Assert.IsTrue(hub.PlaceArt(YardPlace.Door).Label.EndsWith(YardModels.WorkMark), "bekleyen var: adın yanında sade işaret");
        }

        // ---- Crow'un balonu (F3-03) ----

        [UnityTest]
        public IEnumerator CrowBalloon_IsHidden_WhenThereIsNoLine([Values(null, "", "efendim")] string address)
        {
            yield return LoadHub(YardHub.Layout.Portrait, online: true);
            var hub = Hub;
            Assert.IsTrue(hub.IsCrowVisible, "örnek durumda avluya girişte satır var");

            // Sunucu bark_seed vermediyse ya da hitap okunamıyorsa motor çağrılmaz: balon hiç görünmez.
            hub.UseSource(() =>
            {
                var input = YardDemo.Input(Content, online: true);
                if (address == null)
                {
                    input.State.BarkSeed = null;
                }
                else
                {
                    input.State.CrowAddress = address;
                }

                return input;
            });
            yield return null;

            Assert.IsFalse(hub.IsCrowVisible);
            Assert.IsNull(hub.Model.Crow);
            Assert.IsFalse(Texts(hub).Any(t => t.StartsWith("Crow", System.StringComparison.Ordinal)), "boş balon da yok");

            hub.ForceLayout(YardHub.Layout.Landscape);
            yield return null;
            Assert.IsFalse(hub.IsCrowVisible, "yön değişince de görünmez");
        }

        [UnityTest]
        public IEnumerator CrowBalloon_ShowsTheEnginesLine_AndTheLowToneIsDimmer()
        {
            yield return LoadHub(YardHub.Layout.Portrait, online: true);
            var hub = Hub;

            Assert.IsTrue(hub.IsCrowVisible);
            StringAssert.StartsWith("Crow: «[PH] hub_enter · master · ", hub.CrowText.text);
            var text = hub.CrowText.text;
            var size = hub.CrowText.fontSize;
            var color = hub.CrowText.color;

            hub.UseSource(() =>
            {
                var input = YardDemo.Input(Content, online: true);
                input.State.CrowAddress = "master_low_voice";
                return input;
            });
            yield return null;

            Assert.IsTrue(hub.IsCrowVisible);
            Assert.AreEqual(text, hub.CrowText.text, "alçak tonda metin aynı");
            Assert.Less(hub.CrowText.fontSize, size, "alçak ton küçük");
            Assert.Less(Brightness(hub.CrowText.color), Brightness(color), "alçak ton sönük");
            Assert.Less(Brightness(hub.CrowBalloon.color), Brightness(Palette.Steel));
        }

        // ---- Yardımcılar ----

        private static void AssertDoorReplacing(YardHub hub)
        {
            Assert.AreEqual(YardPlace.Door, hub.Navigation.OpenPlace);
            Assert.AreEqual(YardDemo.Visitor, hub.Navigation.ReplaceFor);
            Assert.AreEqual("Kapı", hub.PanelTitle);
            Assert.IsTrue(Texts(hub).Contains("Kimin yerine?"));
            Assert.IsFalse(FindButton("Kabul et", hub).interactable, "konak dolu");
            Assert.IsTrue(Texts(hub).Any(t => t.StartsWith("Konak dolu (4/4)")));
        }

        private static void AssertOnlyFace(YardHub hub, MirrorFaceTier shown)
        {
            foreach (MirrorFaceTier tier in System.Enum.GetValues(typeof(MirrorFaceTier)))
            {
                Assert.AreEqual(tier == shown, hub.Face(tier).gameObject.activeInHierarchy, tier.ToString());
            }
        }

        private static void AssertNothingForSale(YardHub hub)
        {
            foreach (var text in Texts(hub))
            {
                Assert.IsFalse(Sales.IsMatch(text), text);
            }
        }

        private static float Brightness(Color c) => c.r + c.g + c.b;

        private static string[] Texts(YardHub hub) =>
            hub.GetComponentsInChildren<Text>(false).Where(t => t.gameObject.activeInHierarchy).Select(t => t.text).ToArray();

        private static Button FindButton(string label, YardHub hub)
        {
            var button = hub.GetComponentsInChildren<Button>(false)
                .FirstOrDefault(b => b.gameObject.activeInHierarchy && LabelOf(b) == label);
            Assert.IsNotNull(button, "düğme yok: " + label);
            return button;
        }

        private static string LabelOf(Button button)
        {
            var text = button.GetComponentInChildren<Text>();
            return text != null ? text.text : null;
        }
    }
}
