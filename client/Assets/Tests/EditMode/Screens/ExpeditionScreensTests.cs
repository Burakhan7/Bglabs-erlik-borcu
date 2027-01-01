using System;
using System.Collections.Generic;
using System.Linq;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using NUnit.Framework;

namespace ErlikBorcu.Client.Tests.Screens
{
    /// <summary>
    /// Sefer ekranları (F3-05): başlatma formu, süre ve bütçe (sunucu saatiyle), Yol Tütsüsü metni ve kapalı nedenleri, hikâye
    /// anında tütsünün gizlenmesi, dönüş raporu ve eşya kartı. Ekran yalnızca bu modeli çizer.
    /// </summary>
    public class ExpeditionScreensTests
    {
        private static YardContent Content => YardModelsTests.Content;

        private static YardModel Build(YardInput input, YardNavigation navigation = null) => YardModels.Build(input, navigation ?? new YardNavigation());

        private static YardInput Online() => YardDemo.Input(Content, online: true);

        private static YardNavigation Picked(StartKind kind, params Guid[] heroes)
        {
            var navigation = new YardNavigation();
            navigation.SelectKind(kind);
            foreach (var hero in heroes)
            {
                navigation.ToggleHero(hero);
            }

            return navigation;
        }

        // ---- Başlatma formu ----

        [Test]
        public void OrdinaryForm_SendsTwentyFourHours_WithTheChosenTeamAndLayer()
        {
            var navigation = Picked(StartKind.Ordinary, YardDemo.Kaan, YardDemo.Bori);

            var form = Build(Online(), navigation).Well.StartForm;

            Assert.IsTrue(form.Start.Enabled, form.Start.Reason);
            Assert.AreEqual(StartKind.Ordinary, form.Command.Kind);
            Assert.AreEqual(1, form.Command.Queue, "boş ilk kuyruk");
            Assert.AreEqual(ExpeditionScreens.OrdinaryMinutes, form.Command.Minutes);
            Assert.AreEqual(24 * 60, form.Command.Minutes, "kanon: 24 saat");
            CollectionAssert.AreEqual(new[] { YardDemo.Kaan, YardDemo.Bori }, form.Command.Team);
            Assert.AreEqual("kat_0001", form.Command.Layer);
            StringAssert.Contains("24 saat", form.Duration);
        }

        [Test]
        public void Form_OnlyOffersFreeHeroes_AndSaysWhyTheOthersAreNot()
        {
            var form = Build(Online()).Well.StartForm;

            var aybike = form.Team.Single(t => t.Id == YardDemo.Aybike.ToString());
            Assert.IsFalse(aybike.Enabled);
            Assert.AreEqual("seferde", aybike.Reason);
            Assert.IsTrue(form.Team.Single(t => t.Id == YardDemo.Kaan.ToString()).Enabled);
        }

        [Test]
        public void Form_KeepsItsChoices_WhenTheLayoutChanges()
        {
            // Seçimler gezinme durumundadır; düzen değişince hub aynı gezinmeyle yeniden çizer.
            var navigation = Picked(StartKind.Deep, YardDemo.Kaan);
            navigation.SelectTelling(true);

            var first = Build(Online(), navigation).Well.StartForm;
            var second = Build(Online(), navigation).Well.StartForm;

            Assert.AreEqual(first.Command.Team.Single(), second.Command.Team.Single());
            Assert.IsTrue(second.Kinds.Single(k => k.Id == "deep").Selected);
        }

        [Test]
        public void Budget_IsShownWithTheDayTurnByServerClock()
        {
            var input = Online();
            input.State.Queues[1].BudgetRemainingMinutes = 600;
            input.ServerNow = YardDemo.Now.AddHours(2);

            var form = Build(input).Well.StartForm;

            Assert.AreEqual("Bugün kalan yol: 600 / 1.440 dk · gün dönümü 12 sa sonra (04:00 TR)", form.Budget);
            StringAssert.Contains("gün dönümünden sonra", form.BudgetNote);
        }

        [Test]
        public void Start_SaysInPlainText_WhenTheBudgetIsSpent()
        {
            var input = Online();
            input.State.Queues[1].BudgetRemainingMinutes = 0;

            var form = Build(input, Picked(StartKind.Ordinary, YardDemo.Kaan)).Well.StartForm;

            Assert.IsFalse(form.Start.Enabled);
            Assert.AreEqual(ExpeditionScreens.BudgetSpent, form.Start.Reason);
            Assert.IsNull(form.Command);
        }

