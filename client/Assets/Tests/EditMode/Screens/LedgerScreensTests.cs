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
    /// Ledger of Debt ekranı (F3-07): Paid sütunu (her satırda tik), sayfalar ve açık sayfa. Metin içerik paketinden; ekran
    /// kural hesaplamaz. Owed, Blackening ve satış hiçbir metinde yok.
    /// </summary>
    public class LedgerScreensTests
    {
        private static ContentPack _pack;

        private static ContentPack Pack => _pack ?? (_pack = ContentPack.Load(File.ReadAllText(
            Path.Combine(YardModelsTests.ClientRoot(), "Assets", "Resources", "Content", "content.json"))));

        /// <summary>Gerçek içerik: Goldblack'in üç anısı ve Earth'teki adı (yer tutucu).</summary>
        private static YardContent Real => YardContent.From(Pack);

        private static readonly Regex Forbidden = new Regex(
            @"(?<![a-z])owed(?![a-z])|borç azal|borcun azal|kara|blacken|satın|teklif|paket|mağaza|rozet|kap seç|\?\?|\bshop\b|\boffer\b",
            RegexOptions.IgnoreCase);

        private static YardInput Input(LedgerView ledger, YardContent content = null)
        {
            var input = YardDemo.Input(content ?? Real, online: true);
            input.State.Ledger = ledger;
            return input;
        }

        private static LedgerModel Ledger(YardInput input, YardNavigation navigation = null) =>
            YardModels.Build(input, navigation ?? new YardNavigation()).Ledger;

        [Test]
        public void Paid_EveryRowHasATick_AndNamesWhatWasMelted()
        {
            var ledger = Ledger(Input(YardDemo.Ledger()));

            Assert.AreEqual("Paid", ledger.PaidTitle);
            Assert.AreEqual(LedgerScreens.PaidNote, ledger.PaidNote);
            Assert.IsNull(ledger.PaidEmpty);
            Assert.AreEqual(new[] { 1, 2, 3, 4, 5 }, ledger.Paid.Select(r => r.Number));
            Assert.IsTrue(ledger.Paid.All(r => r.Text.StartsWith(LedgerScreens.Tick + " ", StringComparison.Ordinal)));
            var ring = Pack.GetItem(new ItemId("item_0001")).Name;
            Assert.AreEqual(new[] { "√ Common silah", "√ Rare zırh", "√ Ece", "√ " + ring, "√ Wrought silah" }, ledger.Paid.Select(r => r.Text));
            Assert.AreEqual(new[] { "1. kuşak · sayfa 1", "1. kuşak · sayfa 2", "1. kuşak", "2. kuşak · sayfa 3", "2. kuşak" },
                ledger.Paid.Select(r => r.Meta));
            Assert.AreEqual(new int?[] { 1, 2, null, 3, null }, ledger.Paid.Select(r => r.Page));
        }

        [Test]
        public void Pages_AreListed_TheLastOneIsOpen_AndTheTextComesFromTheContentPack()
        {
            var ledger = Ledger(Input(YardDemo.Ledger()));
            var memories = Pack.MemoriesOf(new GlossaryId("soz_0012"));

            Assert.AreEqual(new[] { "Sayfa 1 · Goldblack", "Sayfa 2 · Goldblack", "Sayfa 3 · Goldblack" }, ledger.Pages.Select(p => p.Label));
            Assert.AreEqual(new[] { false, false, true }, ledger.Pages.Select(p => p.Selected));
            Assert.AreEqual("Sayfa 3", ledger.Open.Title);
            Assert.AreEqual("Ata anısı · Goldblack", ledger.Open.Kind);
            Assert.AreEqual(memories[2].Text, ledger.Open.Text);
            Assert.AreEqual("2. kuşak", ledger.Open.Meta);
            var lord = Pack.Bosses.Single(b => b.Glossary.Id.Value == "soz_0012");
            Assert.AreEqual("Earth'teki adı: " + lord.RealName, ledger.Open.Name);
            StringAssert.StartsWith("[PH]", ledger.Open.Text);

            var navigation = new YardNavigation();
            navigation.SelectLedgerPage(1);
            var first = Ledger(Input(YardDemo.Ledger()), navigation);
            Assert.AreEqual(memories[0].Text, first.Open.Text);
            Assert.AreEqual("1. kuşak", first.Open.Meta);
            Assert.AreEqual(new[] { true, false, false }, first.Pages.Select(p => p.Selected));
        }

        [Test]
        public void InventedName_IsTheBlackbloodsRecords_AndAMissingMemorySaysSo()
        {
            var content = new YardContent(Array.Empty<LayerName>(), new Dictionary<string, string>(), terms: new Dictionary<string, string> { ["soz_0012"] = "Goldblack" },
                memories: new Dictionary<string, string> { ["ani_0001"] = "Bir anı." },
                lords: new Dictionary<string, LordName> { ["soz_0012"] = new LordName("Altun Han", true) });
            var ledger = YardDemo.Ledger();

            var navigation = new YardNavigation();
            navigation.SelectLedgerPage(1);
            var open = Ledger(Input(ledger, content), navigation).Open;
            Assert.AreEqual("Blackblood'un kayıtlarından: Altun Han", open.Name);
            Assert.AreEqual("Bir anı.", open.Text);

            navigation.SelectLedgerPage(2);
            Assert.AreEqual(LedgerScreens.MissingMemory, Ledger(Input(ledger, content), navigation).Open.Text);

            var nameless = new YardContent(Array.Empty<LayerName>(), new Dictionary<string, string>());
            Assert.IsNull(Ledger(Input(ledger, nameless), navigation).Open.Name);
        }

        [Test]
        public void EmptyLedger_SaysSo_WithNoPageAndNoEmptyHeading()
        {
            var ledger = Ledger(Input(new LedgerView { Paid = new List<LedgerPaidView>(), Pages = new List<LedgerPageView>() }));

            Assert.AreEqual(LedgerScreens.PaidEmpty, ledger.PaidEmpty);
            Assert.AreEqual(LedgerScreens.PagesEmpty, ledger.PagesEmpty);
            Assert.IsEmpty(ledger.Paid);
            Assert.IsEmpty(ledger.Pages);
            Assert.IsNull(ledger.Open);
            Assert.IsNotNull(Ledger(Input(null)).PaidEmpty, "defter hiç gelmediyse de boş");
        }

        [Test]
        public void UnknownPageKinds_AreNotListed_NorTheirRowsLinked()
        {
            var ledger = YardDemo.Ledger();
            ledger.Pages.Add(new LedgerPageView { Number = 4, Kind = "hero_last_words", Generation = 2 });
            ledger.Paid.Add(new LedgerPaidView { Number = 6, Source = "hero_melt", Hero = "Kaan", Page = 4, Generation = 2 });

            var model = Ledger(Input(ledger));
            Assert.AreEqual(new[] { 1, 2, 3 }, model.Pages.Select(p => p.Number));
            Assert.AreEqual(3, model.Open.Number);
            Assert.IsNull(model.Paid.Last().Page);
            Assert.AreEqual("2. kuşak", model.Paid.Last().Meta);
        }

        [Test]
        public void LegacyFirstMeltRow_WithoutTheItem_IsTheFirstMelt()
        {
            var ledger = new LedgerView
            {
                Paid = new List<LedgerPaidView> { new LedgerPaidView { Number = 1, Source = "first_melt", Page = 1, Generation = 1 } },
                Pages = new List<LedgerPageView> { new LedgerPageView { Number = 1, Kind = "ancestor_memory", Memory = "ani_0001", Ancestor = "soz_0012", Generation = 1 } },
            };

            Assert.AreEqual("√ İlk eritme", Ledger(Input(ledger)).Paid.Single().Text);
        }

        [Test]
        public void MeltThatWroteAPage_OffersTheLedger_AndOpensThatPage()
        {
            var navigation = new YardNavigation();
            navigation.Open(YardPlace.Anvil);
            navigation.ShowMelt(new MeltShown { Name = "Rare zırh", Embers = 12, Page = 2 });
            var result = YardModels.Build(Input(YardDemo.Ledger()), navigation).Anvil.MeltResult;
            Assert.AreEqual(AnvilScreens.PageWritten, result.Page);
            Assert.AreEqual((2, AnvilScreens.ToLedger), (result.PageNumber.Value, result.Ledger.Label));

            navigation.OpenLedgerPage(2);
            Assert.AreEqual(YardPlace.Ledger, navigation.OpenPlace);
            Assert.AreEqual(YardTab.Ledger, navigation.Tab);
            Assert.IsNull(navigation.Anvil.Melt, "örsün sonucu kapanır");
            Assert.AreEqual(2, Ledger(Input(YardDemo.Ledger()), navigation).Open.Number);

            navigation.ShowMelt(new MeltShown { Name = "Common yüzük", Embers = 2 });
            var plain = YardModels.Build(Input(YardDemo.Ledger()), navigation).Anvil.MeltResult;
            Assert.IsNull(plain.Ledger);
            Assert.IsNull(plain.Page);
        }

        [Test]
        public void TopBar_CountsThePaidColumn()
        {
            Assert.AreEqual("Paid 5", YardModels.Build(Input(YardDemo.Ledger()), new YardNavigation()).Top.Ledger);
            Assert.AreEqual("Paid —", YardModels.Build(Input(null), new YardNavigation()).Top.Ledger);
        }

        [Test]
        public void IntroPage_ReadsTheMemoryFromTheContentPack()
        {
            var state = YardDemo.State();
            state.Ledger = new LedgerView
            {
                Paid = new List<LedgerPaidView>(),
                Pages = new List<LedgerPageView> { new LedgerPageView { Number = 1, Kind = "ancestor_memory", Memory = "ani_0001", Ancestor = "soz_0012", Generation = 1 } },
            };

            Assert.AreEqual(Pack.GetMemory(new MemoryId("ani_0001")).Text, LedgerScreens.MemoryText(Real, state.Ledger.Pages[0]));
        }

        [Test]
        public void NoText_NamesOwed_Blackening_OrASale()
        {
            foreach (var model in Models())
            {
                var json = JToken.FromObject(model);
                CollectionAssert.IsEmpty(PrivacyGuard.Violations(json));
                foreach (var text in json.SelectTokens("$..*").OfType<JValue>().Where(v => v.Type == JTokenType.String).Select(v => (string)v))
                {
                    // Atanın uydurma adı "Blackblood'un kayıtlarından" diye geçer: soyun adı, karalık değil.
                    Assert.IsFalse(Forbidden.IsMatch(text.Replace("Blackblood", "")), text);
                }

                foreach (var key in json.SelectTokens("$..*").OfType<JProperty>().Select(p => p.Name))
                {
                    Assert.IsFalse(Regex.IsMatch(key, "owed", RegexOptions.IgnoreCase), key);
                }
            }

            var source = File.ReadAllText(Path.Combine(YardModelsTests.ClientRoot(), "Assets", "Scripts", "Screens", "LedgerModels.cs"));
            Assert.IsFalse(Regex.IsMatch(source.Replace("öteki sütun", ""), @"(?<![a-z])Owed(?![a-z])"), "defter kodunda Owed yok");
        }

        internal static IEnumerable<LedgerModel> Models()
        {
            yield return Ledger(Input(YardDemo.Ledger()));
            for (var page = 1; page <= 3; page++)
            {
                var navigation = new YardNavigation();
                navigation.SelectLedgerPage(page);
                yield return Ledger(Input(YardDemo.Ledger()), navigation);
            }

            yield return Ledger(Input(null));
            var invented = new YardContent(Array.Empty<LayerName>(), new Dictionary<string, string>(),
                lords: new Dictionary<string, LordName> { ["soz_0012"] = new LordName("Altun Han", true) });
            yield return Ledger(Input(YardDemo.Ledger(), invented));
        }
    }
}
