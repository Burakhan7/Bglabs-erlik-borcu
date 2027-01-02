using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using Newtonsoft.Json;
using NUnit.Framework;

namespace ErlikBorcu.Client.Tests.Screens
{
    /// <summary>
    /// Kat 1 (F3-08): boss kapısı, yüzleşme (PC sahnesi, mobil özeti, Redescent karşılaması), savaş (PC elle, mobil otomatik) ve
    /// sunucunun kararı. Aynı seed ve aynı girdilerle iki yol aynı kaydı verir; uydurma kayıt reddedilir. Satış, Blackening ve
    /// sonraki kat hiçbir metinde yok; boss savaşında tütsü kapalı.
    /// </summary>
    public class BossScreensTests
    {
        public const string CanonFirstLine = "Sen de mi borcu ödemeye geldin? Ben de öyle başladım.";

        private static ContentPack _pack;

        private static ContentPack Pack => _pack ?? (_pack = ContentPack.Load(File.ReadAllText(
            Path.Combine(YardModelsTests.ClientRoot(), "Assets", "Resources", "Content", "content.json"))));

        private static YardContent Real => YardContent.From(Pack);

        private static readonly Regex Forbidden = new Regex(
            @"kara|blacken|abyss|\bmaster\b|kademe|satın|teklif|paket|mağaza|indirim|reklam|rozet|\bshop\b|\boffer\b|\bstore\b|purchase|\bbundle\b",
            RegexOptions.IgnoreCase);

        private static Boss Goldblack => Pack.Layers.OrderBy(l => l.Order).First().Boss;

        private static YardInput Input(BossSessionView session = null)
        {
            var input = YardDemo.BossInput(Real);
            input.State.BossSession = session;
            if (session?.Confrontation != null)
            {
                input.State.Confrontations = new List<ConfrontationView> { session.Confrontation };
            }

            return input;
        }

        private static YardModel Build(YardInput input, YardNavigation navigation) => YardModels.Build(input, navigation);

        private static YardNavigation Entered(BossSessionView session, BossControl control)
        {
            var navigation = new YardNavigation();
            navigation.Boss.Control = control;
            navigation.EnterBoss(session, BossBattle.Begin(Pack, session, control), null);
            return navigation;
        }

        private static ulong Seed(bool win) => YardDemo.BossSeedFor(Pack, win);

        // ---- İçerik ----

        [Test]
        public void Content_HasThreeKormos_InFiveWaves_AndGoldblacksMoves()
        {
            var layer = Pack.Layers.OrderBy(l => l.Order).First();
            Assert.AreEqual(3, layer.Waves.SelectMany(w => w.Kormos).Select(k => k.Id).Distinct().Count());
            Assert.AreEqual(5, layer.Waves.Count);
            Assert.IsTrue(Pack.Layers.Where(l => l.Order > 1).All(l => l.Waves.Count == 0));
            Assert.AreEqual(3, Real.BossMoves.Count);
            Assert.IsTrue(Real.Waves.Values.SelectMany(v => v).All(n => n.EndsWith("Kormos", StringComparison.Ordinal)));
        }

        // ---- Şerit ----

        [Test]
        public void Strip_ShowsTheServerGivenWave_AndTheWavesLeftToTheBoss()
        {
            var input = YardDemo.Input(Real, online: true);
            var layer = Pack.Layers.OrderBy(l => l.Order).First();
            var e = input.State.Queues[0].Expedition;
            e.Wave = layer.Waves[2].Id.Value;
            e.WavesLeft = 3;
            var names = string.Join(", ", layer.Waves[2].Kormos.GroupBy(k => k.Name).Select(g => g.Count() > 1 ? g.Key + " ×" + g.Count() : g.Key));

            StringAssert.Contains(names + " · boss'a 3 dalga", Build(input, new YardNavigation()).Strip);

            e.Depth = 10000;
            e.Wave = null;
            e.WavesLeft = 0;
            StringAssert.Contains("boss kapısı açık", Build(input, new YardNavigation()).Strip);
        }

        // ---- Kat 2 görünmez ----