        [Test]
        public void Start_SaysInPlainText_WhenTheTeamIsEmpty_OrNoOneIsFree()
        {
            var input = Online();
            Assert.AreEqual(ExpeditionScreens.TeamEmpty, Build(input).Well.StartForm.Start.Reason);

            foreach (var hero in input.State.Heroes.Where(h => h.Id == YardDemo.Kaan || h.Id == YardDemo.Bori))
            {
                hero.Status = Values.Fallen;
            }

            Assert.AreEqual(ExpeditionScreens.NoHeroes, Build(input).Well.StartForm.Start.Reason);
        }

        [Test]
        public void Start_SaysWhenEveryQueueIsBusy()
        {
            var input = Online();
            input.State.Queues.RemoveAt(1);

            Assert.AreEqual(ExpeditionScreens.QueuesBusy, Build(input, Picked(StartKind.Ordinary, YardDemo.Kaan)).Well.StartForm.Start.Reason);
        }

        [Test]
        public void DeepForm_ShowsTheRisk_AndNeedsAnExplicitChoice()
        {
            var navigation = Picked(StartKind.Deep, YardDemo.Kaan);
            navigation.SetRisk(new CrowLine("[PH] deep_start_risk · master · a", false));

            var before = Build(Online(), navigation).Well.StartForm;
            Assert.AreEqual("Crow: «[PH] deep_start_risk · master · a»", before.Risk);
            StringAssert.Contains("ölüm zarı", before.RiskFact);
            StringAssert.Contains("×3", before.Duration);
            StringAssert.Contains("%6", before.Duration);
            Assert.IsFalse(before.Start.Enabled);
            Assert.AreEqual(ExpeditionScreens.TellingMissing, before.Start.Reason);

            navigation.SelectTelling(false);
            var after = Build(Online(), navigation).Well.StartForm;
            Assert.IsTrue(after.Start.Enabled, after.Start.Reason);
            Assert.AreEqual(StartKind.Deep, after.Command.Kind);
            Assert.IsFalse(after.Command.Truth);
            Assert.IsNull(after.Budget, "derin sefer kuyruğun bütçesinden yürümez");
        }

        [Test]
        public void DeepForm_IsLocked_WhileADeathDecisionWaits()
        {
            var input = YardDemo.ReportInput(Content, online: true);
            var navigation = Picked(StartKind.Deep, YardDemo.Bori);
            navigation.SelectTelling(true);

            var form = Build(input, navigation).Well.StartForm;

            Assert.IsFalse(form.Start.Enabled);
            Assert.AreEqual(ExpeditionScreens.DeathPending, form.Start.Reason);
        }

        [Test]
        public void DeepForm_SaysWhenTheSlotIsTaken()
        {
            var input = Online();
            input.State.Deep = new DeepView { Layer = "kat_0001", Team = new List<Guid> { YardDemo.Bori }, Telling = Values.Truth, EndsAt = YardDemo.Now.AddHours(1) };
            var navigation = Picked(StartKind.Deep, YardDemo.Kaan);
            navigation.SelectTelling(true);

            Assert.AreEqual(ExpeditionScreens.DeepBusy, Build(input, navigation).Well.StartForm.Start.Reason);
        }

        [Test]
        public void Form_IsClosed_WithTheGatesReason_WhenOffline()
        {
            var input = Online();
            input.Offline = true;

            var form = Build(input, Picked(StartKind.Ordinary, YardDemo.Kaan)).Well.StartForm;

            Assert.IsFalse(form.Start.Enabled);
            StringAssert.StartsWith("Çevrimdışı", form.Start.Reason);
        }

        // ---- Yol Tütsüsü ----

        [Test]
        public void Incense_SaysOnlyXMinutes_WhenLessThanTwoHoursAreLeft()
        {
            var input = Online();
            input.State.Queues[0].IncenseMinutes = 35;

            var incense = Build(input).Well.Queues[0].Incense;

            Assert.AreEqual("Yalnızca 35 dakika tamamlanır (seferin ya da bugünkü bütçenin kalanı).", incense.Note);
            Assert.IsTrue(incense.Use.Enabled);
            Assert.AreEqual("Yol Tütsüsü yak · elde 2", incense.Use.Label);
        }

        [Test]
        public void Incense_FullTwoHours_SaysSo()
        {
            Assert.AreEqual("Seferin 120 dakikası anında tamamlanır.", Build(Online()).Well.Queues[0].Incense.Note);
        }

