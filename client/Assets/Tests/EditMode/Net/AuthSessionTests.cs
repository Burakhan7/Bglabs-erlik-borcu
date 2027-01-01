using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace ErlikBorcu.Client.Tests.Net
{
    /// <summary>Oturum (F3-01 › Kimlik): tek uçuş yenileme, 401 → yenile → tekrar, yenileme reddi → oturum sıfırlanır.</summary>
    public class AuthSessionTests
    {
        [Test]
        public void ConcurrentRequestsRejectedWith401_WaitForASingleRefresh()
        {
            // Beş istek eski jetonla 401 alır; yenileme, beşi de 401'i görene kadar bekletilir. Tek yenileme gitmeli.
            var all401 = new TaskCompletionSource<bool>();
            var rejected = 0;
            using (var rig = new Rig(call =>
                   {
                       switch (call.Path)
                       {
                           case "/auth/refresh":
                               return all401.Task.ContinueWith(_ => new HttpResult(200, Bodies.Tokens("new", "refresh-1").ToString(), null));
                           case "/me" when call.BearerToken == "new":
                               return FakeHttp.Json(200, new JObject { ["account_id"] = Bodies.Account.ToString() });
                           default:
                               if (Interlocked.Increment(ref rejected) == 5)
                               {
                                   all401.SetResult(true);
                               }

                               return FakeHttp.Empty(401);
                       }
                   }))
            {
                Async.Run(async () =>
                {
                    // Önce bir jeton al (giriş), sonra sunucu onu reddetmeye başlasın.
                    rig.Http.Handler = WithLogin(rig.Http.Handler, "old");
                    Assert.IsTrue((await rig.Auth.EnsureTokenAsync(CancellationToken.None)).Ok);
                    var baseline = rig.Http.Count("/auth/refresh");

                    var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => rig.Api.MeAsync(CancellationToken.None)));

                    Assert.IsTrue(responses.All(r => r.Ok), string.Join(", ", responses.Select(r => r.Outcome)));
                    Assert.AreEqual(baseline + 1, rig.Http.Count("/auth/refresh"), "aynı anda tek yenileme isteği uçmalı");
                    Assert.AreEqual("refresh-1", rig.Secrets.Get("erlik.test.refresh_token"), "dönen yenileme jetonu hemen saklanır");
                    Assert.AreEqual(10, rig.Http.Count("/me"));
                });
            }
        }

        [Test]
        public void TokenExpiringByTheServersClock_IsRenewedOnce_BeforeConcurrentRequests()
        {
            var release = new TaskCompletionSource<bool>();
            using (var rig = new Rig(call => call.Path == "/auth/refresh"
                       ? release.Task.ContinueWith(_ => new HttpResult(200, Bodies.Tokens("fresh", "refresh-2", Bodies.T0.AddMinutes(40)).ToString(), null))
                       : FakeHttp.Json(200, Bodies.Sync(1))))
            {
                Async.Run(async () =>
                {
                    // Sunucu saati biliniyor ve jetonun süresi 20 saniye sonra doluyor (önceden yenileme eşiği 30 saniye).
                    rig.Http.Handler = WithLogin(rig.Http.Handler, "soon", Bodies.T0.AddSeconds(20));
                    rig.Clock.Observe(Bodies.T0);
                    Assert.IsTrue((await rig.Auth.EnsureTokenAsync(CancellationToken.None)).Ok);
                    var refreshes = rig.Http.Count("/auth/refresh");

                    var waiting = Enumerable.Range(0, 4).Select(_ => rig.Auth.EnsureTokenAsync(CancellationToken.None)).ToArray();
                    release.SetResult(true);
                    var tokens = await Task.WhenAll(waiting);

                    Assert.IsTrue(tokens.All(t => t.Ok && t.Token == "fresh"));
                    Assert.AreEqual(refreshes + 1, rig.Http.Count("/auth/refresh"));
                });
            }
        }

        [Test]
        public void Unauthorized_RenewsOnce_AndRepeatsTheRequestOnce()
        {
            using (var rig = new Rig(call =>
                   {
                       if (call.Path == "/auth/refresh")
                       {
                           return FakeHttp.Json(200, Bodies.Tokens("t2", "refresh-1"));
                       }

                       return call.BearerToken == "t2" ? FakeHttp.Json(200, Bodies.Sync(3)) : FakeHttp.Empty(401);
                   }))
            {
                Async.Run(async () =>
                {
                    var sync = await rig.Client.SyncAsync(null, CancellationToken.None);

                    Assert.AreEqual(ApiOutcome.Ok, sync.Outcome, sync.Message);
                    Assert.AreEqual(3, rig.Client.State.StateVersion);
                    // İlk istekte jeton yok → yenileme; ardından /sync. Sonra sunucu jetonu reddedince bir yenileme, bir tekrar.
                    var paths = rig.Http.Calls.Select(c => c.Path + ":" + (c.BearerToken ?? "-")).ToList();
                    CollectionAssert.AreEqual(new[] { "/auth/refresh:-", "/sync:t2" }, paths);

                    rig.Http.Handler = call => call.Path == "/auth/refresh"
                        ? FakeHttp.Json(200, Bodies.Tokens("t3", "refresh-2"))
                        : call.BearerToken == "t3" ? FakeHttp.Json(200, Bodies.Sync(4)) : FakeHttp.Empty(401);
                    var again = await rig.Client.SyncAsync(null, CancellationToken.None);

                    Assert.AreEqual(ApiOutcome.Ok, again.Outcome, again.Message);
                    CollectionAssert.AreEqual(new[] { "/auth/refresh:-", "/sync:t2", "/sync:t2", "/auth/refresh:-", "/sync:t3" },
                        rig.Http.Calls.Select(c => c.Path + ":" + (c.BearerToken ?? "-")).ToList());
                });
            }
        }

        [Test]
        public void RejectedRefresh_ResetsTheSession_TellsTheUser_AndDoesNotRepeatTheRequest()
        {
            using (var rig = new Rig(call => call.Path == "/auth/refresh" ? FakeHttp.Json(401, Bodies.Error("invalid_refresh_token")) : FakeHttp.Empty(401)))
            {
                string told = null;
                rig.Client.Notice += m => told = m;
                Async.Run(async () =>
                {
                    rig.Http.Handler = WithLogin(rig.Http.Handler, "t1");
                    Assert.IsTrue((await rig.Auth.EnsureTokenAsync(CancellationToken.None)).Ok);
                    rig.Http.Handler = call => call.Path == "/auth/refresh" ? FakeHttp.Json(401, Bodies.Error("invalid_refresh_token")) : FakeHttp.Empty(401);
                    var before = rig.Http.Calls.Count;

                    var me = await rig.Api.MeAsync(CancellationToken.None);

                    Assert.AreEqual(ApiOutcome.AuthFailed, me.Outcome);
                    Assert.AreEqual(AuthFailure.SessionReset, me.AuthFailure);
                    CollectionAssert.AreEqual(new[] { "/me", "/auth/refresh" }, rig.Http.Calls.Skip(before).Select(c => c.Path).ToList(),
                        "istek yenileme reddinden sonra tekrarlanmaz");
                    Assert.IsNull(rig.Secrets.Get("erlik.test.refresh_token"), "reddedilen yenileme jetonu silinir");
                    Assert.IsFalse(rig.Auth.HasAccessToken);
                    Assert.IsTrue(rig.Auth.HasAccount, "hesap kaybolmaz: kurulum sırrı durur");
                    StringAssert.Contains("oturum sıfırlandı", told);

                    // Sonraki istek kurulum sırrıyla yeni oturum açar.
                    rig.Http.Handler = call => call.Path == "/auth/login"
                        ? FakeHttp.Json(200, Bodies.Tokens("t9", "refresh-9"))
                        : call.BearerToken == "t9" ? FakeHttp.Json(200, new JObject { ["account_id"] = Bodies.Account.ToString() }) : FakeHttp.Empty(401);
                    Assert.IsTrue((await rig.Api.MeAsync(CancellationToken.None)).Ok);
                    var login = rig.Http.Calls.Last(c => c.Path == "/auth/login");
                    StringAssert.Contains(Rig.InstallSecret, login.Body);
                });
            }
        }

        [Test]
        public void NetworkFailureWhileRefreshing_KeepsTheSession()
        {
            using (var rig = new Rig(call => call.Path == "/auth/refresh" ? FakeHttp.Down() : FakeHttp.Empty(401)))
            {
                Async.Run(async () =>
                {
                    var me = await rig.Api.MeAsync(CancellationToken.None);

                    Assert.AreEqual(ApiOutcome.NetworkError, me.Outcome);
                    Assert.AreEqual("refresh-0", rig.Secrets.Get("erlik.test.refresh_token"));
                });
            }
        }

        [Test]
        public void GuestAccount_StoresTheSecretOnlyInTheSecretStore()
        {
            using (var rig = new Rig(call => call.Path == "/auth/guest" ? FakeHttp.Json(201, Bodies.Tokens("g1", "refresh-g")) : FakeHttp.Json(200, Bodies.Sync(1)),
                       withAccount: false))
            {
                Async.Run(async () =>
                {
                    Assert.IsFalse(rig.Auth.HasAccount);
                    var sync = await rig.Client.CreateGuestAsync("Er", false, CancellationToken.None);

                    Assert.AreEqual(ApiOutcome.Ok, sync.Outcome, sync.Message);
                    var guest = JObject.Parse(rig.Http.Calls[0].Body);
                    var secret = guest.Value<string>("install_secret");
                    Assert.AreEqual(43, secret.Length, "32 bayt base64url");
                    Assert.AreEqual(secret, rig.Secrets.Get("erlik.test.install_secret"));
                    Assert.AreEqual(Bodies.Account, rig.Auth.AccountId);
                    Assert.AreEqual("Er", JObject.Parse(rig.Http.Calls[1].Body).Value<string>("heir_name"));

                    var again = await rig.Client.CreateGuestAsync("Er", false, CancellationToken.None);
                    Assert.AreEqual(ApiOutcome.Rejected, again.Outcome, "hesap varken ikinci hesap yalnızca açık onayla");
                });
            }
        }

        /// <summary>İlk jetonu giriş (kurulum sırrıyla değil, yenilemeyle) veren sarmalayıcı: yenileme bir kez <paramref name="token"/> verir.</summary>
        private static System.Func<HttpCall, Task<HttpResult>> WithLogin(System.Func<HttpCall, Task<HttpResult>> next, string token,
            System.DateTimeOffset? expires = null)
        {
            var used = 0;
            return call => call.Path == "/auth/refresh" && Interlocked.Exchange(ref used, 1) == 0
                ? FakeHttp.Json(200, Bodies.Tokens(token, "refresh-first", expires))
                : next(call);
        }
    }
}