        [Test]
        public void AfterKat1_NothingOfTheNextLayerIsOnScreen()
        {
            var input = YardDemo.BossInput(Real);
            input.State.Floors[0].BossDefeated = true;
            var model = Build(input, new YardNavigation());
            var next = Pack.Layers.OrderBy(l => l.Order).Skip(1).First();

            Assert.AreEqual("Kat 1 · Golden Pit", model.Top.Floor);
            Assert.AreEqual(new[] { "kat_0001" }, model.Well.StartForm.Layers.Select(l => l.Id));
            StringAssert.Contains("temizlendi", model.Well.BossDoor.Text);
            Assert.IsNull(model.Well.BossDoor.Open);
            // Ekranın kat gösteren yüzeyleri: üst bar, şerit, Kuyu (kapı, form). (Örnek envanterdeki eşya adları kat değildir.)
            var text = JsonConvert.SerializeObject(new object[] { model.Top, model.Strip, model.Well, model.Places });
            StringAssert.DoesNotContain(next.Name, text);
            StringAssert.DoesNotContain("Kat 2", text);
            StringAssert.DoesNotContain(next.Boss.Name, text);
        }

        // ---- Kapı ----

        [Test]
        public void Door_OpensTheGate_TeamIsPicked_AndAnOpenSessionIsResumed()
        {
            var model = Build(Input(), new YardNavigation());
            Assert.AreEqual(Goldblack.Name + "'e in", model.Well.BossDoor.Open.Label);
            Assert.IsTrue(model.Well.BossDoor.Open.Enabled);

            var navigation = new YardNavigation();
            navigation.OpenBossGate("kat_0001", new[] { YardDemo.Aybike, YardDemo.Kaan });
            var gate = Build(Input(), navigation).Boss.Gate;
            Assert.AreEqual("Takım 2/4 (kadrodan seç)", gate.TeamTitle);
            Assert.IsTrue(gate.Start.Enabled);
            navigation.ToggleBossHero(YardDemo.Aybike);
            navigation.ToggleBossHero(YardDemo.Kaan);
            var empty = Build(Input(), navigation).Boss.Gate;
            Assert.IsFalse(empty.Start.Enabled);
            Assert.AreEqual(BossScreens.TeamEmpty, empty.Start.Reason);

            var session = YardDemo.BossSession(Pack, null);
            Assert.AreEqual("Savaşa dön", Build(Input(session), new YardNavigation()).Well.BossDoor.Open.Label);
        }

        // ---- Yüzleşme ----

        [Test]
        public void Pc_Scene_OpensWithTheCanonLine_LineByLine_ThenTheBattle()
        {
            var session = YardDemo.BossSession(Pack, YardDemo.Confrontation(Pack, greeting: false));
            var navigation = Entered(session, BossControl.Manual);
            var scene = Build(Input(session), navigation).Boss;

            Assert.AreEqual(BossStep.Confrontation, scene.Step);
            Assert.AreEqual(1, scene.Confrontation.Lines.Count);
            Assert.AreEqual(CanonFirstLine, scene.Confrontation.Lines[0].Text);
            Assert.AreEqual(Goldblack.Name, scene.Confrontation.Lines[0].Speaker);
            Assert.IsNotNull(scene.Confrontation.Next);
            Assert.IsNull(scene.Confrontation.Fight);
            Assert.IsNull(scene.Incense);

            var count = session.Confrontation.Lines.Count;
            Assert.That(count, Is.InRange(6, 10));
            for (var i = 1; i < count; i++)
            {
                navigation.NextConfrontationLine();
            }

            var last = Build(Input(session), navigation).Boss.Confrontation;
            Assert.AreEqual(count, last.Lines.Count);
            Assert.IsNull(last.Next);
            Assert.AreEqual("Savaşa", last.Fight.Label);
            Assert.IsTrue(last.Lines.Skip(1).All(l => l.Text.StartsWith("[PH]", StringComparison.Ordinal)));

            navigation.Fight();
            Assert.AreEqual(BossStep.Battle, Build(Input(session), navigation).Boss.Step);
            // Aynı oturuma dönülünce yüzleşme tekrar açılmaz.
            navigation.EnterBoss(session, navigation.Boss.Battle, null);
            Assert.AreEqual(BossStep.Battle, navigation.Boss.Step);
        }

