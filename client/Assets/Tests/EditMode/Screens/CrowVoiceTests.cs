using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Core.Barks;
using ErlikBorcu.Core.Content;
using NUnit.Framework;

namespace ErlikBorcu.Client.Tests.Screens
{
    /// <summary>
    /// F3-03: avludaki Crow. Tetikleyiciler (avluya giriş, seferden dönüş) durumdan görülür, satırı Core'un motoru seçer. Hitap ya da
    /// bark_seed yoksa sessiz; aynı geçmiş ve seed aynı satırı verir; geçmiş cihazda saklanır.
    /// </summary>
    public class CrowVoiceTests
    {
        private static readonly Guid Account = new Guid("11111111-2222-3333-4444-555555555555");

        private static ContentPack _pack;

        private string _directory;

        /// <summary>Unity'nin okuduğu içerik (Resources/Content); dosyadan okunur ki Unity dışındaki koşucu da aynısını görsün.</summary>
        private static ContentPack Pack => _pack ?? (_pack = ContentPack.Load(File.ReadAllText(
            Path.Combine(YardModelsTests.ClientRoot(), "Assets", "Resources", "Content", "content.json"))));

        [SetUp]
        public void CreateDirectory() => _directory = Path.Combine(Path.GetTempPath(), "erlik-crow-tests-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void DeleteDirectory()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }

        private static YardInput Input(string address = "master")
        {
            var input = YardDemo.Input(YardModelsTests.Content, online: true);
            input.State.CrowAddress = address;
            return input;
        }

        private static YardInput Returned(long version, CollectedView collected)
        {
            var input = Input();
            input.State.StateVersion = version;
            input.State.Collected = collected;
            return input;
        }

        // ---- Avluya giriş ----

        [TestCase("er", " · er · ", false)]
        [TestCase("erlik", " · erlik · ", false)]
        [TestCase("master", " · master · ", false)]
        [TestCase("master_low_voice", " · master · ", true)]
        public void HubEnter_SpeaksInTheAddress_AndTheFourthTierIsLow(string address, string label, bool low)
        {
            var voice = new CrowVoice(Pack);

            var line = voice.Observe(Input(address));

            Assert.IsNotNull(line);
            StringAssert.StartsWith("[PH] hub_enter", line.Text);
            StringAssert.Contains(label, line.Text);
            Assert.AreEqual(low, line.Low);
        }

        [Test]
        public void LowVoice_SameTextAsMaster()
        {
            var master = new CrowVoice(Pack).Observe(Input("master"));
            var low = new CrowVoice(Pack).Observe(Input("master_low_voice"));

            Assert.AreEqual(master.Text, low.Text);
            Assert.IsFalse(master.Low);
            Assert.IsTrue(low.Low);
        }

        [Test]
        public void HubEnter_FiresOnce_PerOpening()
        {
            var voice = new CrowVoice(Pack);
            var first = voice.Observe(Input());
            for (var i = 0; i < 5; i++)
            {
                Assert.AreSame(first, voice.Observe(Input()), "her çizimde yeniden seçilmez");
            }

            Assert.AreEqual(1, voice.History.FiresOf(CrowVoice.HubEnter));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("efendim")]
        [TestCase("Master")]
        public void UnknownAddress_IsSilent(string address)
        {
            var voice = new CrowVoice(Pack);

            Assert.IsNull(voice.Observe(Input(address)));
            Assert.AreEqual(0, voice.History.FiresOf(CrowVoice.HubEnter), "tetiklenme sayılmaz");
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("5eed0f3a2c1b0d9")]
        [TestCase("5eed0f3a2c1b0d9eaa")]
        [TestCase("zzzzzzzzzzzzzzzz")]
        public void MissingSeed_IsSilent_AndTheEntryWaitsForAFreshState(string seed)
        {
            var voice = new CrowVoice(Pack);
            var stale = Input();
            stale.State.BarkSeed = seed;

            Assert.IsNull(voice.Observe(stale));

            Assert.IsNotNull(voice.Observe(Input()), "güncel durum gelince avlu girişi tetiklenir");
            Assert.AreEqual(1, voice.History.FiresOf(CrowVoice.HubEnter));
        }

        [Test]
        public void NoContent_IsSilent()
        {
            Assert.IsNull(new CrowVoice(null).Observe(Input()));
            Assert.IsNull(new CrowVoice(Pack).Observe(new YardInput()));
        }

        // ---- Seferden dönüş ----

        [Test]
        public void ExpeditionReturn_IsSpokenByTheReport_NotTheBalloon()
        {
            var voice = new CrowVoice(Pack);
            var hub = voice.Observe(Input());

            // F3-05: toplama yanıtı balonu değiştirmez; satır dönüş raporunun başında (SpeakReturn).
            Assert.AreSame(hub, voice.Observe(Returned(50, new CollectedView { Kind = Values.Ordinary, Returned = new List<HeroReturnView>() })));
            Assert.AreEqual(0, voice.History.FiresOf(CrowVoice.ExpeditionReturn));

            var report = new ReturnReport { Collected = new CollectedView { Kind = Values.Ordinary, Returned = new List<HeroReturnView>() } };
            var back = voice.SpeakReturn(report, Input());
            Assert.IsNotNull(back);
            Assert.IsTrue(back.Text.StartsWith("[PH] expedition_return", StringComparison.Ordinal) || back.Text == "Kahramanların döndü. Biri dönmedi.",
                back.Text);
            Assert.AreSame(hub, voice.Current, "balon aynı kalır");
            Assert.AreEqual(1, voice.History.FiresOf(CrowVoice.ExpeditionReturn));
        }

        [Test]
        public void ExpeditionReturn_InTheFirstState_CountsAsTheEntry()
        {
            var voice = new CrowVoice(Pack);

            voice.Observe(Returned(50, new CollectedView { Kind = Values.Ordinary }));
            voice.Observe(Returned(50, new CollectedView { Kind = Values.Ordinary }));

            Assert.AreEqual(1, voice.History.FiresOf(CrowVoice.HubEnter));
            Assert.AreEqual(0, voice.History.FiresOf(CrowVoice.ExpeditionReturn));
        }

        [Test]
        public void ExpeditionReturnFacts_ComeFromTheCollectResponse()
        {
            var collected = new CollectedView
            {
                Kind = Values.DeepKind, Fallen = YardDemo.Kaan,
                Returned = new List<HeroReturnView>
                {
                    new HeroReturnView { Hero = YardDemo.Aybike, Status = Values.Wounded },
                    new HeroReturnView { Hero = YardDemo.Tolun, Status = Values.Alive },
                },
            };

            var facts = CrowVoice.Facts(Input().State, YardModelsTests.Content, collected);

            Assert.AreEqual(1, facts[BarkConditions.Deep]);
            Assert.AreEqual(1, facts[BarkConditions.Wounded]);
            Assert.AreEqual(1, facts[BarkConditions.Fallen]);
            Assert.AreEqual(1, facts[BarkConditions.Layer]);
            Assert.AreEqual(1, facts[BarkConditions.Descents], "ilk iniş 1");
            CollectionAssert.IsSubsetOf(facts.Keys, BarkConditions.FactKeys);
        }

        [Test]
        public void HubEnterFacts_ComeFromTheState()
        {
            var facts = CrowVoice.Facts(Input().State, YardModelsTests.Content, null);

            Assert.AreEqual(1, facts[BarkConditions.Wounded], "Tolun yaralı");
            Assert.AreEqual(0, facts[BarkConditions.Fallen]);
            Assert.IsFalse(facts.ContainsKey(BarkConditions.Deep));
            CollectionAssert.IsSubsetOf(facts.Keys, BarkConditions.FactKeys);
        }

        // ---- Belirlenimcilik ve geçmiş ----

        [Test]
        public void SameSeedAndHistory_GiveTheSameLine()
        {
            var a = new CrowVoice(Pack).Observe(Input());
            var b = new CrowVoice(Pack).Observe(Input());

            Assert.AreEqual(a.Text, b.Text);
        }

        [Test]
        public void History_IsKeptOnTheDevice_AndContinuesOnTheNextOpening()
        {
            var cache = new BarkCache(_directory, "test");
            var lines = new List<string>();
            for (var opening = 0; opening < 4; opening++)
            {
                var input = Input();
                input.ServerNow = YardDemo.Now.AddMinutes(opening);
                lines.Add(new CrowVoice(Pack, cache, () => Account).Observe(input).Text);
            }

            var history = cache.Load(Account);
            Assert.AreEqual(4, history.FiresOf(CrowVoice.HubEnter));

            // Bekleme: on_hub_enter satırları 2 tetiklenme bekler; art arda üç açılışta aynı satır çıkmaz.
            for (var i = 2; i < lines.Count; i++)
            {
                Assert.AreEqual(3, new[] { lines[i], lines[i - 1], lines[i - 2] }.Distinct().Count(), string.Join(" | ", lines));
            }

            // Önbelleksiz ses her açılışta sıfırdan başlar: hep ilk satırı seçer.
            var fresh = Enumerable.Range(0, 3).Select(_ => new CrowVoice(Pack).Observe(Input()).Text).Distinct().ToList();
            Assert.AreEqual(1, fresh.Count);
            Assert.AreEqual(lines[0], fresh[0]);
        }

        [Test]
        public void NoAccount_KeepsTheHistoryInMemoryOnly()
        {
            var cache = new BarkCache(_directory, "test");

            Assert.IsNotNull(new CrowVoice(Pack, cache, () => null).Observe(Input()));
            Assert.IsFalse(File.Exists(cache.FilePath));
        }
    }
}