        [Test]
        public void Incense_WithNoneHeld_HasNoButton()
        {
            var input = Online();
            input.State.Incense.Held = 0;

            var model = Build(input);

            Assert.IsNull(model.Well.Queues[0].Incense);
            Assert.IsNull(model.Well.Queues[1].Incense);
        }

        [Test]
        public void Incense_IsHidden_DuringAStoryMoment()
        {
            var input = Online();
            input.State.Intro = new IntroView { Step = IntroScript.StepDone, StoryMoment = true, Variant = IntroScript.FirstGeneration };
            input.State.Deep = new DeepView { Layer = "kat_0001", Team = new List<Guid> { YardDemo.Bori }, Telling = Values.Truth, EndsAt = YardDemo.Now.AddHours(1) };

            var model = Build(input);

            Assert.IsTrue(model.StoryMoment);
            Assert.IsNull(model.Well.Queues[0].Incense);
            Assert.IsNull(model.Well.Deep.Incense);
        }

        [TestCase(Values.NoRunningExpedition, "Süren sefer yok: tütsü yanmaz.")]
        [TestCase(Values.BudgetExhausted, "Bugünün yol bütçesi bitti: tütsü yanmaz.")]
        public void Incense_ClosedByTheServer_SaysWhy(string reason, string text)
        {
            var input = Online();
            input.State.Queues[0].IncenseClosed = reason;
            input.State.Queues[0].IncenseMinutes = 0;

            var incense = Build(input).Well.Queues[0].Incense;

            Assert.IsFalse(incense.Use.Enabled);
            Assert.AreEqual(text, incense.Use.Reason);
            Assert.IsNull(incense.Note);
        }

        [Test]
        public void Incense_InADeepExpeditionAndABossBattle_IsClosedWithTheCoreReason()
        {
            var input = Online();
            input.State.Deep = new DeepView
            {
                Layer = "kat_0001", Team = new List<Guid> { YardDemo.Bori }, Telling = Values.Truth, EndsAt = YardDemo.Now.AddHours(1),
                IncenseClosed = Values.DeepExpedition,
            };
            input.State.BossSession = new BossSessionView
            {
                Layer = "kat_0001", BossName = "Altın Çukur'un Bekçisi", Team = new List<CombatantView>(), IncenseClosed = Values.BossBattle,
            };

            var well = Build(input).Well;

            Assert.AreEqual("Derin seferde tütsü yanmaz.", well.Deep.Incense.Use.Reason);
            Assert.IsFalse(well.Deep.Incense.Use.Enabled);
            Assert.AreEqual("Boss savaşında tütsü yanmaz.", well.BossIncense.Use.Reason);
        }

        // ---- Dönüş raporu ----

        [Test]
        public void Report_ShowsCrowFirst_ThenLootEmbersWoundedAndTheDeathDecision()
        {
            var input = YardDemo.ReportInput(Content, online: true);
            input.Reports.SetCrow(YardDemo.ReportId, "[PH] expedition_return · master · a: sen yokken olanlar", false);

            var model = Build(input);
            var report = model.Report;

            Assert.IsNotNull(report);
            Assert.IsTrue(report.Fresh);
            Assert.AreEqual("Derin sefer dönüşü · Kat 1 · Golden Pit", report.Title);
            Assert.AreEqual("Crow: «[PH] expedition_return · master · a: sen yokken olanlar»", report.Crow);
            Assert.IsNull(model.Crow, "rapor açıkken avlunun balonu susar");
            Assert.AreEqual("Kaan dönmedi.", report.Outcome);
            Assert.AreEqual("Kor +720", report.Embers);
            Assert.AreEqual(2, report.Loot.Count);
            CollectionAssert.AreEqual(new[] { "Tolun yaralı döndü." }, report.Wounded);
            Assert.AreEqual(YardDemo.Kaan, report.Death.Hero);
            Assert.IsTrue(report.Death.Bury.Enabled && report.Death.Melt.Enabled);
            StringAssert.Contains("karar verilmeden yeni derin sefer başlamaz", report.DeathNote);
            Assert.AreEqual("Tamam", report.Close.Label);
        }

        [Test]
        public void Report_AfterTheDecision_SaysItWasMade()
        {
            var input = YardDemo.ReportInput(Content, online: true);
            input.State.Locks.PendingDeaths.Clear();
            input.State.Locks.PendingDeathDecision = false;

            var report = Build(input).Report;

            Assert.IsNull(report.Death);
            Assert.AreEqual("Kaan için karar verildi.", report.DeathNote);
        }