        [Test]
        public void Mobile_Summary_IsTheSameConfrontation_InOneOrTwoLines()
        {
            var session = YardDemo.BossSession(Pack, YardDemo.Confrontation(Pack, greeting: false));
            var summary = Build(Input(session), Entered(session, BossControl.Auto)).Boss.Confrontation;

            Assert.That(summary.Lines.Count, Is.InRange(1, 2));
            Assert.AreEqual(CanonFirstLine, summary.Lines[0].Text);
            Assert.IsNull(summary.Next);
            Assert.AreEqual("Savaşa", summary.Fight.Label);
            StringAssert.Contains("özet", summary.Title);
        }

        [TestCase(GreetingSituation.SecondDescent, "Yine mi sen?")]
        [TestCase(GreetingSituation.LaterDescent, "Goldblack susar.")]
        [TestCase(GreetingSituation.Resembling, "Sen de benim gibisin.")]
        public void Redescent_GreetsInsteadOfTheScene_OnBothPlatforms(GreetingSituation situation, string first)
        {
            var session = YardDemo.BossSession(Pack, YardDemo.Confrontation(Pack, greeting: true, descent: 1, situation: situation));
            foreach (var control in new[] { BossControl.Manual, BossControl.Auto })
            {
                var greeting = Build(Input(session), Entered(session, control)).Boss.Confrontation;
                Assert.AreEqual(first, greeting.Lines[0].Text);
                Assert.That(greeting.Lines.Count, Is.InRange(1, 2));
                StringAssert.Contains("karşılama", greeting.Title);
                Assert.AreEqual("Savaşa", greeting.Fight.Label);
                Assert.IsFalse(greeting.Lines.Any(l => l.Text == CanonFirstLine), "karşılamada sahne yok");
            }
        }

        [Test]
        public void ARetryAfterDefeat_HasNoConfrontation_AndGoesStraightToTheBattle()
        {
            var retry = YardDemo.BossSession(Pack, null);
            Assert.AreEqual(BossStep.Battle, Entered(retry, BossControl.Manual).Boss.Step);
        }

        [Test]
        public void AnOpenedConfrontation_CanBeReRead_FullOrSummary_OnEitherPlatform()
        {
            var confrontation = YardDemo.Confrontation(Pack, greeting: false);
            var input = Input();
            input.State.Confrontations = new List<ConfrontationView> { confrontation };
            var model = Build(input, new YardNavigation());
            Assert.AreEqual(1, model.Well.BossDoor.Confrontations.Count);
            StringAssert.Contains("yüzleşme · 2. kuşak · 1. iniş", model.Well.BossDoor.Confrontations[0].Label);

            var navigation = new YardNavigation();
            navigation.Boss.Control = BossControl.Auto;
            navigation.ReadConfrontation(confrontation.Session);
            var read = Build(input, navigation).Boss;
            Assert.AreEqual(BossStep.Reading, read.Step);
            Assert.AreEqual(confrontation.Summary.Count, read.Confrontation.Lines.Count);
            Assert.AreEqual("Tam sahneyi oku", read.Confrontation.Toggle.Label);
            navigation.ToggleReading();
            Assert.AreEqual(confrontation.Lines.Count, Build(input, navigation).Boss.Confrontation.Lines.Count);
        }

        // ---- Savaş: iki yol, aynı kayıt ----

        [Test]
        public void ManualAndAuto_WithTheSameSeedAndInputs_SendTheSameLog()
        {
            var session = YardDemo.BossSession(Pack, null);
            var expected = BossRunner.Play(Pack, session);

            var auto = BossBattle.Begin(Pack, session, BossControl.Auto);
            auto.AutoToEnd();
            var autoPlay = auto.Finish();

            // PC: oyuncu ekranın düğmelerinden, otomatik oyuncunun seçeceği girdiyi seçer.
            var navigation = Entered(session, BossControl.Manual);
            var input = Input(session);
            var turns = 0;
            while (!navigation.Boss.Battle.IsOver)
            {
                var wanted = AutoPlayer.Choose(navigation.Boss.Battle.State);
                var action = Build(input, navigation).Boss.Battle.Actions.Single(a => a.Input.Equals(wanted));
                Assert.IsTrue(action.Button.Enabled);
                Assert.AreEqual(BattleInputError.None, navigation.Boss.Battle.Act(action.Input));
                Assert.Less(++turns, 500);
            }

            var manualPlay = navigation.Boss.Battle.Finish();
            foreach (var play in new[] { autoPlay, manualPlay })
            {
                Assert.AreEqual(expected.Log, play.Log);
                Assert.AreEqual(expected.Outcome, play.Outcome);
                Assert.AreEqual(expected.Hash, play.Hash);
                Assert.AreEqual(Values.Won == YardDemo.BossVerdict(Pack, session, play).Status ? Values.Victory : Values.Defeat, play.Outcome);
            }
        }

