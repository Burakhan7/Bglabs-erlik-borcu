using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Core.Content;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace ErlikBorcu.Client.Tests.Screens
{
    /// <summary>
    /// F3-04: giriş katmanının ekran modeli. Metinler kanondan birebir; sahne sunucunun adımından; son sayfada yalnızca o adımın
    /// niyeti; geri alma yok. Hikâye anı kilidi girişte ve ilk dönüşte tutar.
    /// </summary>
    public class IntroTests
    {
        // Kurgu İncili, Night of Inheritance (görevin metni, birebir).
        private const string CanonDeath = "Gece yarısı, Ancestral Yard; tek ışık örsün kızıllığı. Er'in babası Silent Erlik örsün başında, " +
            "çekici elinde ölü. Örsün üstünde yarım kalmış bir darbe izi. Geriye Black Anvil, Ledger of Debt ve bir mektup kalır: " +
            "\"Borcu öde. Benim yapamadığımı yap.\"";

        private const string CanonName = "Black Crow kuyunun ağzına konar ve ilk kez konuşur, Er'e yeni adını verir: Erlik. Defteri açar ve " +
            "yalnızca \"Paid\" sütununu gösterir; sütun uzundur, her satırın yanında bir tik vardır. Sonra hemen \"Er\" demeye döner: " +
            "\"Adın artık Erlik. Ama ben sana bir süre daha Er diyeceğim. Unvan giyilir; daha omzuna oturmadı.\"";

        private const string CanonFirstHero = "Kapı çalınır. Hikâyeli kahramanlardan biri dileğiyle gelir. Öğretici sefer: kahraman kuyudan " +
            "iner, ilk kormosu yener ve bir eşyayla döner.";

        private const string CanonFirstMelt = "Eşya Black Anvil'de eritilir. Örs bir an parlar ve defterin ilk sayfası kendiliğinden yazılır: " +
            "Goldblack'in bir anısı. Crow: \"Gördün mü? Bir satır daha ödendi.\"";

        private static readonly Regex Sales = new Regex(@"satın|dükkan|dükkân|mağaza|paket|teklif|indirim|\bshop\b|\bstore\b|\boffer\b|purchase|\bbundle\b",
            RegexOptions.IgnoreCase);

        private static readonly Regex Forbidden = new Regex("kara|black|dark", RegexOptions.IgnoreCase);

        private static ContentPack _pack;

        private static ContentPack Pack => _pack ?? (_pack = ContentPack.Load(File.ReadAllText(
            Path.Combine(YardModelsTests.ClientRoot(), "Assets", "Resources", "Content", "content.json"))));

        private static YardContent Content => YardModelsTests.Content;

        private static IntroScript Script => IntroScript.For(IntroScript.FirstGeneration);

        private static IntroFlow Flow() => Flow(new CrowVoice(Pack));

        private static IntroFlow Flow(CrowVoice voice) => new IntroFlow(voice.Speak);

        private static YardModel Build(YardInput input, IntroFlow flow) => YardModels.Build(input, new YardNavigation(), flow);

        private static YardInput Step(string step, bool online = true, int? tutorialSeconds = null) =>
            IntroDemo.Input(Content, step, online, tutorialSeconds);

        private static string Narration(IEnumerable<IntroPage> pages) =>
            string.Join(" ", pages.Select(p => p.Text).Where(t => t.Length > 0));

        private static string Said(string trigger, string step) =>
            new CrowVoice(Pack).Speak(trigger, Step(step)).Text.Replace("\n", " ");

        // ---- Kanon ----

        [Test]
        public void Narration_IsTheCanonWordForWord()
        {
            Assert.AreEqual(CanonDeath, Narration(Script.SceneOf(IntroScene.Death).Pages));
            Assert.AreEqual(CanonName, Narration(Script.SceneOf(IntroScene.Name).Pages) + " \"" + Said(IntroScript.NameTrigger, "name") + "\"");
            Assert.AreEqual(CanonFirstHero, Narration(Script.SceneOf(IntroScene.FirstHero).Pages.Concat(Script.SceneOf(IntroScene.Tutorial).Pages)));
            var melt = Script.SceneOf(IntroScene.FirstMelt);
            Assert.AreEqual(CanonFirstMelt, Narration(melt.Pages.Concat(melt.After)) + " Crow: \"" + Said(IntroScript.FirstMeltTrigger, "done") + "\"");
            Assert.AreEqual(5, Script.Scenes.Count, "beş sahne");
        }

        [Test]
        public void OnlyTheFirstGenerationVariantIsOpen()
        {
            Assert.IsNotNull(IntroScript.For("first_generation"));
            Assert.IsNull(IntroScript.For("short"));
            Assert.IsNull(IntroScript.For(null));

            var input = Step("death");
            input.State.Intro.Variant = "short";
            var model = Build(input, Flow());
            Assert.IsNull(model.Intro, "bilinmeyen sürümde katman açılmaz");
            Assert.IsFalse(model.Actions.Enabled, "ama avlunun eylemleri sunucu bitirene dek kapalı");
        }

        // ---- Sahneler ----

        [TestCase("death", IntroScene.Death, 4, IntroCommandKind.Intent, "witness_death", "Mektubu katla")]
        [TestCase("name", IntroScene.Name, 3, IntroCommandKind.Intent, "accept_name", "Defteri kapat")]
        [TestCase("first_hero", IntroScene.FirstHero, 2, IntroCommandKind.AcceptDoor, null, "Kapıyı aç")]
        [TestCase("tutorial_expedition", IntroScene.Tutorial, 1, IntroCommandKind.Intent, "start_tutorial", "Kuyuya indir")]
        [TestCase("first_melt", IntroScene.FirstMelt, 1, IntroCommandKind.Melt, null, "Örste erit")]
        public void EachStep_ShowsItsScene_AndOnlyTheLastPageActs(string step, IntroScene scene, int pages, IntroCommandKind kind, string intent, string label)
        {
            var flow = Flow();
            var input = Step(step);
            for (var page = 0; page < pages; page++)
            {
                var intro = Build(input, flow).Intro;
                Assert.AreEqual(scene, intro.Scene);
                Assert.AreEqual(page, intro.Page);
                Assert.AreEqual(pages, intro.Pages);
                if (page < pages - 1)
                {
                    Assert.IsNull(intro.Action, "önceki sayfalarda düğme yok: dokunmak ilerletir");
                    Assert.AreEqual(IntroFlow.TapHint, intro.Hint);
                    flow.Next();
                    continue;
                }

                Assert.IsTrue(intro.LastPage);
                Assert.IsNull(intro.Hint);
                Assert.AreEqual(label, intro.Action.Label);
                Assert.IsTrue(intro.Action.Enabled, intro.Action.Reason);
                Assert.AreEqual(kind, intro.Command.Kind);
                Assert.AreEqual(intent, intro.Command.Intent);
            }

            flow.Next();
            flow.Next();
            Assert.AreEqual(pages - 1, Build(input, flow).Intro.Page, "son sayfanın ötesi yok");
        }

        [Test]
        public void ThePagesShowWhatTheCanonShows()
        {
            var flow = Flow();
            Build(Step("name"), flow);
            flow.Next();
            var paid = Build(Step("name"), flow).Intro;
            Assert.AreEqual(IntroScript.PaidRows, paid.Paid.Count, "sütun uzun");
            Assert.IsTrue(paid.Paid.All(r => r.EndsWith("√")), "her satırın yanında tik");
            flow.Next();
            var crow = Build(Step("name"), flow).Intro;
            Assert.IsNull(crow.Paid);
            StringAssert.StartsWith("Crow: «Adın artık Erlik.", crow.Crow);

            flow = Flow();
            Build(Step("first_hero"), flow);
            flow.Next();
            var door = Build(Step("first_hero"), flow).Intro;
            StringAssert.Contains("Dilek: [PH] ", door.Card);
            Assert.AreEqual(IntroDemo.DoorHero, door.Command.Target);

            var melt = Build(Step("first_melt"), Flow()).Intro;
            Assert.AreEqual("Seferden gelen: Common silah", melt.Card);
            Assert.AreEqual(IntroDemo.Item, melt.Command.Target);
        }

        [Test]
        public void Tutorial_WaitsForTheReturn_OnTheServersClock()
        {
            var start = Build(Step("tutorial_expedition"), Flow()).Intro;
            Assert.AreEqual("start_tutorial", start.Command.Intent);
            Assert.AreEqual("Aybike · Kat 1 · Golden Pit · 1 dk", start.Card);

            var running = Build(Step("tutorial_expedition", tutorialSeconds: 30), Flow()).Intro;
            Assert.IsFalse(running.Action.Enabled);
            Assert.IsNull(running.Command, "sefer sürerken gidecek niyet yok");
            Assert.AreEqual("Aybike · Kat 1 · Golden Pit · kalan 30 sn", running.Card);

            var input = Step("tutorial_expedition", tutorialSeconds: 30);
            input.ServerNow = IntroDemo.Now.AddSeconds(30);
            var back = Build(input, Flow()).Intro;
            Assert.AreEqual("collect_tutorial", back.Command.Intent, "sunucu saatiyle bitti");
            Assert.AreEqual("Dönüşü karşıla", back.Action.Label);
            StringAssert.EndsWith("· döndü", back.Card);
        }

        [Test]
        public void Restart_ResumesAtTheServersStep_FromTheScenesFirstPage()
        {
            var flow = Flow();
            Build(Step("death"), flow);
            flow.Next();
            flow.Next();
            Assert.AreEqual(2, Build(Step("death"), flow).Intro.Page);

            var resumed = Build(Step("name"), Flow()).Intro;
            Assert.AreEqual(IntroScene.Name, resumed.Scene, "yeni oturum sunucunun adımından başlar");
            Assert.AreEqual(0, resumed.Page);

            Assert.AreEqual(0, Build(Step("name"), flow).Intro.Page, "adım değişince sahne ilk sayfasından");
        }

        [Test]
        public void AfterTheMelt_TheLedgerPageAndCrowAreRead_ThenTheYardOpens()
        {
            var flow = Flow();
            Assert.AreEqual(IntroScene.FirstMelt, Build(Step("first_melt"), flow).Intro.Scene);

            var page = Build(Step("done"), flow).Intro;
            Assert.IsTrue(page.After);
            Assert.AreEqual(IntroScene.FirstMelt, page.Scene);
            Assert.AreEqual("Örs bir an parlar ve defterin ilk sayfası kendiliğinden yazılır: Goldblack'in bir anısı.", page.Text);
            // Metin içerik paketinden (F3-07): sunucu yalnızca anının kimliğini (ani_0001) verir.
            Assert.AreEqual("Sayfa 1 · [PH] Goldblack'in bir anısı.", page.Card);
            Assert.IsNull(page.Action);

            flow.Next();
            var crow = Build(Step("done"), flow).Intro;
            Assert.AreEqual("Crow: «Gördün mü? Bir satır daha ödendi.»", crow.Crow);
            Assert.AreEqual(IntroCommandKind.Close, crow.Command.Kind);
            Assert.AreEqual(IntroScript.CloseAction, crow.Action.Label);

            flow.Close();
            var yard = Build(Step("done"), flow);
            Assert.IsNull(yard.Intro);
            Assert.IsTrue(yard.Actions.Enabled, "giriş bitti: avlunun eylemleri açık");
            Assert.AreEqual("Paid 1", yard.Top.Ledger);
        }

        [Test]
        public void Done_WithoutSeeingTheMelt_ShowsNoIntro()
        {
            Assert.IsNull(Build(Step("done"), Flow()).Intro);
            Assert.IsNull(Build(YardDemo.Input(Content, online: true), Flow()).Intro, "girişi olmayan eski durum");
        }

        // ---- Eylem kapısı ----

        [Test]
        public void DuringTheIntro_YardActionsAreClosed_ButTheScenesButtonIsOpen()
        {
            var model = Build(Step("tutorial_expedition"), Flow());
            Assert.IsFalse(model.Actions.Enabled);
            Assert.AreEqual(YardModels.IntroClosed, model.Actions.Reason);
            Assert.IsTrue(!model.Well.StartForm.Start.Enabled && model.Well.StartForm.Start.Reason == YardModels.IntroClosed);
            Assert.IsTrue(model.Intro.Action.Enabled);
        }

        [Test]
        public void Offline_TheScenesButtonIsClosed_ButPagesStillTurn()
        {
            var flow = Flow();
            var input = Step("death");
            input.Offline = true;
            Assert.AreEqual(IntroFlow.TapHint, Build(input, flow).Intro.Hint);
            flow.Next();
            flow.Next();
            flow.Next();
            var last = Build(input, flow).Intro;
            Assert.IsFalse(last.Action.Enabled);
            StringAssert.StartsWith("Çevrimdışı", last.Action.Reason);
        }

        [Test]
        public void DuringTheIntro_TheYardsCrowIsSilent_UntilTheIntroEnds()
        {
            var voice = new CrowVoice(Pack);
            Assert.IsNull(voice.Observe(Step("name")));
            Assert.IsNotNull(voice.Speak(IntroScript.NameTrigger, Step("name")), "girişin satırı sahneden");
            Assert.IsNull(voice.Current, "balon değişmez");
            Assert.IsNotNull(voice.Observe(Step("done")), "giriş bitince avluya giriş tetiklenir");

            // Eritmeden sonraki sayfalarda adım done'dır; avlunun satırı hazırdır ama katman kapanana dek balon görünmez.
            var flow = Flow();
            Build(Step("first_melt"), flow);
            var after = Step("done");
            after.Crow = voice.Current;
            Assert.IsNotNull(Build(after, flow).Intro);
            Assert.IsNull(Build(after, flow).Crow);
            flow.Close();
            Assert.IsNotNull(Build(after, flow).Crow, "katman kapanınca balon");
        }

        // ---- Hikâye anı kilidi ----

        [Test]
        public void StoryMomentLock_HoldsDuringTheIntroAndTheFirstReturn()
        {
            Assert.IsTrue(StoryMomentLock.IsHeld(null), "durum bilinmiyor");
            Assert.IsTrue(StoryMomentLock.IsHeld(new SyncResponse()), "giriş bilgisi yok (eski önbellek)");
            foreach (var step in IntroDemo.Steps)
            {
                Assert.IsTrue(StoryMomentLock.IsHeld(IntroDemo.State(step)), step);
            }

            var firstReturn = IntroDemo.State("done");
            Assert.IsTrue(StoryMomentLock.IsHeld(firstReturn), "ilk dönüşte sunucu hâlâ hikâye anı diyor");
            firstReturn.Intro.StoryMoment = false;
            Assert.IsTrue(StoryMomentLock.Allows(firstReturn));
            Assert.IsFalse(Build(new YardInput { State = firstReturn, HasAccount = true, Content = Content }, Flow()).StoryMoment);
            Assert.IsTrue(Build(Step("first_hero"), Flow()).StoryMoment);
        }

        [Test]
        public void IntroModels_HaveNoSalesWords_AndNoForbiddenFields()
        {
            var types = new[] { typeof(IntroModel), typeof(IntroCommand), typeof(IntroPage), typeof(IntroSceneScript) };
            var offenders = types.SelectMany(t => t.GetProperties().Select(p => t.Name + "." + p.Name)).Where(n => Forbidden.IsMatch(n)).ToList();
            CollectionAssert.IsEmpty(offenders);

            foreach (var model in All())
            {
                var token = JToken.FromObject(model);
                CollectionAssert.IsEmpty(PrivacyGuard.Violations(token));
                foreach (var text in token.SelectTokens("$..*").OfType<JValue>().Where(v => v.Type == JTokenType.String).Select(v => (string)v))
                {
                    Assert.IsFalse(Sales.IsMatch(text), text);
                }
            }
        }

        /// <summary>Her adımın her sayfası ve eritmeden sonraki sayfalar.</summary>
        private static IEnumerable<YardModel> All()
        {
            var flow = Flow();
            foreach (var step in IntroDemo.Steps)
            {
                for (var i = 0; i < 5; i++)
                {
                    var model = Build(Step(step), flow);
                    yield return model;
                    flow.Next();
                }
            }
        }
    }
}