        [Test]
        public void Report_IsShownOnce_ThenOnlyFromTheLedgerOrGear()
        {
            var input = YardDemo.ReportInput(Content, online: true);
            Assert.IsNotNull(Build(input).Report);

            input.Reports.MarkSeen(YardDemo.ReportId);
            var model = Build(input);
            Assert.IsNull(model.Report, "görülen rapor kendiliğinden gelmez");
            Assert.AreEqual(YardDemo.ReportId, model.Reports.Single().Id);

            var navigation = new YardNavigation();
            navigation.OpenReport(YardDemo.ReportId);
            var reopened = Build(input, navigation).Report;
            Assert.IsFalse(reopened.Fresh);
            Assert.AreEqual("Kapat", reopened.Close.Label);
        }

        [Test]
        public void Report_UnseenWhenTheAppCloses_ComesBackOnTheNextBuild()
        {
            // Rapor gösterildi ama oyuncu kapatmadı: görüldü işareti yok, yeni açılışta (yeni model) yine gelir.
            var input = YardDemo.ReportInput(Content, online: true);
            Build(input);

            var relaunch = YardDemo.Input(Content, online: true);
            relaunch.Reports = input.Reports;
            Assert.AreEqual(YardDemo.ReportId, Build(relaunch).Report.Id);
        }

        [Test]
        public void Report_WaitsWhileTheIntroRuns()
        {
            var input = YardDemo.ReportInput(Content, online: true);
            input.State.Intro = new IntroView { Step = IntroScript.StepTutorial, StoryMoment = true };

            Assert.IsNull(Build(input).Report);
        }

        // ---- Eşya kartı ----

        [Test]
        public void ItemCard_HasNameRarityAffixesAndTrace()
        {
            var content = new YardContent(Content.Layers, new Dictionary<string, string> { ["item_0002"] = "the Lie-Tongued Sage's Staff" },
                new Dictionary<string, string> { ["affix_0001"] = "Keen" }, new Dictionary<string, string> { ["soz_0003"] = "the Black Crow" });
            var items = YardDemo.Report().Collected.Items;

            var staff = ExpeditionScreens.Card(content, items[0]);
            var ring = ExpeditionScreens.Card(content, items[1]);

            Assert.AreEqual("the Lie-Tongued Sage's Staff", staff.Name);
            Assert.AreEqual("Wrought · silah", staff.Rarity);
            CollectionAssert.AreEqual(new[] { "Keen +5" }, staff.Affixes);
            Assert.AreEqual("İz: the Black Crow (okunmadı)", staff.Trace);
            Assert.AreEqual("Common yüzük", ring.Name);
            Assert.AreEqual("İz: 1. kuşağın Erlik'i", ring.Trace);
        }

        [TestCase(5000000, "5")]
        [TestCase(5300000, "5,3")]
        [TestCase(12, "0")]
        [TestCase(-2500000, "-2,5")]
        public void AffixValue_IsFixedWithoutFloatingPoint(long raw, string text)
        {
            Assert.AreEqual(text, ExpeditionScreens.Fixed(raw));
        }

        // ---- Şerit ----

        [Test]
        public void Strip_ShowsTheDeepExpedition_WithServerClockRemaining()
        {
            var input = Online();
            input.State.Queues[0].Expedition = null;
            input.State.Deep = new DeepView
            {
                Layer = "kat_0001", Team = new List<Guid> { YardDemo.Kaan }, Telling = Values.Truth, Depth = 9950, EndsAt = YardDemo.Now.AddMinutes(90),
            };
            input.ServerNow = YardDemo.Now.AddMinutes(30);

            Assert.AreEqual("Derin: Kat 1 · Golden Pit — Kaan · boss kapısına %1 · kalan 1 sa", Build(input).Strip);
        }

        [Test]
        public void Screens_ShowNoBlackeningNumber()
        {
            var input = YardDemo.ReportInput(Content, online: true);
            var model = Build(input, Picked(StartKind.Deep, YardDemo.Bori));

            var text = Newtonsoft.Json.JsonConvert.SerializeObject(model);
            StringAssert.DoesNotContain("karalik", text.ToLowerInvariant());
            StringAssert.DoesNotContain("blackening", text.ToLowerInvariant());
        }
    }
}
