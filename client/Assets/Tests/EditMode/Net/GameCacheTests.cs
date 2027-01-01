using System;
using System.IO;
using System.Linq;
using System.Threading;
using ErlikBorcu.Client.Net;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace ErlikBorcu.Client.Tests.Net
{
    /// <summary>Önbellek (F3-01 › Önbellek): biçim sürümü, hesap/ortam ayrımı, sır içermez, Karalık alanı yazılmaz.</summary>
    public class GameCacheTests
    {
        private string _directory;

        [SetUp]
        public void CreateDirectory() => _directory = Path.Combine(Path.GetTempPath(), "erlik-cache-tests-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void DeleteDirectory()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }

        [Test]
        public void SavedState_LoadsBackWithItsVersion()
        {
            var cache = new GameCache(_directory, "test");
            cache.Save(Bodies.Account, Bodies.Sync(14), 14);

            var loaded = cache.Load(Bodies.Account);

            Assert.IsNotNull(loaded, cache.LastDiscardReason);
            Assert.AreEqual(14, loaded.State.StateVersion);
            Assert.AreEqual("er", loaded.State.CrowAddress);
            Assert.IsTrue(JToken.DeepEquals(Bodies.Sync(14), loaded.Json));
            var file = JObject.Parse(File.ReadAllText(cache.FilePath));
            Assert.AreEqual(GameCache.FormatVersion, file.Value<int>("format_version"));
            Assert.AreEqual(14, file.Value<long>("state_version"));
            StringAssert.StartsWith(Path.GetFullPath(_directory), Path.GetFullPath(cache.FilePath));
        }

        [TestCase(0)]
        [TestCase(2)]
        [TestCase(null)]
        public void AnotherFormatVersion_IsDiscarded(int? version)
        {
            var cache = new GameCache(_directory, "test");
            cache.Save(Bodies.Account, Bodies.Sync(14), 14);
            var file = JObject.Parse(File.ReadAllText(cache.FilePath));
            if (version == null)
            {
                file.Remove("format_version");
            }
            else
            {
                file["format_version"] = version.Value;
            }

            File.WriteAllText(cache.FilePath, file.ToString());

            Assert.IsNull(cache.Load(Bodies.Account));
            StringAssert.Contains("biçim sürümü", cache.LastDiscardReason);
            Assert.IsFalse(File.Exists(cache.FilePath), "uyumsuz önbellek silinir");
        }

        [Test]
        public void AnotherAccountOrEnvironment_OrACorruptFile_IsDiscarded()
        {
            var cache = new GameCache(_directory, "test");
            cache.Save(Bodies.Account, Bodies.Sync(14), 14);
            Assert.IsNull(cache.Load(Guid.NewGuid()));
            StringAssert.Contains("başka hesabın", cache.LastDiscardReason);

            cache.Save(Bodies.Account, Bodies.Sync(14), 14);
            var file = JObject.Parse(File.ReadAllText(cache.FilePath));
            file["environment"] = "staging";
            File.WriteAllText(cache.FilePath, file.ToString());
            Assert.IsNull(cache.Load(Bodies.Account));

            cache.Save(Bodies.Account, Bodies.Sync(14), 14);
            file = JObject.Parse(File.ReadAllText(cache.FilePath));
            file["state_version"] = 15;
            File.WriteAllText(cache.FilePath, file.ToString());
            Assert.IsNull(cache.Load(Bodies.Account));

            File.WriteAllText(cache.FilePath, "{\"format_version\":1,");
            Assert.IsNull(cache.Load(Bodies.Account));
            StringAssert.Contains("okunamadı", cache.LastDiscardReason);
        }

        [Test]
        public void EnvironmentsKeepSeparateCaches()
        {
            var development = new GameCache(_directory, "development");
            var staging = new GameCache(_directory, "staging");
            development.Save(Bodies.Account, Bodies.Sync(3), 3);

            Assert.AreNotEqual(development.FilePath, staging.FilePath);
            Assert.IsNull(staging.Load(Bodies.Account));
            Assert.IsNotNull(development.Load(Bodies.Account));
        }

        [Test]
        public void BlackeningField_IsNeverWritten_AndATamperedFileIsDiscarded()
        {
            var cache = new GameCache(_directory, "test");
            var state = Bodies.Sync(3);
            state["dark_score"] = 9;
            Assert.Throws<ArgumentException>(() => cache.Save(Bodies.Account, state, 3));
            Assert.IsFalse(File.Exists(cache.FilePath));

            cache.Save(Bodies.Account, Bodies.Sync(3), 3);
            var file = JObject.Parse(File.ReadAllText(cache.FilePath));
            file["state"]["generation"]["Karalik"] = 1;
            File.WriteAllText(cache.FilePath, file.ToString());
            Assert.IsNull(cache.Load(Bodies.Account));
        }

        [Test]
        public void Cache_HoldsNoInstallSecretNorTokens_AfterAFullSession()
        {
            using (var rig = new Rig(call =>
                   {
                       switch (call.Path)
                       {
                           case "/auth/guest":
                               return FakeHttp.Json(201, Bodies.Tokens("access-guest-xyz", "refresh-guest-xyz"));
                           case "/auth/refresh":
                               return FakeHttp.Json(200, Bodies.Tokens("access-second-xyz", "refresh-second-xyz"));
                           default:
                               return call.BearerToken == "access-second-xyz" ? FakeHttp.Json(200, Bodies.Sync(2)) : FakeHttp.Empty(401);
                       }
                   }, withAccount: false))
            {
                Async.Run(async () =>
                {
                    var created = await rig.Client.CreateGuestAsync("Er", false, CancellationToken.None);
                    Assert.IsTrue(created.Ok, created.Message);
                });

                var text = File.ReadAllText(rig.Cache.FilePath);
                var secrets = rig.Secrets.Values.Values.ToList();
                CollectionAssert.Contains(secrets, "refresh-second-xyz");
                foreach (var secret in secrets.Where(s => s != Bodies.Account.ToString()))
                {
                    StringAssert.DoesNotContain(secret, text);
                }

                foreach (var token in new[] { "access-guest-xyz", "refresh-guest-xyz", "access-second-xyz", "refresh-second-xyz" })
                {
                    StringAssert.DoesNotContain(token, text);
                }

                var names = JObject.Parse(text).Descendants().OfType<JProperty>().Select(p => p.Name).ToList();
                Assert.IsFalse(names.Any(n => n.Contains("token") || n.Contains("secret")), string.Join(", ", names));
                Assert.AreEqual(1, Directory.GetFiles(rig.Directory, "*", SearchOption.AllDirectories).Length, "önbellek klasöründe yalnızca önbellek");
            }
        }
    }
}
