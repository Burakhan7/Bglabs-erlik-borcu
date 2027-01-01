using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace ErlikBorcu.Client.Tests.Net
{
    /// <summary>Eylemler (F3-01 › API istemcisi): 409 → sync, ağ hatasında aynı istek kimliği, çevrimdışıyken eylemler kapalı.</summary>
    public class GameClientTests
    {
        private static readonly Guid Hero = new Guid("aaaaaaaa-0000-0000-0000-000000000001");

        [Test]
        public void StaleStateVersion_SyncsFirst_TellsTheUser_AndDoesNotRepeatTheAction()
        {
            var version = 5L;
            using (var rig = new Rig(call =>
                   {
                       switch (call.Path)
                       {
                           case "/auth/refresh":
                               return FakeHttp.Json(200, Bodies.Tokens("t", "r1"));
                           case "/sync":
                               return FakeHttp.Json(200, Bodies.Sync(version));
                           default:
                               return FakeHttp.Json(409, Bodies.Error("stale_state_version", 7));
                       }
                   }))
            {
                string told = null;
                rig.Client.Notice += m => told = m;
                Async.Run(async () =>
                {
                    Assert.IsTrue((await rig.Client.SyncAsync(null, CancellationToken.None)).Ok);
                    version = 7;

                    var start = await rig.Client.StartOrdinaryAsync(0, new[] { Hero }, "layer_01", 120, CancellationToken.None);

                    Assert.AreEqual(ApiOutcome.StaleStateSynced, start.Outcome);
                    Assert.AreEqual(1, rig.Http.Count("/expeditions/ordinary/start"), "eylem körlemesine tekrarlanmaz");
                    var last = rig.Http.Calls.Last();
                    Assert.AreEqual("/sync", last.Path, "409'dan sonra önce sync");
                    Assert.AreEqual(7, rig.Client.State.StateVersion);
                    StringAssert.Contains("güncellendi", told);
                    Assert.IsNull(rig.Client.Pending, "ret kesin yanıttır; bekleyen eylem kalmaz");
                });
            }
        }

        [Test]
        public void NetworkFailure_RetriesWithTheSameRequestIdAndBody()
        {
            var failures = 2;
            using (var rig = new Rig(call =>
                   {
                       switch (call.Path)
                       {
                           case "/auth/refresh":
                               return FakeHttp.Json(200, Bodies.Tokens("t", "r1"));
                           case "/sync":
                               return FakeHttp.Json(200, Bodies.Sync(5));
                           default:
                               return Interlocked.Decrement(ref failures) >= 0 ? FakeHttp.Down() : FakeHttp.Json(200, Bodies.Sync(6));
                       }
                   }))
            {
                Async.Run(async () =>
                {
                    Assert.IsTrue((await rig.Client.SyncAsync(null, CancellationToken.None)).Ok);

                    var start = await rig.Client.StartOrdinaryAsync(0, new[] { Hero }, "layer_01", 120, CancellationToken.None);

                    Assert.AreEqual(ApiOutcome.Ok, start.Outcome, start.Message);
                    Assert.AreEqual(3, start.Attempts);
                    var sent = rig.Http.Calls.Where(c => c.Path == "/expeditions/ordinary/start").ToList();
                    Assert.AreEqual(3, sent.Count);
                    Assert.AreEqual(1, sent.Select(c => c.Body).Distinct().Count(), "aynı gövde");
                    var ids = sent.Select(c => JObject.Parse(c.Body).Value<string>("request_id")).Distinct().ToList();
                    Assert.AreEqual(1, ids.Count, "aynı istek kimliği");
                    Assert.AreEqual(start.RequestId.ToString(), ids[0]);
                    Assert.AreEqual(5, JObject.Parse(sent[0].Body).Value<long>("state_version"));
                    CollectionAssert.AreEqual(GameClient.RetryDelays, rig.Delay.Waits);
                    Assert.AreEqual(6, rig.Client.State.StateVersion);
                });
            }
        }

        [Test]
        public void ActionWithNoAnswer_StaysPending_AndManualRetryUsesTheSameRequestId()
        {
            var down = true;
            using (var rig = new Rig(call =>
                   {
                       switch (call.Path)
                       {
                           case "/auth/refresh":
                               return FakeHttp.Json(200, Bodies.Tokens("t", "r1"));
                           case "/sync":
                               return FakeHttp.Json(200, Bodies.Sync(5));
                           default:
                               return down ? FakeHttp.Down() : FakeHttp.Json(200, Bodies.Sync(6));
                       }
                   }))
            {
                Async.Run(async () =>
                {
                    Assert.IsTrue((await rig.Client.SyncAsync(null, CancellationToken.None)).Ok);

                    var first = await rig.Client.CollectOrdinaryAsync(0, CancellationToken.None);

                    Assert.AreEqual(ApiOutcome.NetworkError, first.Outcome);
                    Assert.IsNotNull(rig.Client.Pending);
                    Assert.IsTrue(rig.Client.Offline);
                    Assert.IsFalse(rig.Client.CanAct, "çevrimdışıyken eylemler kapalı");
                    var blocked = await rig.Client.MeltAsync(Guid.NewGuid(), CancellationToken.None);
                    Assert.AreEqual(ApiOutcome.ActionsDisabled, blocked.Outcome);
                    Assert.AreEqual(0, rig.Http.Count("/inventory/melt"));

                    down = false;
                    var retried = await rig.Client.RetryPendingAsync(CancellationToken.None);

                    Assert.AreEqual(ApiOutcome.Ok, retried.Outcome);
                    Assert.AreEqual(first.RequestId, retried.RequestId);
                    var ids = rig.Http.Calls.Where(c => c.Path == "/expeditions/collect")
                        .Select(c => JObject.Parse(c.Body).Value<string>("request_id")).Distinct().ToList();
                    CollectionAssert.AreEqual(new[] { first.RequestId.ToString() }, ids);
                    Assert.IsNull(rig.Client.Pending);
                    Assert.IsTrue(rig.Client.CanAct);
                });
            }
        }

        [Test]
        public void EachNewAction_GetsANewRequestId()
        {
            using (var rig = new Rig(call => call.Path == "/auth/refresh" ? FakeHttp.Json(200, Bodies.Tokens("t", "r1")) : FakeHttp.Json(200, Bodies.Sync(5))))
            {
                Async.Run(async () =>
                {
                    await rig.Client.SyncAsync(null, CancellationToken.None);
                    var a = await rig.Client.CollectOrdinaryAsync(0, CancellationToken.None);
                    var b = await rig.Client.CollectOrdinaryAsync(0, CancellationToken.None);

                    Assert.AreNotEqual(a.RequestId, b.RequestId);
                    Assert.AreNotEqual(Guid.Empty, a.RequestId);
                });
            }
        }

        [Test]
        public void OnLaunch_TheCacheIsShownReadOnly_UntilTheServerAnswers()
        {
            var online = false;
            using (var rig = new Rig(call =>
                       !online ? FakeHttp.Down()
                       : call.Path == "/auth/refresh" ? FakeHttp.Json(200, Bodies.Tokens("t", "r1"))
                       : FakeHttp.Json(200, Bodies.Sync(9))))
            {
                rig.Cache.Save(Bodies.Account, Bodies.Sync(8), 8);
                Async.Run(async () =>
                {
                    Assert.IsTrue(rig.Client.LoadCache());
                    Assert.IsTrue(rig.Client.FromCache);
                    Assert.AreEqual(8, rig.Client.State.StateVersion);
                    Assert.IsFalse(rig.Client.CanAct, "önbellekten gelen durumla eylem yok");

                    var offline = await rig.Client.SyncAsync(null, CancellationToken.None);
                    Assert.AreEqual(ApiOutcome.NetworkError, offline.Outcome);
                    Assert.IsTrue(rig.Client.Offline);
                    Assert.AreEqual(8, rig.Client.State.StateVersion, "çevrimdışı: son durum kalır");
                    var start = await rig.Client.StartOrdinaryAsync(0, new[] { Hero }, "layer_01", 120, CancellationToken.None);
                    Assert.AreEqual(ApiOutcome.ActionsDisabled, start.Outcome);
                    Assert.AreEqual(0, rig.Http.Count("/expeditions/ordinary/start"));
                    Assert.AreEqual(8, rig.Cache.Load(Bodies.Account).State.StateVersion, "önbellek salt okunur: değişmez");

                    online = true;
                    var sync = await rig.Client.SyncAsync(null, CancellationToken.None);
                    Assert.IsTrue(sync.Ok, sync.Message);
                    Assert.AreEqual(8, JObject.Parse(rig.Http.Calls.Last(c => c.Path == "/sync").Body).Value<long>("state_version"),
                        "sync önbellekteki sürümle gider");
                    Assert.IsFalse(rig.Client.FromCache);
                    Assert.IsTrue(rig.Client.CanAct);
                    Assert.AreEqual(9, rig.Cache.Load(Bodies.Account).State.StateVersion);
                });
            }
        }

        [Test]
        public void SyncWithAStaleVersion_AsksAgainWithTheServersVersion()
        {
            using (var rig = new Rig(call =>
                   {
                       if (call.Path == "/auth/refresh")
                       {
                           return FakeHttp.Json(200, Bodies.Tokens("t", "r1"));
                       }

                       return JObject.Parse(call.Body).Value<long>("state_version") == 12
                           ? FakeHttp.Json(200, Bodies.Sync(12))
                           : FakeHttp.Json(409, Bodies.Error("stale_state_version", 12));
                   }))
            {
                Async.Run(async () =>
                {
                    var sync = await rig.Client.SyncAsync(null, CancellationToken.None);

                    Assert.IsTrue(sync.Ok, sync.Message);
                    Assert.AreEqual(2, rig.Http.Count("/sync"));
                });
            }
        }

        [Test]
        public void ResponseWithABlackeningField_IsRejected_AndNeverReachesTheCache()
        {
            using (var rig = new Rig(call =>
                   {
                       if (call.Path == "/auth/refresh")
                       {
                           return FakeHttp.Json(200, Bodies.Tokens("t", "r1"));
                       }

                       var body = Bodies.Sync(3);
                       ((JObject)body["generation"])["karalik"] = 41;
                       return FakeHttp.Json(200, body);
                   }))
            {
                Async.Run(async () =>
                {
                    var sync = await rig.Client.SyncAsync(null, CancellationToken.None);

                    Assert.AreEqual(ApiOutcome.InvalidResponse, sync.Outcome);
                    StringAssert.Contains("generation.karalik", sync.Message);
                    Assert.IsNull(sync.Json);
                    Assert.IsNull(rig.Client.State);
                    Assert.IsFalse(rig.Cache.Exists);
                });
            }
        }

        [Test]
        public void BossRejection_IsShownToTheUser()
        {
            var session = new Guid("bbbbbbbb-0000-0000-0000-000000000001");
            using (var rig = new Rig(call =>
                   {
                       if (call.Path == "/auth/refresh")
                       {
                           return FakeHttp.Json(200, Bodies.Tokens("t", "r1"));
                       }

                       var body = Bodies.Sync(4);
                       if (call.Path == "/boss/submit")
                       {
                           body["boss_result"] = new JObject
                           {
                               ["session"] = session.ToString(), ["status"] = "rejected", ["error"] = "hash_mismatch", ["error_index"] = null,
                               ["hash"] = null, ["embers"] = 0, ["items"] = new JArray(), ["returned"] = new JArray(), ["floor_cleared"] = false,
                           };
                       }

                       return FakeHttp.Json(200, body);
                   }))
            {
                string told = null;
                rig.Client.Notice += m => told = m;
                Async.Run(async () =>
                {
                    await rig.Client.SyncAsync(null, CancellationToken.None);
                    var play = new BossPlay(new[] { "0 attack 0", "1 attack 0" }, "victory", "00", 1);

                    var submit = await rig.Client.SubmitBossAsync(session, play, CancellationToken.None);

                    Assert.IsTrue(submit.Ok);
                    Assert.AreEqual(Values.Rejected, submit.Value.BossResult.Status);
                    Assert.AreEqual("hash_mismatch", submit.Value.BossResult.Error);
                    var sent = JObject.Parse(rig.Http.Calls.Last().Body);
                    CollectionAssert.AreEqual(new[] { "0 attack 0", "1 attack 0" }, sent["log"].Values<string>().ToList());
                    Assert.AreEqual("victory", sent.Value<string>("outcome"));
                    Assert.AreEqual(session.ToString(), sent.Value<string>("session_id"));
                    Assert.IsNull(told, "SubmitBossAsync yalnızca gönderir; ret iletisini PlayBossAsync söyler");
                });
            }
        }
    }
}