        [Test]
        public void Manual_AnInvalidInput_ChangesNothing()
        {
            var session = YardDemo.BossSession(Pack, null);
            var battle = BossBattle.Begin(Pack, session, BossControl.Manual);
            var before = BattleResult.Summary(battle.State);
            var other = battle.State.Heroes.First(h => h.Id != battle.State.CurrentHero.Id);

            Assert.AreEqual(BattleInputError.NotYourTurn, battle.Act(TurnInput.Attack(other.Id)));
            Assert.AreEqual(before, BattleResult.Summary(battle.State));
            Assert.AreEqual(0, battle.Log.Count);
        }

        [Test]
        public void Battle_ShowsTheBossTheTeamAndTheTurn_AutoHasNoButtons_NoSpeedUpOrSkip()
        {
            var session = YardDemo.BossSession(Pack, null);
            var manual = Build(Input(session), Entered(session, BossControl.Manual)).Boss.Battle;
            StringAssert.StartsWith(Goldblack.Name + " · can ", manual.Boss);
            Assert.AreEqual(session.Team.Count, manual.Heroes.Count);
            Assert.AreEqual(1, manual.Heroes.Count(h => h.Current));
            StringAssert.StartsWith("Sıra: ", manual.Turn);
            Assert.That(manual.Actions.Select(a => a.Button.Label), Has.Some.EqualTo("Saldır"));

            var navigation = Entered(session, BossControl.Auto);
            var auto = Build(Input(session), navigation).Boss.Battle;
            Assert.AreEqual(0, auto.Actions.Count);
            Assert.AreEqual(BossScreens.AutoNote, auto.Note);
            for (var i = 0; i < 6 && !navigation.Boss.Battle.IsOver; i++)
            {
                navigation.Boss.Battle.Auto();
            }

            var later = Build(Input(session), navigation).Boss.Battle;
            Assert.IsNotEmpty(later.Events);
            Assert.That(later.Events.Count, Is.LessThanOrEqualTo(BossScreens.EventLines));
            var text = JsonConvert.SerializeObject(later);
            foreach (var word in new[] { "Hızlandır", "Atla", "×2", "skip", "speed" })
            {
                Assert.IsFalse(later.Actions.Any(a => a.Button.Label.Contains(word)), word);
            }

            Assert.IsTrue(Real.BossMoves.Values.Any(text.Contains) || later.Events.All(e => !e.StartsWith(Goldblack.Name + ":", StringComparison.Ordinal)),
                "boss hamlesi içerikteki adıyla");
        }

        [Test]
        public void Incense_IsClosedInTheBossBattle()
        {
            var session = YardDemo.BossSession(Pack, null);
            var navigation = Entered(session, BossControl.Manual);
            var boss = Build(Input(session), navigation).Boss;
            Assert.IsFalse(boss.Incense.Use.Enabled);
            Assert.AreEqual("Boss savaşında tütsü yanmaz.", boss.Incense.Use.Reason);
        }

        // ---- Sonuç ----

