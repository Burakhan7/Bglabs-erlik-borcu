using System;
using System.IO;
using System.Linq;
using System.Threading;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace ErlikBorcu.Client.Tests.Net
{
    /// <summary>
    /// Dönüş raporu (F3-05): toplama yanıtı gelince rapor yazılır; oyuncu kapatınca görüldü sayılır. Uygulama raporu göstermeden
    /// kapanırsa bir sonraki açılışta (yeni istemci, aynı dosya) yine gelir; kapatılmış rapor bir daha kendiliğinden gelmez.
    /// </summary>
    public class ReturnReportTests
    {
        private static readonly Guid Hero = new Guid("aaaaaaaa-0000-0000-0000-000000000001");

        private static JObject WithExpedition(JObject body)
        {
            body["queues"][0]["expedition"] = new JObject
            {
                ["layer"] = "kat_0001", ["team"] = new JArray(Hero.ToString()), ["duration_minutes"] = 1440, ["minutes_elapsed"] = 1440,
                ["finished"] = true, ["defeated"] = false, ["depth"] = 4200, ["kills"] = 30, ["embers"] = 300, ["loot"] = new JArray(),
            };
            return body;
        }

        private static JObject Collected(long version, string kind)
        {
            var body = Bodies.Sync(version);
            body["collected"] = new JObject
            {
                ["kind"] = kind, ["queue_index"] = kind == Values.DeepKind ? null : (JToken)0, ["defeated"] = false, ["embers"] = 300,
                ["items"] = new JArray(new JObject
                {
                    ["id"] = Guid.NewGuid().ToString(), ["item"] = null, ["slot"] = "ring", ["rarity"] = "common", ["affixes"] = new JArray(),
                    ["set"] = null, ["equipped_hero"] = null, ["heirloom"] = false,
                    ["trace"] = new JObject { ["kind"] = "ancestor", ["ancestor"] = null, ["erlik_generation"] = 1, ["hero"] = null, ["read"] = false },
                }),
                ["returned"] = new JArray(new JObject { ["hero"] = Hero.ToString(), ["status"] = "wounded" }),
                ["fallen"] = null,
            };
            return body;
        }

        private static Rig Server(string kind = Values.Ordinary)
        {
            var version = 5L;
            return new Rig(call =>
            {
                switch (call.Path)
                {
                    case "/auth/refresh":
                        return FakeHttp.Json(200, Bodies.Tokens("t", "r1"));
                    case "/sync":
                        return FakeHttp.Json(200, WithExpedition(Bodies.Sync(version)));
                    case "/expeditions/collect":
                        version++;
                        return FakeHttp.Json(200, Collected(version, kind));
                    default:
                        return FakeHttp.Json(404, Bodies.Error("not_found"));
                }
            });
        }

        [Test]
        public void CollectResponse_WritesAnUnseenReport_WithTheLayerAndNames()
        {
            using (var rig = Server())
            {
                var client = new GameClient(rig.Api, rig.Cache, rig.Clock, rig.Delay, new ReportStore(rig.Directory, "test"));
                Async.Run(async () =>
                {
                    Assert.IsTrue((await client.SyncAsync(null, CancellationToken.None)).Ok);
                    Assert.IsTrue((await client.CollectOrdinaryAsync(0, CancellationToken.None)).Ok);
                });

                var report = client.Reports.Unseen;
                Assert.IsNotNull(report);
                Assert.AreEqual("kat_0001", report.Layer, "kat toplamadan önceki durumdan");
                Assert.AreEqual("Maren", report.Heroes.Single().Name);
                Assert.AreEqual(300, report.Collected.Embers);
                Assert.AreEqual(1, report.Collected.Items.Single().Trace.ErlikGeneration);
                Assert.IsFalse(report.Seen);
            }
        }

        [Test]
        public void Report_ClosedUnseen_ComesBackOnTheNextLaunch_ButNotOnceSeen()
        {
            using (var rig = Server())
            {
                var store = new ReportStore(rig.Directory, "test");
                var client = new GameClient(rig.Api, rig.Cache, rig.Clock, rig.Delay, store);
                Async.Run(async () =>
                {
                    await client.SyncAsync(null, CancellationToken.None);
                    await client.CollectOrdinaryAsync(0, CancellationToken.None);
                });
                var id = client.Reports.Unseen.Id;

                // Uygulama raporu göstermeden kapandı: yeni açılışta aynı dosyadan yine gelir.
                var relaunched = new ReturnReports(new ReportStore(rig.Directory, "test"), () => Bodies.Account);
                Assert.AreEqual(id, relaunched.Unseen?.Id);

                relaunched.SetCrow(id, "[PH] sen yokken", false);
                relaunched.MarkSeen(id);
                var again = new ReturnReports(new ReportStore(rig.Directory, "test"), () => Bodies.Account);
                Assert.IsNull(again.Unseen, "görülen rapor bir daha kendiliğinden gelmez");
                Assert.AreEqual(1, again.All.Count, "Defter/Kuşam'dan açılır");
                Assert.AreEqual("[PH] sen yokken", again.Find(id).Crow, "Crow'un satırı raporla kalır");
            }
        }

        [Test]
        public void SameCollect_RepeatedByRequestId_WritesOneReport()
        {
            var reports = new ReturnReports(null, () => null);
            var report = new ReturnReport { Id = Guid.NewGuid(), Collected = new CollectedView { Kind = Values.Ordinary } };

            reports.Add(report);
            reports.Add(new ReturnReport { Id = report.Id, Collected = new CollectedView { Kind = Values.Ordinary } });

            Assert.AreEqual(1, reports.All.Count);
        }

        [Test]
        public void TutorialCollect_IsTheIntrosScene_NotAReport()
        {
            using (var rig = Server("tutorial"))
            {
                var client = new GameClient(rig.Api, rig.Cache, rig.Clock, rig.Delay, new ReportStore(rig.Directory, "test"));
                Async.Run(async () =>
                {
                    await client.SyncAsync(null, CancellationToken.None);
                    await client.CollectOrdinaryAsync(0, CancellationToken.None);
                });

                Assert.AreEqual(0, client.Reports.All.Count);
            }
        }

        [Test]
        public void Store_KeepsTheLastTen_AndIgnoresAnotherAccount()
        {
            var directory = Path.Combine(Path.GetTempPath(), "erlik-reports-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new ReportStore(directory, "test");
                var reports = new ReturnReports(store, () => Bodies.Account);
                for (var i = 0; i < ReportStore.Keep + 3; i++)
                {
                    reports.Add(new ReturnReport { Id = Guid.NewGuid(), StateVersion = i, Collected = new CollectedView { Kind = Values.Ordinary } });
                }

                var loaded = store.Load(Bodies.Account);
                Assert.AreEqual(ReportStore.Keep, loaded.Count);
                Assert.AreEqual(3, loaded.First().StateVersion, "eskiler düşer");
                Assert.AreEqual(0, store.Load(Guid.NewGuid()).Count);
                Assert.AreEqual("başka hesabın raporları", store.LastDiscardReason);
                Assert.IsFalse(File.Exists(store.FilePath), "başka hesabın dosyası silinir");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        [Test]
        public void ReportFile_HasNoBlackeningKey()
        {
            var directory = Path.Combine(Path.GetTempPath(), "erlik-reports-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new ReportStore(directory, "test");
                store.Save(Bodies.Account, new[]
                {
                    new ReturnReport { Id = Guid.NewGuid(), Collected = new CollectedView { Kind = Values.DeepKind, Fallen = Hero }, Crow = "satır" },
                });

                CollectionAssert.IsEmpty(PrivacyGuard.Violations(JToken.Parse(File.ReadAllText(store.FilePath))));
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }
    }
}
