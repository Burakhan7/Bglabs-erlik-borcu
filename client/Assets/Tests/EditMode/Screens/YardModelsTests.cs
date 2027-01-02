using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace ErlikBorcu.Client.Tests.Screens
{
    /// <summary>
    /// F3-02: sunucu durumundan ekran modeline eşleme. Ekran yalnızca bu modeli çizer; burada doğru olan, ekranda da doğrudur.
    /// </summary>
    public class YardModelsTests
    {
        private static readonly Regex Forbidden = new Regex("kara|black|dark", RegexOptions.IgnoreCase);

        private static readonly Regex Sales = new Regex(@"satın|dükkan|dükkân|mağaza|paket|teklif|indirim|\bshop\b|\bstore\b|\boffer\b|purchase|\bbundle\b",
            RegexOptions.IgnoreCase);

        public static readonly YardContent Content = new YardContent(
            new[] { new LayerName("kat_0001", 1, "Golden Pit"), new LayerName("kat_0002", 2, "Whispering Library"), new LayerName("kat_0003", 3, "Salt Pass") },
            new Dictionary<string, string> { ["item_0002"] = "the Lie-Tongued Sage's Staff" },
            memories: new Dictionary<string, string> { ["ani_0001"] = "[PH] Goldblack'in bir anısı." });

        private static YardModel Build(YardInput input, YardNavigation navigation = null) => YardModels.Build(input, navigation ?? new YardNavigation());

        private static YardInput Online() => YardDemo.Input(Content, online: true);

        // ---- Ayna ----

        [TestCase("own_face", MirrorFaceTier.OwnFace)]
        [TestCase("anvil_soot", MirrorFaceTier.AnvilSoot)]
        [TestCase("fathers_lines", MirrorFaceTier.FathersLines)]
        [TestCase("unknown_face", MirrorFaceTier.UnknownFace)]
        public void MirrorFace_PicksTheTierVisual(string face, MirrorFaceTier tier)
        {
            var input = Online();
            input.State.MirrorFace = face;

            var mirror = Build(input).Mirror;

            Assert.AreEqual(tier, mirror.Tier);
            Assert.AreEqual(YardModels.MirrorCaption(tier), mirror.Caption);
            Assert.IsFalse(Regex.IsMatch(mirror.Caption, @"\d"), "aynada sayı yok");
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("own-face")]
        public void MirrorFace_UnknownValue_ShowsNoTier(string face)
        {
            var input = Online();
            input.State.MirrorFace = face;

            var mirror = Build(input).Mirror;

            Assert.IsNull(mirror.Tier);
            Assert.AreEqual("Ayna buğulu.", mirror.Caption);
        }

        [Test]
        public void MirrorCaptions_AreDistinctForTheFourTiers()
        {
            var captions = Enum.GetValues(typeof(MirrorFaceTier)).Cast<MirrorFaceTier>().Select(YardModels.MirrorCaption).ToList();

            Assert.AreEqual(4, captions.Distinct().Count());
        }

        // ---- Kapı ----

        [Test]
        public void Door_LodgeFull_DisablesAcceptAndSaysWhy()
        {
            var model = Build(Online());
            var row = model.Door.Waiting.Single();

            Assert.AreEqual("Sırma", row.Name);
            Assert.IsFalse(row.Accept.Enabled);
            StringAssert.Contains("Konak dolu (4/4)", row.Accept.Reason);
            Assert.IsTrue(row.Replace.Enabled);
            Assert.IsTrue(row.Decline.Enabled);
            CollectionAssert.IsEmpty(row.Candidates, "değiştirme açılmadan aday listesi yok");
            StringAssert.Contains("günün gelen kahramanı", row.Detail);
            Assert.AreEqual("Dileği: Borcunu ödemek · Nereden: Salt Pass köyleri", row.Story);
        }

        [Test]
        public void Door_RoomInTheLodge_EnablesAccept()
        {
            var input = Online();
            input.State.Lodge.Slots = 6;

            var row = Build(input).Door.Waiting.Single();

            Assert.IsTrue(row.Accept.Enabled);
            Assert.IsNull(row.Accept.Reason);
        }

        [Test]
        public void Door_Replace_ListsTheRoster_AndBusyHeroesCannotLeave()
        {
            var navigation = new YardNavigation();
            navigation.BeginReplace(YardDemo.Visitor);

            var row = Build(Online(), navigation).Door.Waiting.Single();
            var byHero = row.Candidates.ToDictionary(c => c.Hero, c => c.Button);

            Assert.AreEqual(4, byHero.Count);
            Assert.IsFalse(byHero[YardDemo.Aybike].Enabled);
            Assert.AreEqual("seferde", byHero[YardDemo.Aybike].Reason);
            Assert.IsFalse(byHero[YardDemo.Tolun].Enabled);
            Assert.IsTrue(byHero[YardDemo.Kaan].Enabled);
            Assert.IsTrue(byHero[YardDemo.Bori].Enabled);
            Assert.AreEqual("Değiştirmeyi bırak", row.Replace.Label);
        }

        [Test]
        public void Door_FallenHero_CannotBeReplaced()
        {
            var input = Online();
            input.State.Heroes.Single(h => h.Id == YardDemo.Kaan).Status = Values.Fallen;
            var navigation = new YardNavigation();
            navigation.BeginReplace(YardDemo.Visitor);

            var kaan = Build(input, navigation).Door.Waiting.Single().Candidates.Single(c => c.Hero == YardDemo.Kaan).Button;

            Assert.IsFalse(kaan.Enabled);
            Assert.AreEqual("karar bekliyor", kaan.Reason);
        }

        [Test]
        public void Door_NobodyWaiting_NoMarkAndEmptyLine()
        {
            var input = Online();
            input.State.Lodge.Door.Clear();

            var model = Build(input);

            CollectionAssert.IsEmpty(model.Door.Waiting);
            Assert.AreEqual("Kapıda bekleyen yok.", model.Door.Empty);
            Assert.IsFalse(model.Place(YardPlace.Door).HasWork);
            Assert.AreEqual("Kapı", model.Place(YardPlace.Door).Label);
        }

        [Test]
        public void Door_SomeoneWaiting_PlainMarkNextToTheName()
        {
            var place = Build(Online()).Place(YardPlace.Door);

            Assert.IsTrue(place.HasWork);
            Assert.AreEqual("Kapı " + YardModels.WorkMark, place.Label);
            Assert.IsFalse(Regex.IsMatch(place.Label, @"\d|!"), "rozet, sayı ya da ünlem yok");
        }

        // ---- Çevrimdışı ve önbellek ----

        [Test]
        public void Offline_DisablesEveryAction_AndSaysWhy()
        {
            var input = Online();
            input.Offline = true;
            var navigation = new YardNavigation();
            navigation.BeginReplace(YardDemo.Visitor);

            var model = Build(input, navigation);

            Assert.IsFalse(model.Actions.Enabled);
            StringAssert.StartsWith("Çevrimdışı", model.Actions.Reason);
            StringAssert.StartsWith("Çevrimdışı", model.Status);
            var buttons = Buttons(model).ToList();
            Assert.Greater(buttons.Count, 6);
            foreach (var button in buttons)
            {
                Assert.IsFalse(button.Enabled, button.Label);
                Assert.AreEqual(model.Actions.Reason, button.Reason, button.Label);
            }

            Assert.AreEqual("Aybike", model.Lodge.Roster[0].Name, "salt okunur durum yine görünür");
        }

        [Test]
        public void FromCache_IsReadOnlyToo()
        {
            var input = Online();
            input.FromCache = true;

            var model = Build(input);

            Assert.IsFalse(model.Actions.Enabled);
            StringAssert.Contains("Önbellek", model.Actions.Reason);
            Assert.IsTrue(Buttons(model).All(b => !b.Enabled));
        }

        [Test]
        public void NoAccount_OrBusy_DisablesActions()
        {
            var noAccount = Build(YardDemo.Input(Content, online: false));
            var busyInput = Online();
            busyInput.Busy = true;
            var busy = Build(busyInput);

            StringAssert.StartsWith("Hesap yok", noAccount.Actions.Reason);
            Assert.AreEqual("İstek sürüyor…", busy.Actions.Reason);
            Assert.IsTrue(Buttons(noAccount).Concat(Buttons(busy)).All(b => !b.Enabled));
        }

        [Test]
        public void NoStateYet_StillBuildsEveryPlace()
        {
            var model = Build(new YardInput { HasAccount = true, Content = Content });

            Assert.IsFalse(model.HasState);
            Assert.AreEqual(7, model.Places.Count);
            Assert.IsNull(model.Mirror.Tier);
            Assert.AreEqual("Mezarlıkta taş yok.", model.Graveyard.Empty);
            Assert.AreEqual("Kapıda bekleyen yok.", model.Door.Empty);
        }

        [Test]
        public void Online_EnablesWhatTheStateAllows()
        {
            var model = Build(Online());

            Assert.IsTrue(model.Actions.Enabled);
            Assert.IsNull(model.Status);
            var busyQueue = model.Well.Queues[0];
            Assert.IsFalse(busyQueue.Collect.Enabled);
            Assert.AreEqual("Sefer bitmedi.", busyQueue.Collect.Reason);
            Assert.IsNull(model.Well.Queues[1].Collect);
            // F3-05: geliştirici başlatması yok; takım formda seçilir, boş takım düz metinle söylenir.
            var form = model.Well.StartForm;
            Assert.IsFalse(form.Start.Enabled);
            Assert.AreEqual(ExpeditionScreens.TeamEmpty, form.Start.Reason);
            Assert.AreEqual("kat_0001", form.Layers.Single(l => l.Selected).Id);
        }

        [Test]
        public void PendingDeath_LocksNewExpeditions_AndMarksTheWell()
        {
            var input = Online();
            input.State.Heroes.Single(h => h.Id == YardDemo.Kaan).Status = Values.Fallen;
            input.State.Locks.PendingDeathDecision = true;
            input.State.Locks.PendingDeaths.Add(YardDemo.Kaan);

            var model = Build(input);

            var death = model.Well.PendingDeaths.Single();
            Assert.AreEqual("Kaan", death.Name);
            Assert.IsTrue(death.Bury.Enabled && death.Melt.Enabled);
            Assert.IsTrue(model.Place(YardPlace.Well).HasWork);
            // Sunucunun kilidi derin seferdedir (locked_actions: start_deep); düşen kahraman takıma seçilemez.
            var navigation = new YardNavigation();
            navigation.SelectKind(StartKind.Deep);
            navigation.ToggleHero(YardDemo.Bori);
            navigation.SelectTelling(true);
            var form = Build(input, navigation).Well.StartForm;
            Assert.IsFalse(form.Start.Enabled);
            Assert.AreEqual(ExpeditionScreens.DeathPending, form.Start.Reason);
            Assert.IsFalse(form.Team.Single(t => t.Id == YardDemo.Kaan.ToString()).Enabled);
        }

        // ---- Kuyu: kalan süre sunucu saatiyle ----

        [Test]
        public void Remaining_CountsDownByServerClock()
        {
            var atSync = Online();
            var later = Online();
            later.ServerNow = YardDemo.Now.AddMinutes(30);
            var done = Online();
            done.ServerNow = YardDemo.Now.AddHours(24);

            Assert.AreEqual("Kalan ≈ 23 sa 15 dk", Build(atSync).Well.Queues[0].Remaining);
            Assert.AreEqual("Kalan ≈ 22 sa 45 dk", Build(later).Well.Queues[0].Remaining);
            Assert.AreEqual("Kalan ≈ 0 sn", Build(done).Well.Queues[0].Remaining, "bitti bilgisi yalnızca sunucudan gelir");
        }

        [Test]
        public void Remaining_FinishedByServer_WaitsForCollect()
        {
            var input = Online();
            var e = input.State.Queues[0].Expedition;
            e.Finished = true;
            e.MinutesElapsed = e.DurationMinutes;

            var model = Build(input);

            Assert.AreEqual("Bitti: dönüş bekliyor.", model.Well.Queues[0].Remaining);
            Assert.IsTrue(model.Well.Queues[0].Collect.Enabled);
            Assert.IsTrue(model.Place(YardPlace.Well).HasWork);
        }

        [Test]
        public void DeepSlot_UsesEndsAt()
        {
            var input = Online();
            input.State.Deep = new DeepView
            {
                Layer = "kat_0002", Team = new List<Guid> { YardDemo.Kaan }, Telling = Values.Truth, DurationMinutes = 600, EndsAt = YardDemo.Now.AddMinutes(90),
            };

            var deep = Build(input).Well.Deep;

            Assert.AreEqual("Kalan 1 sa 30 dk", deep.Remaining);
            StringAssert.StartsWith("Kat 2 · Whispering Library · Kaan", deep.Summary);
            Assert.IsFalse(deep.Collect.Enabled);
        }

        // ---- Üst bar, şerit, Crow ----

        [Test]
        public void TopBar_ShowsFloorEmbersAndLedger()
        {
            var top = Build(Online()).Top;

            Assert.AreEqual("Kat 1 · Golden Pit", top.Floor);
            Assert.AreEqual("Kor 12.480", top.Embers);
            Assert.AreEqual("Paid 5", top.Ledger);
        }

        [Test]
        public void TopBar_MovesToTheFirstUndefeatedFloor()
        {
            var input = Online();
            input.State.Floors[0].BossDefeated = true;

            Assert.AreEqual("Kat 2 · Whispering Library", Build(input).Top.Floor);
        }

        [Test]
        public void Strip_DescribesTheRunningExpedition()
        {
            Assert.AreEqual("Kat 1 · Golden Pit — Aybike, Tolun · boss kapısına %63 · kalan ≈ 23 sa 15 dk", Build(Online()).Strip);

            var idle = Online();
            idle.State.Queues[0].Expedition = null;
            Assert.AreEqual("Kuyu sessiz: Tamu'da kimse yok.", Build(idle).Strip);
        }

        [Test]
        public void Crow_NoLine_LeavesTheBalloonEmpty()
        {
            var model = Build(Online());

            Assert.IsNull(model.Crow, "satır yoksa balon yok");
            Assert.IsFalse(model.CrowLow);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Crow_ShowsTheEnginesLine_AndItsTone(bool low)
        {
            var input = Online();
            input.Crow = new CrowLine("Kuyu bekliyor.", low);

            var model = Build(input);

            Assert.AreEqual("Crow: «Kuyu bekliyor.»", model.Crow, "alçak tonda da metin aynı");
            Assert.AreEqual(low, model.CrowLow);
        }

        // ---- Konak, mezarlık ----

        [Test]
        public void Lodge_ListsTheRoster_AndSelectionShowsGear()
        {
            var navigation = new YardNavigation();
            var model = Build(Online(), navigation);

            Assert.AreEqual("Kadro 4 · konakta 4 yuva", model.Lodge.Header);
            Assert.AreEqual("Tolun · Hunter · yaralı · seferde", model.Lodge.Roster[1].Line);
            Assert.AreEqual("Kaan · Shaman · yaşıyor", model.Lodge.Roster[2].Line);
            Assert.IsNull(model.Lodge.Selected);

            navigation.SelectHero(YardDemo.Aybike);
            var gear = Build(Online(), navigation).Lodge.Selected;

            Assert.AreEqual("Aybike", gear.Hero);
            CollectionAssert.AreEqual(new[] { "Silah: the Lie-Tongued Sage's Staff · 1 affix", "Zırh: boş", "Yüzük: boş" }, gear.Slots.Select(s => s.Line));

            navigation.SelectHero(YardDemo.Aybike);
            Assert.IsNull(Build(Online(), navigation).Lodge.Selected, "ikinci dokunuş seçimi kaldırır");
        }

        [Test]
        public void Graveyard_ShowsNameAndGeneration()
        {
            var stone = Build(Online()).Graveyard.Stones.Single();

            Assert.AreEqual("Ulaş", stone.Name);
            Assert.AreEqual("Vanguard · 1. kuşak · Kat 1'de düştü", stone.Detail);
        }

        // ---- Gezinme ----

        [Test]
        public void Navigation_OpensOnTheExpeditionTab()
        {
            var navigation = new YardNavigation();

            Assert.AreEqual(YardTab.Expedition, navigation.Tab);
            Assert.AreEqual(YardPlace.Well, navigation.OpenPlace);
        }

        [TestCase(YardTab.Expedition, YardPlace.Well)]
        [TestCase(YardTab.Gear, YardPlace.Lodge)]
        [TestCase(YardTab.Anvil, YardPlace.Anvil)]
        [TestCase(YardTab.Ledger, YardPlace.Ledger)]
        public void Tabs_AreShortcutsToPlaces(YardTab tab, YardPlace place)
        {
            var navigation = new YardNavigation();
            navigation.Select(tab);

            Assert.AreEqual(place, navigation.OpenPlace);
            Assert.AreEqual(tab, YardMap.TabOf(place));
        }

        [Test]
        public void YardTab_IsTheYardItself_AndMirrorGraveyardDoorOpenOnlyFromThere()
        {
            var navigation = new YardNavigation();
            navigation.Select(YardTab.Yard);
            Assert.IsNull(navigation.OpenPlace);

            foreach (var place in new[] { YardPlace.Mirror, YardPlace.Graveyard, YardPlace.Door })
            {
                navigation.Open(place);
                Assert.AreEqual(YardTab.Yard, navigation.Tab);
                Assert.AreEqual(place, navigation.OpenPlace);
                navigation.Close();
                Assert.IsNull(navigation.OpenPlace);
            }

            CollectionAssert.AreEquivalent(new[] { YardPlace.Well, YardPlace.Lodge, YardPlace.Anvil, YardPlace.Ledger },
                YardMap.Tabs.Select(YardMap.PlaceOf).Where(p => p != null).Select(p => p.Value));
            Assert.AreEqual(7, YardMap.Places.Distinct().Count());
        }

        [Test]
        public void Tabs_HaveTheDecidedNamesInOrder()
        {
            CollectionAssert.AreEqual(new[] { "Sefer", "Kuşam", "Örs", "Kuyu", "Defter" }, YardMap.Tabs.Select(YardMap.TitleOf));
        }

        [Test]
        public void ChangingTab_DropsAnOpenReplace()
        {
            var navigation = new YardNavigation();
            navigation.BeginReplace(YardDemo.Visitor);
            navigation.Select(YardTab.Gear);

            Assert.IsNull(navigation.ReplaceFor);
        }

        // ---- Kanon: Karalık sayısı ve satış yok ----

        [Test]
        public void ScreenModels_HaveNoBlackeningField()
        {
            var types = typeof(YardModel).Assembly.GetTypes().Where(t => t.Namespace == typeof(YardModel).Namespace).ToList();
            Assert.Greater(types.Count, 15);
            var offenders = types.SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => t.Name + "." + p.Name))
                .Concat(types.Select(t => t.Name))
                .Where(n => Forbidden.IsMatch(n))
                .ToList();

            CollectionAssert.IsEmpty(offenders);
            foreach (var model in Models())
            {
                CollectionAssert.IsEmpty(PrivacyGuard.Violations(JToken.FromObject(model)));
            }
        }

        [Test]
        public void ScreenTexts_OfferNothingForSale()
        {
            foreach (var model in Models())
            {
                foreach (var text in JToken.FromObject(model).SelectTokens("$..*").OfType<JValue>().Where(v => v.Type == JTokenType.String).Select(v => (string)v))
                {
                    Assert.IsFalse(Sales.IsMatch(text), text);
                }
            }

            foreach (var file in Sources("Screens").Concat(Sources("Yard")))
            {
                var match = Sales.Match(File.ReadAllText(file));
                Assert.IsFalse(match.Success, file + ": " + match.Value);
            }
        }

        [Test]
        public void ScreensLayer_IsUnityFree_AndNeverReadsTheDeviceClock()
        {
            var files = Sources("Screens").ToList();
            Assert.GreaterOrEqual(files.Count, 4);
            foreach (var file in files)
            {
                var text = File.ReadAllText(file);
                StringAssert.DoesNotContain("UnityEngine", text, file);
                Assert.IsFalse(Regex.IsMatch(text, @"DateTime(Offset)?\.(Now|UtcNow|Today)"), file + ": cihaz saati");
                Assert.IsFalse(text.Contains("System.Reflection"), file);
            }

            foreach (var file in Sources("Yard"))
            {
                Assert.IsFalse(Regex.IsMatch(File.ReadAllText(file), @"DateTime(Offset)?\.(Now|UtcNow|Today)|Resources\.Load|AssetDatabase"), file + ": sabit görsel yolu ya da cihaz saati");
            }
        }

        // ---- Yardımcılar ----

        private static IEnumerable<YardModel> Models()
        {
            var replace = new YardNavigation();
            replace.BeginReplace(YardDemo.Visitor);
            replace.SelectHero(YardDemo.Aybike);
            var offline = Online();
            offline.Offline = true;
            yield return Build(Online(), replace);
            yield return Build(offline, replace);
            yield return Build(YardDemo.Input(Content));
            yield return Build(new YardInput());
            var crow = Online();
            crow.Crow = new CrowLine("Kuyu bekliyor.", true);
            yield return Build(crow);
            // F3-05: başlatma formu (derin, onaylı), tütsü ve dönüş raporu.
            var deep = new YardNavigation();
            deep.SelectKind(StartKind.Deep);
            deep.ToggleHero(YardDemo.Kaan);
            deep.SelectTelling(false);
            deep.SetRisk(new CrowLine("Derin yol uzun.", false));
            yield return Build(Online(), deep);
            yield return Build(YardDemo.ReportInput(Content, online: true));
            var seen = YardDemo.ReportInput(Content, online: true);
            seen.Reports.MarkSeen(YardDemo.ReportId);
            var opened = new YardNavigation();
            opened.OpenReport(YardDemo.ReportId);
            yield return Build(seen, opened);
            // F3-06: örs (seçim, onaylar, reroll ve eritme sonucu) ve ölüm kararında kahramanı eritme onayı.
            foreach (var anvil in AnvilScreensTests.Sessions())
            {
                yield return Build(Online(), anvil);
            }

            var heroMelt = new YardNavigation();
            heroMelt.AskHeroMelt(YardDemo.Kaan);
            yield return Build(YardDemo.ReportInput(Content, online: true), heroMelt);
        }

        private static IEnumerable<ButtonModel> Buttons(YardModel model)
        {
            foreach (var q in model.Well.Queues)
            {
                if (q.Collect != null) yield return q.Collect;
                if (q.Incense != null) yield return q.Incense.Use;
            }

            if (model.Well.StartForm != null) yield return model.Well.StartForm.Start;

            if (model.Well.Deep.Collect != null) yield return model.Well.Deep.Collect;
            foreach (var d in model.Well.PendingDeaths)
            {
                yield return d.Bury;
                yield return d.Melt;
            }

            foreach (var row in model.Door.Waiting)
            {
                yield return row.Accept;
                yield return row.Replace;
                yield return row.Decline;
                foreach (var c in row.Candidates) yield return c.Button;
            }
        }

        private static IEnumerable<string> Sources(string folder) =>
            Directory.GetFiles(Path.Combine(ClientRoot(), "Assets", "Scripts", folder), "*.cs", SearchOption.AllDirectories);

        internal static string ClientRoot()
        {
            var dir = new DirectoryInfo(Environment.GetEnvironmentVariable("ERLIK_CLIENT_ROOT") ?? Directory.GetCurrentDirectory());
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets", "Scripts", "Screens")))
            {
                dir = dir.Parent;
            }

            if (dir == null)
            {
                throw new DirectoryNotFoundException("client/ klasörü bulunamadı.");
            }

            return dir.FullName;
        }
    }
}
