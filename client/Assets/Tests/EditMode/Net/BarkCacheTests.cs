using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Core.Barks;
using ErlikBorcu.Core.Content;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace ErlikBorcu.Client.Tests.Net
{
    /// <summary>Replik geçmişi (F3-03): cihazda, oyun önbelleğinin kurallarıyla (biçim sürümü, ortam ve hesap ayrımı).</summary>
    public class BarkCacheTests
    {
        private static readonly Guid Other = new Guid("00000000-0000-0000-0000-0000000000ff");

        private string _directory;

        [SetUp]
        public void CreateDirectory() => _directory = Path.Combine(Path.GetTempPath(), "erlik-bark-tests-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void DeleteDirectory()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }

        private static BarkHistory Sample() => new BarkHistory(
            new[] { new KeyValuePair<string, long>("on_hub_enter", 7), new KeyValuePair<string, long>("on_expedition_return", 2) },
            new[]
            {
                new KeyValuePair<BarkId, BarkShown>(new BarkId("rep_0004"), new BarkShown(6, 1_790_000_000)),
                new KeyValuePair<BarkId, BarkShown>(new BarkId("rep_0019"), new BarkShown(1, 1_790_000_500)),
            });

        [Test]
        public void SavedHistory_LoadsBack()
        {
            var cache = new BarkCache(_directory, "test");
            cache.Save(Bodies.Account, Sample());

            var loaded = cache.Load(Bodies.Account);

            Assert.IsNull(cache.LastDiscardReason);
            CollectionAssert.AreEquivalent(Sample().Triggers, loaded.Triggers);
            CollectionAssert.AreEquivalent(Sample().Shown, loaded.Shown);
            var file = JObject.Parse(File.ReadAllText(cache.FilePath));
            Assert.AreEqual(BarkCache.FormatVersion, file.Value<int>("format_version"));
            Assert.AreEqual(Path.Combine(_directory, "erlik-barks-test.json"), cache.FilePath);
        }

        [Test]
        public void File_HoldsOnlyTheHistory()
        {
            var cache = new BarkCache(_directory, "test");
            cache.Save(Bodies.Account, Sample());

            var file = JObject.Parse(File.ReadAllText(cache.FilePath));

            CollectionAssert.AreEquivalent(new[] { "format_version", "environment", "account_id", "triggers", "shown" },
                file.Properties().Select(p => p.Name));
            CollectionAssert.IsEmpty(PrivacyGuard.Violations(file));
        }

        [Test]
        public void MissingFile_IsAnEmptyHistory()
        {
            var loaded = new BarkCache(_directory, "test").Load(Bodies.Account);

            CollectionAssert.IsEmpty(loaded.Triggers);
            CollectionAssert.IsEmpty(loaded.Shown);
        }

        [Test]
        public void AnotherAccountOrEnvironment_IsDiscarded()
        {
            var cache = new BarkCache(_directory, "test");
            cache.Save(Bodies.Account, Sample());
            CollectionAssert.IsEmpty(cache.Load(Other).Triggers);
            StringAssert.Contains("hesab", cache.LastDiscardReason);
            Assert.IsFalse(File.Exists(cache.FilePath));

            cache.Save(Bodies.Account, Sample());
            var file = JObject.Parse(File.ReadAllText(cache.FilePath));
            file["environment"] = "production";
            File.WriteAllText(cache.FilePath, file.ToString());
            CollectionAssert.IsEmpty(cache.Load(Bodies.Account).Triggers);
            StringAssert.Contains("ortam", cache.LastDiscardReason);
        }

        [TestCase("{}")]
        [TestCase("[]")]
        [TestCase("not json")]
        [TestCase("{\"format_version\":2}")]
        [TestCase("{\"format_version\":1,\"environment\":\"test\",\"account_id\":\"ACCOUNT\",\"triggers\":{\"on_hub_enter\":-1},\"shown\":{}}")]
        [TestCase("{\"format_version\":1,\"environment\":\"test\",\"account_id\":\"ACCOUNT\",\"triggers\":{},\"shown\":{\"bad\":{\"trigger_index\":0,\"at\":0}}}")]
        [TestCase("{\"format_version\":1,\"environment\":\"test\",\"account_id\":\"ACCOUNT\",\"triggers\":{},\"shown\":{\"rep_0001\":{}}}")]
        public void BrokenFile_IsDiscarded(string text)
        {
            var cache = new BarkCache(_directory, "test");
            Directory.CreateDirectory(_directory);
            File.WriteAllText(cache.FilePath, text.Replace("ACCOUNT", Bodies.Account.ToString()));

            var loaded = cache.Load(Bodies.Account);

            CollectionAssert.IsEmpty(loaded.Triggers);
            Assert.IsNotNull(cache.LastDiscardReason);
            Assert.IsFalse(File.Exists(cache.FilePath));
        }
    }
}
