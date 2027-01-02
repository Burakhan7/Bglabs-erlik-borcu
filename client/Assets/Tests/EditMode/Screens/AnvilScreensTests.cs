using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Core.Barks;
using ErlikBorcu.Core.Content;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace ErlikBorcu.Client.Tests.Screens
{
    /// <summary>
    /// Örs ekranı (F3-06): Crow'un reroll eşikleri (9/10/20/21), kor yetmezken kapalı düğme, Heirloom'un ayrı onayı, kuşanılmış
    /// eşyada önce çıkarma, eritmenin sonucu ve "sayfa yazıldı" işareti, ölüm kararının aynı onaydan geçmesi; hiçbir metinde reroll
    /// sayacı ya da Karalık yok. Ekran yalnızca bu modeli çizer.
    /// </summary>
    public class AnvilScreensTests
    {
        private static ContentPack _pack;

        private static ContentPack Pack => _pack ?? (_pack = ContentPack.Load(File.ReadAllText(
            Path.Combine(YardModelsTests.ClientRoot(), "Assets", "Resources", "Content", "content.json"))));

        private static YardContent Content => YardModelsTests.Content;

        private static YardInput Online() => YardDemo.Input(Content, online: true);

        private static AnvilModel Anvil(YardInput input, YardNavigation navigation) => YardModels.Build(input, navigation).Anvil;

        private static YardNavigation Selected(Guid item)
        {
            var navigation = new YardNavigation();
            navigation.SelectAnvilItem(item);
            return navigation;
        }

        // ---- Crow'un eşikleri ----

        /// <summary>Sunucu yalnızca bandı verir; istemci bandın ilk değerini olgu olarak geçer. Sınırlarda doğru koşul seçilir.</summary>
        [TestCase(1, "kaderi dövmeye alay")]
        [TestCase(9, "kaderi dövmeye alay")]
        [TestCase(10, "alay azalır")]
        [TestCase(20, "alay azalır")]
        [TestCase(21, "tedirginlik")]
        [TestCase(25, "tedirginlik")]
        public void CrowReroll_FollowsTheThresholds(int rerolls, string reaction)
        {
            foreach (var address in new[] { "er", "erlik", "master" })
            {
                var input = Online();
                input.State.CrowAddress = address;
                var tone = RerollTones.Name(RerollTones.Of(rerolls));

                var line = new CrowVoice(Pack).SpeakReroll(tone, input);

                Assert.IsNotNull(line, address + " / " + rerolls);
                StringAssert.EndsWith(reaction, line.Text);
                StringAssert.Contains(" · " + address + " · ", line.Text);
            }
        }

        [Test]
        public void CrowReroll_UnknownTone_IsSilent()
        {
            Assert.IsNull(new CrowVoice(Pack).SpeakReroll(null, Online()));
            Assert.IsNull(new CrowVoice(Pack).SpeakReroll("21", Online()), "sayı ton değildir");
        }

        [Test]
        public void CrowMelt_SpeaksTheMeltTrigger()
        {
            var line = new CrowVoice(Pack).SpeakMelt(Online());

            Assert.IsNotNull(line);
            StringAssert.Contains("item_melt", line.Text);
        }

        /// <summary>Art arda 25 reroll: satır alaydan tedirginliğe döner, aynı ses (geçmiş) boyunca.</summary>
        [Test]
        public void TwentyFiveRerolls_MoveFromMockeryToUnease()
        {
            var voice = new CrowVoice(Pack);
            var reactions = Enumerable.Range(1, 25)
                .Select(n => voice.SpeakReroll(RerollTones.Name(RerollTones.Of(n)), Online())?.Text)
                .ToList();

            Assert.IsTrue(reactions.Take(9).All(t => t != null && t.EndsWith("kaderi dövmeye alay")), string.Join("\n", reactions));
            Assert.IsTrue(reactions.Skip(9).Take(11).All(t => t != null && t.EndsWith("alay azalır")), string.Join("\n", reactions));
            Assert.IsTrue(reactions.Skip(20).All(t => t != null && t.EndsWith("tedirginlik")), string.Join("\n", reactions));
        }

        // ---- Düğmeler ve kapalı nedenleri ----

        [Test]
        public void Card_ShowsNameRarityAffixesAndTrace_WithPricesFromTheServer()
        {
            var anvil = Anvil(Online(), Selected(YardDemo.Mail));

            Assert.AreEqual(YardDemo.Mail, anvil.Selected);
            Assert.AreEqual("Rare zırh", anvil.Card.Name);
            Assert.AreEqual("Rare · zırh", anvil.Card.Rarity);
            CollectionAssert.AreEqual(new[] { "affix_0002 +6", "affix_0003 +2" }, anvil.Card.Affixes);
            StringAssert.StartsWith("İz: ", anvil.Card.Trace);
            Assert.AreEqual("Erit · +12 kor", anvil.Melt.Label);
            Assert.AreEqual("Döv · 10 kor", anvil.Reroll.Label);
            Assert.IsTrue(anvil.Melt.Enabled && anvil.Reroll.Enabled);
            Assert.IsNull(anvil.Unequip, "kuşanılmamış");
            Assert.AreEqual("Elde kor: 12.480", anvil.Embers);
            Assert.AreEqual(4, anvil.Items.Count);
        }

        [TestCase(9, false)]
        [TestCase(10, true)]
        public void Reroll_IsClosedWhenEmbersAreShort_AndSaysWhy(long embers, bool open)
        {
            var input = Online();
            input.State.Generation.Embers = embers;
            var navigation = Selected(YardDemo.Mail);

            var anvil = Anvil(input, navigation);
            navigation.AskReroll();
            var confirm = Anvil(input, navigation).Confirm;

            Assert.AreEqual(open, anvil.Reroll.Enabled);
            Assert.AreEqual(open, confirm.Yes.Enabled, "onaydaki düğme de");
            if (!open)
            {
                Assert.AreEqual("Kor yetmiyor: dövmek 10 kor ister, elde 9.", anvil.Reroll.Reason);
            }

            Assert.IsTrue(anvil.Melt.Enabled, "eritme kor istemez");
        }

        [Test]
        public void Common_HasNothingToReroll()
        {
            var anvil = Anvil(Online(), Selected(YardDemo.Trinket));

            Assert.IsFalse(anvil.Reroll.Enabled);
            Assert.AreEqual(AnvilScreens.NothingToReroll, anvil.Reroll.Reason);
            Assert.IsNull(anvil.RerollNote);
            Assert.AreEqual("Erit · +2 kor", anvil.Melt.Label);
        }

        [Test]
        public void WornItem_IsUnequippedFirst_AndNotWhileTheWearerIsAway()
        {
            var away = Anvil(Online(), Selected(YardDemo.Sword));

            Assert.IsFalse(away.Melt.Enabled);
            Assert.AreEqual(AnvilScreens.WornClosed, away.Melt.Reason);
            Assert.AreEqual("Aybike kuşanmış · seferde.", away.Worn);
            Assert.IsFalse(away.Unequip.Enabled);
            Assert.AreEqual("Aybike seferde: kuşamı değişmez.", away.Unequip.Reason);
            Assert.IsFalse(away.Reroll.Enabled);
            Assert.AreEqual("Aybike seferde: kuşamındaki eşya dövülmez.", away.Reroll.Reason);

            var home = Online();
            home.State.Queues[0].Expedition = null;
            var free = Anvil(home, Selected(YardDemo.Sword));
            Assert.IsTrue(free.Unequip.Enabled);
            Assert.AreEqual("Önce kuşamdan çıkar (Aybike)", free.Unequip.Label);
            Assert.IsFalse(free.Melt.Enabled, "çıkarılmadan eritilmez");
            Assert.IsTrue(free.Reroll.Enabled, "kuşanılmış eşya dövülebilir");
        }

        [Test]
        public void ClosedGate_ClosesEveryAnvilButton()
        {
            var offline = Online();
            offline.Offline = true;
            var anvil = Anvil(offline, Selected(YardDemo.Mail));

            Assert.IsFalse(anvil.Melt.Enabled);
            Assert.IsFalse(anvil.Reroll.Enabled);
            StringAssert.StartsWith("Çevrimdışı", anvil.Melt.Reason);
        }

        // ---- Onaylar ----

        [Test]
        public void Heirloom_NeedsASeparateHarderConfirmation()
        {
            var navigation = Selected(YardDemo.Heirloom);
            Assert.IsTrue(Anvil(Online(), navigation).Heirloom);

            navigation.AskMelt(heirloom: true);
            var warning = Anvil(Online(), navigation).Confirm;
            Assert.AreEqual(AnvilStep.HeirloomWarning, warning.Step);
            Assert.IsTrue(warning.Hard);
            Assert.AreEqual("Yine de eritmek istiyorum", warning.Yes.Label, "ilk adım eritmez, son onayı açar");

            navigation.PassHeirloomWarning();
            var final = Anvil(Online(), navigation).Confirm;
            Assert.AreEqual(AnvilStep.HeirloomConfirm, final.Step);
            Assert.IsTrue(final.Hard);
            Assert.AreEqual("Son onay", final.Title);
            Assert.AreEqual("Heirloom'u erit · +30 kor", final.Yes.Label);

            var plain = Selected(YardDemo.Mail);
            plain.AskMelt(heirloom: false);
            var once = Anvil(Online(), plain).Confirm;
            Assert.AreEqual(AnvilStep.MeltConfirm, once.Step);
            Assert.IsFalse(once.Hard);
            CollectionAssert.Contains(once.Lines, "İzi henüz okunmadı.");

            plain.CancelAnvil();
            Assert.IsNull(Anvil(Online(), plain).Confirm);
        }

        [Test]
        public void RerollConfirm_SaysWhatChangesAndTheCost()
        {
            var navigation = Selected(YardDemo.Mail);
            navigation.AskReroll();

            var confirm = Anvil(Online(), navigation).Confirm;

            Assert.AreEqual(AnvilStep.RerollConfirm, confirm.Step);
            Assert.AreEqual("Değişecek: bütün affix'ler yeniden dövülür (affix_0002, affix_0003).", confirm.Lines[0]);
            Assert.AreEqual("Bedel: 10 kor · elde 12.480 kor.", confirm.Lines[1]);
            Assert.AreEqual("Döv · 10 kor", confirm.Yes.Label);
        }

        [Test]
        public void RerollResult_ShowsBeforeAndAfter_AndRerollsAgainInOneTap()
        {
            var navigation = Selected(YardDemo.Mail);
            var reply = YardDemo.AnvilReply(true, YardDemo.Mail);
            navigation.ShowReroll(new RerollShown
            {
                Item = YardDemo.Mail, Before = YardDemo.MailItem(), After = reply.Result, Spent = reply.EmbersSpent,
                Crow = new CrowVoice(Pack).SpeakReroll(reply.CrowTone, Online()),
            });

            var result = Anvil(Online(), navigation).RerollResult;

            CollectionAssert.AreEqual(new[] { "affix_0002 +6", "affix_0003 +2" }, result.Before.Affixes);
            CollectionAssert.AreEqual(new[] { "affix_0003 +4", "affix_0002 +9" }, result.After.Affixes);
            Assert.AreEqual("Kor −10", result.Spent);
            StringAssert.StartsWith("Crow: «[PH] item_reroll", result.Crow);
            Assert.AreEqual("Bir daha döv · 10 kor", result.Again.Label);
            Assert.IsTrue(result.Again.Enabled, "onaysız, tek dokunuş");
            Assert.IsNull(YardModels.Build(Online(), navigation).Crow, "aynı anda iki Crow satırı yok");
        }

        [Test]
        public void MeltResult_GlowsAndMarksAWrittenPage()
        {
            var navigation = Selected(YardDemo.Trinket);
            navigation.ShowMelt(new MeltShown { Name = "Common yüzük", Embers = 2, Page = 2 });

            var result = Anvil(Online(), navigation).MeltResult;

            Assert.AreEqual(AnvilScreens.Glow, result.Glow);
            Assert.AreEqual("Common yüzük eritildi.", result.Text);
            Assert.AreEqual("Kor +2", result.Embers);
            StringAssert.Contains("Ledger'a bir sayfa yazıldı", result.Page);
            Assert.IsNull(Anvil(Online(), navigation).Selected, "eriyen eşya seçili kalmaz");

            navigation.ShowMelt(new MeltShown { Name = "Common yüzük", Embers = 2 });
            Assert.IsNull(Anvil(Online(), navigation).MeltResult.Page);

            navigation.ClearAnvilResult();
            Assert.IsNull(Anvil(Online(), navigation).MeltResult);
        }

        /// <summary>F3-05'in dönüş raporundaki Erit (ölüm kararı) aynı sert onaydan ve aynı sonuçtan geçer; Kuyu'da da.</summary>
        [Test]
        public void DeathMelt_UsesTheSameConfirmationAndResult_InTheReportAndTheWell()
        {
            var navigation = new YardNavigation();
            var input = YardDemo.ReportInput(Content, online: true);
            var before = YardModels.Build(input, navigation);
            Assert.IsNull(before.Report.Death.Confirm);

            navigation.AskHeroMelt(YardDemo.Kaan);
            var asked = YardModels.Build(input, navigation);
            Assert.IsTrue(asked.Report.Death.Confirm.Hard);
            Assert.AreEqual("Erit: Kaan", asked.Report.Death.Confirm.Title);
            Assert.AreEqual("Erit: Kaan", asked.Well.PendingDeaths.Single().Confirm.Title);

            navigation.ShowMelt(new MeltShown { Name = "Kaan", Hero = true });
            var melted = YardModels.Build(input, navigation);
            Assert.AreEqual("Kaan örste eritildi.", melted.Report.Melted.Text);
            Assert.IsNull(melted.Report.Melted.Embers, "kahraman eritmek kor vermez");
            Assert.AreEqual(AnvilScreens.Glow, melted.Well.Melted.Glow);
            Assert.IsNull(melted.Anvil.MeltResult, "örs ekranı eşyanın sonucunu gösterir");
        }

        // ---- Sayaç ve Karalık yok ----

        /// <summary>
        /// Art arda 25 reroll: Crow satırı dışında ekrandaki hiçbir metin reroll sayısına göre değişmez (model sayacı görmez) ve
        /// hiçbir metinde sayaç ya da Karalık geçmez.
        /// </summary>
        [Test]
        public void NoText_ShowsTheRerollCountOrBlackening()
        {
            var voice = new CrowVoice(Pack);
            string first = null;
            for (var n = 1; n <= 25; n++)
            {
                var navigation = Selected(YardDemo.Mail);
                var reply = YardDemo.AnvilReply(true, YardDemo.Mail, RerollTones.Name(RerollTones.Of(n)));
                navigation.ShowReroll(new RerollShown
                {
                    Item = YardDemo.Mail, Before = YardDemo.MailItem(), After = reply.Result, Spent = reply.EmbersSpent,
                    Crow = voice.SpeakReroll(reply.CrowTone, Online()),
                });
                var model = YardModels.Build(Online(), navigation);
                StringAssert.DoesNotMatch(@"\d", model.Anvil.RerollResult.Crow, "Crow satırında sayı yok");
                model.Anvil.RerollResult.Crow = null;
                var texts = Texts(model).ToList();
                foreach (var text in texts)
                {
                    Assert.IsFalse(Regex.IsMatch(text, @"(?i)karal|blackening|sayaç|sayac|reroll sayı|\b" + n + @"\. reroll"), text);
                }

                var joined = string.Join("\n", texts);
                first = first ?? joined;
                Assert.AreEqual(first, joined, n + ". reroll'da ekran değişti");
            }
        }

        // ---- Yardımcılar ----

        /// <summary>Örsün örnek gezinme durumları (YardModelsTests'in gizlilik ve satış taramaları da kullanır).</summary>
        internal static IEnumerable<YardNavigation> Sessions()
        {
            yield return new YardNavigation();
            yield return Selected(YardDemo.Mail);
            yield return Selected(YardDemo.Sword);
            var reroll = Selected(YardDemo.Mail);
            reroll.AskReroll();
            yield return reroll;
            var heirloom = Selected(YardDemo.Heirloom);
            heirloom.AskMelt(true);
            yield return heirloom;
            var final = Selected(YardDemo.Heirloom);
            final.AskMelt(true);
            final.PassHeirloomWarning();
            yield return final;
            var result = Selected(YardDemo.Mail);
            var reply = YardDemo.AnvilReply(true, YardDemo.Mail, "uneasy");
            result.ShowReroll(new RerollShown { Item = YardDemo.Mail, Before = YardDemo.MailItem(), After = reply.Result, Spent = 10,
                Crow = new CrowLine("[PH] item_reroll · master · e: tedirginlik", false) });
            yield return result;
            var melt = Selected(YardDemo.Trinket);
            melt.ShowMelt(new MeltShown { Name = "Common yüzük", Embers = 2, Page = 1, Crow = new CrowLine("[PH] item_melt", false) });
            yield return melt;
        }

        private static IEnumerable<string> Texts(YardModel model) =>
            JToken.FromObject(model).SelectTokens("$..*").OfType<JValue>().Where(v => v.Type == JTokenType.String).Select(v => (string)v);
    }
}
