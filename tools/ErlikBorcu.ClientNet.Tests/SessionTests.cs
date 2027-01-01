using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ErlikBorcu.ClientNet.Tests
{
    /// <summary>
    /// Oturum gerçek sunucuya karşı (F3-01 › Kimlik). Sunucu aynı yenileme jetonunun ikinci kullanımını yeniden kullanım sayıp
    /// bütün aileyi iptal eder (F2-01); istemci bu yüzden aynı anda tek yenileme göndermeli.
    /// </summary>
    [Trait("Category", "Docker")]
    public sealed class SessionTests : ClientHarness
    {
        private const int Concurrent = 6;
        private readonly CancellationToken _ct = CancellationToken.None;

        [Fact]
        public async Task ExpiredTokenSeenBy401_ConcurrentRequestsShareOneRefresh_AndTheFamilySurvives()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");

            // Yalnızca sunucu saati ilerler: istemci jetonu geçerli sanıp gönderir, hepsi 401 alır.
            AdvanceServerOnly(TimeSpan.FromMinutes(16));
            var arrived = 0;
            var all = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Transport.Before = call =>
            {
                if (call.Path != "/me" || Transport.Count("/me") > Concurrent)
                {
                    return Task.CompletedTask;
                }

                if (Interlocked.Increment(ref arrived) == Concurrent)
                {
                    all.SetResult(true);
                }

                return all.Task;
            };

            var answers = await Task.WhenAll(Enumerable.Range(0, Concurrent).Select(_ => Task.Run(MeAsync)));

            Assert.All(answers, a => Assert.True(a.Ok, a.Outcome + " " + a.Status + " " + a.Message));
            Assert.Equal(1, Transport.Count("/auth/refresh"));
            Assert.Equal(2 * Concurrent, Transport.Count("/me"));

            // Aile iptal edilmedi: sonraki süre dolumunda dönen yenileme jetonu yine çalışır.
            AdvanceServerOnly(TimeSpan.FromMinutes(16));
            var later = await MeAsync();
            Assert.True(later.Ok, later.Outcome + " " + later.Message);
            Assert.Equal(2, Transport.Count("/auth/refresh"));
            Assert.Equal(0, Transport.Count("/auth/login"));
        }

        [Fact]
        public async Task TokenExpiringByTheServersClock_IsRenewedBeforeSending_Once()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            var meBefore = Transport.Count("/me");

            // İki saat birlikte ilerler: istemci jetonun dolduğunu sunucu saatine göre bilir ve göndermeden önce yeniler.
            AdvanceBoth(TimeSpan.FromMinutes(16));
            var answers = await Task.WhenAll(Enumerable.Range(0, Concurrent).Select(_ => Task.Run(MeAsync)));

            Assert.All(answers, a => Assert.True(a.Ok, a.Message));
            Assert.Equal(1, Transport.Count("/auth/refresh"));
            Assert.Equal(meBefore + Concurrent, Transport.Count("/me"));
        }

        [Fact]
        public async Task RefreshTokenUsedElsewhere_ResetsTheSession_TellsTheUser_AndTheInstallSecretLogsBackIn()
        {
            var notices = new List<string>();
            Game.Notice += notices.Add;
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");

            // Aynı yenileme jetonu başka bir yerden kullanılır (sızdı, kopyalandı): sunucu jetonu döndürür. İstemcinin elindeki
            // artık kullanılmış jetondur; onu gönderince sunucu yeniden kullanım görür, aileyi iptal eder, 401 döner.
            var stolen = Secrets.Get("erlik.test.refresh_token");
            using (var thief = Api.CreateClient())
            using (var response = await thief.PostAsync("/auth/refresh",
                       new StringContent(new JObject { ["refresh_token"] = stolen }.ToString(), System.Text.Encoding.UTF8, "application/json")))
            {
                Assert.True(response.IsSuccessStatusCode);
            }

            AdvanceServerOnly(TimeSpan.FromMinutes(16));
            var start = await Game.StartOrdinaryAsync(0, GameClient.IdleTeam(Game.State), FirstLayerId, 30, _ct);

            Assert.Equal(ApiOutcome.AuthFailed, start.Outcome);
            Assert.Equal(AuthFailure.SessionReset, start.AuthFailure);
            Assert.Contains(notices, n => n.Contains("oturum sıfırlandı"));
            Assert.Equal(1, Transport.Count("/expeditions/ordinary/start"));
            Assert.Null(Secrets.Get("erlik.test.refresh_token"));
            Assert.True(Game.Auth.HasAccount);

            // Sonraki istek kurulum sırrıyla yeni oturum açar; reddedilen eylem yazılmamıştı (sync yalnızca geçen süreyi işler).
            var sync = await Game.SyncAsync(null, _ct);
            Ok(sync, "yeniden giriş sync");
            Assert.Null(sync.Value.Queues[0].Expedition);
            Assert.Equal(1, Transport.Count("/auth/login"));
            Assert.NotNull(Secrets.Get("erlik.test.refresh_token"));
        }

        [Fact]
        public async Task SecondGuestAccount_NeedsExplicitReplace()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            var first = Game.Auth.AccountId;

            var refused = await Game.CreateGuestAsync(Heir, false, _ct);
            Assert.Equal(ApiOutcome.Rejected, refused.Outcome);
            Assert.Equal(first, Game.Auth.AccountId);

            Ok(await Game.CreateGuestAsync(Heir, true, _ct), "yeni misafir");
            Assert.NotEqual(first, Game.Auth.AccountId);
        }

        private Task<ApiResponse<MeResponse>> MeAsync() => Net.MeAsync(_ct);
    }
}