        [Test]
        public void AForgedLog_IsRejected_NoReward_AndCanBeRetried()
        {
            var session = YardDemo.BossSession(Pack, null, Seed(win: false));
            var honest = BossRunner.Play(Pack, session);
            Assert.AreEqual(Values.Defeat, honest.Outcome);

            var claimed = new BossPlay(honest.Log, Values.Victory, honest.Hash, honest.Rounds);
            var forged = new BossPlay(honest.Log, Values.Victory, new string('0', honest.Hash.Length), honest.Rounds);
            var changed = honest.Log.ToList();
            var actor = changed[0].Split(' ')[0];
            changed[0] = changed[0].Contains(" Defend ") ? actor + " Attack boss" : actor + " Defend -";
            var tampered = new BossPlay(changed, honest.Outcome, honest.Hash, honest.Rounds);
            foreach (var play in new[] { claimed, forged, tampered })
            {
                var verdict = YardDemo.BossVerdict(Pack, session, play);
                Assert.AreEqual(Values.Rejected, verdict.Status);

                var navigation = Entered(session, BossControl.Manual);
                navigation.ShowBossResult(verdict, new CrowLine("x", false));
                var result = Build(Input(session), navigation).Boss.Result;
                Assert.AreEqual("Sunucu savaşı doğrulamadı", result.Title);
                Assert.IsNull(result.Embers);
                Assert.IsEmpty(result.Items);
                Assert.IsNull(result.FloorCleared);
                Assert.IsNull(result.Crow);
                Assert.AreEqual("Yeniden dene", result.Retry.Label);
            }
        }

        [Test]
        public void Victory_ShowsTheServersReward_AndOnlyThisLayerCleared()
        {
            var session = YardDemo.BossSession(Pack, null, Seed(win: true));
            var play = BossRunner.Play(Pack, session);
            var verdict = YardDemo.BossVerdict(Pack, session, play);
            Assert.AreEqual(Values.Won, verdict.Status);

            var navigation = Entered(session, BossControl.Auto);
            navigation.ShowBossResult(verdict, new CrowLine("Bir borç daha.", false));
            var result = Build(Input(session), navigation).Boss.Result;
            Assert.AreEqual("Zafer", result.Title);
            Assert.AreEqual("+1.500 kor", result.Embers);
            Assert.AreEqual(1, result.Items.Count);
            Assert.AreEqual("Kat 1 · Golden Pit temizlendi.", result.FloorCleared);
            Assert.AreEqual("Crow: «Bir borç daha.»", result.Crow);
            Assert.IsNull(result.Retry);
        }

        [Test]
        public void Defeat_IsTheServersVerdict_RetryOpensTheGate()
        {
            var session = YardDemo.BossSession(Pack, null, Seed(win: false));
            var verdict = YardDemo.BossVerdict(Pack, session, BossRunner.Play(Pack, session));
            Assert.AreEqual(Values.Lost, verdict.Status);

            var navigation = Entered(session, BossControl.Manual);
            navigation.ShowBossResult(verdict, null);
            var result = Build(Input(session), navigation).Boss.Result;
            Assert.AreEqual("Yenilgi", result.Title);
            Assert.IsNull(result.Embers);
            Assert.AreEqual("Yeniden dene", result.Retry.Label);
        }

        // ---- Satış, Blackening ----

        [Test]
        public void NoBossScreen_NamesSalesBlackeningOrATier()
        {
            var confrontations = new[]
            {
                YardDemo.Confrontation(Pack, greeting: false),
                YardDemo.Confrontation(Pack, greeting: true, descent: 1, situation: GreetingSituation.Resembling),
            };
            foreach (var confrontation in confrontations)
            {
                foreach (var control in new[] { BossControl.Manual, BossControl.Auto })
                {
                    var session = YardDemo.BossSession(Pack, confrontation);
                    var navigation = Entered(session, control);
                    var texts = new List<string> { JsonConvert.SerializeObject(Build(Input(session), navigation).Boss) };
                    navigation.Fight();
                    navigation.Boss.Battle.AutoToEnd();
                    texts.Add(JsonConvert.SerializeObject(Build(Input(session), navigation).Boss.Battle, new JsonSerializerSettings { ReferenceLoopHandling = ReferenceLoopHandling.Ignore }));
                    navigation.ShowBossResult(YardDemo.BossVerdict(Pack, session, navigation.Boss.Battle.Finish()), null);
                    texts.Add(JsonConvert.SerializeObject(Build(Input(session), navigation).Boss.Result));
                    var model = Build(Input(session), navigation);
                    Assert.IsTrue(model.StoryMoment, "boss akışı hikâye anıdır: rozet ve satış yüzeyi yok");
                    foreach (var text in texts)
                    {
                        Assert.IsFalse(Forbidden.IsMatch(text), Forbidden.Match(text).Value + " · " + text);
                    }
                }
            }
        }
    }
}
