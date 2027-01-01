using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace ErlikBorcu.Client.Tests.Net
{
    /// <summary>Katman ve gizlilik kuralları (F3-01): istemci sözleşmesinde Karalık alanı yok, ağ katmanı Unity'siz, cihaz saati yok.</summary>
    public class ClientRulesTests
    {
        private static readonly Regex Forbidden = new Regex("kara|black|dark", RegexOptions.IgnoreCase);

        [Test]
        public void ContractTypes_HaveNoBlackeningMember()
        {
            var types = typeof(SyncResponse).Assembly.GetTypes().Where(t => t.Namespace == typeof(SyncResponse).Namespace).ToList();
            Assert.Greater(types.Count, 20);
            var offenders = types.SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => t.Name + "." + p.Name))
                .Concat(types.Select(t => t.Name))
                .Where(n => Forbidden.IsMatch(n))
                .ToList();

            CollectionAssert.IsEmpty(offenders);
        }

        [Test]
        public void SerializedRootCarriesTheCrowAddressAndMirrorFace()
        {
            var json = JObject.Parse(ErlikJson.Serialize(new SyncResponse { CrowAddress = "er", MirrorFace = "own_face" }));

            Assert.AreEqual("er", json.Value<string>("crow_address"));
            Assert.AreEqual("own_face", json.Value<string>("mirror_face"));
        }

        [Test]
        public void PrivacyGuard_FindsTheFieldAtAnyDepth_IgnoringCase()
        {
            var body = JObject.Parse("{\"heroes\":[{\"id\":\"x\",\"items\":[{\"BlackValue\":1}]}],\"ok\":{\"karalik_level\":2},\"text\":\"kara değer adı değil\"}");

            CollectionAssert.AreEquivalent(new[] { "$.heroes[0].items[0].BlackValue", "$.ok.karalik_level" }, PrivacyGuard.Violations(body).ToList());
            CollectionAssert.IsEmpty(PrivacyGuard.Violations(Bodies.Sync(1)));
        }

        [Test]
        public void NetLayer_UsesNeitherUnityNorTheDeviceClock()
        {
            var directory = NetSources();
            var files = Directory.GetFiles(directory, "*.cs", SearchOption.AllDirectories);
            Assert.Greater(files.Length, 5);
            foreach (var file in files)
            {
                var text = File.ReadAllText(file);
                StringAssert.DoesNotContain("UnityEngine", text, file);
                StringAssert.DoesNotContain("ErlikBorcu.Server", text, file);
                Assert.IsFalse(Regex.IsMatch(text, @"DateTime(Offset)?\.(Now|UtcNow|Today)"), file + ": cihaz saati");
                Assert.IsFalse(text.Contains("System.Reflection"), file + ": yansıma yok");
            }
        }

        [Test]
        public void OnlineLayer_NeverReadsTheDeviceClockEither()
        {
            var online = Path.Combine(Path.GetDirectoryName(NetSources()), "Online");
            foreach (var file in Directory.GetFiles(online, "*.cs"))
            {
                Assert.IsFalse(Regex.IsMatch(File.ReadAllText(file), @"DateTime(Offset)?\.(Now|UtcNow|Today)|Time\.realtimeSinceStartup"), file);
            }
        }

        [Test]
        public void InsecureHttp_IsAllowedOnlyInDevelopmentBuilds()
        {
            var settings = File.ReadAllText(Path.Combine(ClientRoot(), "ProjectSettings", "ProjectSettings.asset"));

            StringAssert.Contains("insecureHttpOption: 1", settings, "1 = DevelopmentOnly");
        }

        [Test]
        public void StagingUrl_IsNeverCommitted()
        {
            var root = ClientRoot();
            Assert.IsFalse(File.Exists(Path.Combine(root, "Assets", "Resources", "ErlikServer.json")),
                "staging adresi yalnızca derleme sırasında yazılır ve sonra silinir");
            var ignore = File.ReadAllText(Path.Combine(Path.GetDirectoryName(root), ".gitignore"));
            StringAssert.Contains("client/Assets/Resources/ErlikServer.json", ignore);
        }

        /// <summary>client/Assets/Scripts/Net (editörde ve .NET test koşucusunda aynı yol).</summary>
        private static string NetSources() => Path.Combine(ClientRoot(), "Assets", "Scripts", "Net");

        private static string ClientRoot()
        {
            var dir = new DirectoryInfo(Environment.GetEnvironmentVariable("ERLIK_CLIENT_ROOT") ?? Directory.GetCurrentDirectory());
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets", "Scripts", "Net")))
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
