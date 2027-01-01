using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using Newtonsoft.Json.Linq;

namespace ErlikBorcu.Client.Tests.Net
{
    /// <summary>
    /// Sahte HTTP katmanı: her istek kaydedilir, yanıtı testin verdiği işleyici üretir (sunucu yok). İşleyici eşzamanlı çağrılabilir.
    /// </summary>
    public sealed class FakeHttp : IHttpTransport
    {
        private readonly object _gate = new object();
        private readonly List<HttpCall> _calls = new List<HttpCall>();

        public FakeHttp(Func<HttpCall, Task<HttpResult>> handler)
        {
            Handler = handler;
        }

        public Func<HttpCall, Task<HttpResult>> Handler { get; set; }

        public IReadOnlyList<HttpCall> Calls
        {
            get
            {
                lock (_gate)
                {
                    return _calls.ToList();
                }
            }
        }

        public int Count(string path) => Calls.Count(c => c.Path == path);

        public Task<HttpResult> SendAsync(HttpCall call, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                _calls.Add(call);
            }

            return Handler(call);
        }

        public static Task<HttpResult> Json(int status, JToken body) => Task.FromResult(new HttpResult(status, body.ToString(Newtonsoft.Json.Formatting.None), null));

        public static Task<HttpResult> Empty(int status) => Task.FromResult(new HttpResult(status, "", null));

        public static Task<HttpResult> Down() => Task.FromResult(HttpResult.NetworkFailure("bağlantı reddedildi"));
    }

    /// <summary>Elle ilerleyen tekdüze saat.</summary>
    public sealed class FakeMonotonic : IMonotonicClock
    {
        public TimeSpan Elapsed { get; set; }
    }

    /// <summary>Beklemez, yalnızca istenen süreleri kaydeder.</summary>
    public sealed class InstantDelay : IDelay
    {
        public List<TimeSpan> Waits { get; } = new List<TimeSpan>();

        public Task Wait(TimeSpan duration, CancellationToken cancellationToken)
        {
            Waits.Add(duration);
            return Task.CompletedTask;
        }
    }

    /// <summary>Sahte sunucu yanıtlarının gövdeleri (sözleşmenin en küçük geçerli hali).</summary>
    public static class Bodies
    {
        public static readonly Guid Account = new Guid("11111111-2222-3333-4444-555555555555");

        public static readonly DateTimeOffset T0 = new DateTimeOffset(2052, 2, 20, 1, 10, 0, TimeSpan.Zero);

        public static JObject Tokens(string access, string refresh, DateTimeOffset? expires = null) => new JObject
        {
            ["account_id"] = Account.ToString(),
            ["access_token"] = access,
            ["access_token_expires_at"] = (expires ?? T0.AddMinutes(15)).ToString("o"),
            ["refresh_token"] = refresh,
            ["refresh_token_expires_at"] = T0.AddDays(30).ToString("o"),
            ["token_type"] = "Bearer",
        };

        public static JObject Error(string code, long? version = null)
        {
            var body = new JObject { ["error"] = code };
            if (version != null)
            {
                body["state_version"] = version.Value;
                body["hero"] = null;
            }

            return body;
        }

        public static JObject Sync(long version, DateTimeOffset? now = null)
        {
            var at = now ?? T0;
            return new JObject
            {
                ["state_version"] = version,
                ["server_time"] = at.ToString("o"),
                ["content_version"] = "c0ffee000000",
                ["game_day"] = 30000,
                ["next_day_starts_at"] = at.AddHours(23).ToString("o"),
                ["generation"] = new JObject { ["number"] = 1, ["heir_name"] = "Er", ["embers"] = 0, ["descent"] = 0, ["ember_multiplier"] = 1000000 },
                ["crow_address"] = "er",
                ["mirror_face"] = "own_face",
                ["well_lamp"] = new JObject { ["active"] = false, ["permanent"] = false, ["until"] = null, ["offline_cap_minutes"] = 480 },
                ["heroes"] = new JArray(new JObject
                {
                    ["id"] = "aaaaaaaa-0000-0000-0000-000000000001", ["name"] = "Maren", ["class"] = "shaman", ["status"] = "alive", ["trust"] = 0,
                    ["story"] = true,
                }),
                ["inventory"] = new JArray(),
                ["queues"] = new JArray(new JObject
                {
                    ["index"] = 0, ["budget_remaining_minutes"] = 1440, ["minutes_processed"] = 0, ["expedition"] = null,
                }),
                ["deep"] = null,
                ["locks"] = new JObject { ["pending_death_decision"] = false, ["pending_deaths"] = new JArray(), ["locked_actions"] = new JArray() },
                ["collected"] = null,
                ["anvil"] = null,
                ["floors"] = new JArray(),
                ["boss_session"] = null,
                ["boss_result"] = null,
                ["lodge"] = new JObject { ["roster"] = 1, ["base_roster"] = 8, ["slots"] = 10, ["door"] = new JArray() },
                ["door_result"] = null,
            };
        }
    }

    /// <summary>Bir istemci yığını: sahte HTTP, bellek deposu, geçici önbellek klasörü.</summary>
    public sealed class Rig : IDisposable
    {
        public Rig(Func<HttpCall, Task<HttpResult>> handler, bool withAccount = true)
        {
            Http = new FakeHttp(handler);
            Monotonic = new FakeMonotonic();
            Clock = new ServerClock(Monotonic);
            Secrets = new MemorySecretStore();
            if (withAccount)
            {
                Secrets.Set("erlik.test.account_id", Bodies.Account.ToString());
                Secrets.Set("erlik.test.install_secret", InstallSecret);
                Secrets.Set("erlik.test.refresh_token", "refresh-0");
            }

            Auth = new AuthSession(Http, Secrets, "test", Clock);
            Api = new ApiClient(Http, Auth, Clock);
            Directory = Path.Combine(Path.GetTempPath(), "erlik-net-tests-" + Guid.NewGuid().ToString("N"));
            Cache = new GameCache(Directory, "test");
            Delay = new InstantDelay();
            Client = new GameClient(Api, Cache, Clock, Delay);
        }

        public const string InstallSecret = "kurulum-sirri-0123456789abcdefghijklmnopqrstuv";

        public FakeHttp Http { get; }

        public FakeMonotonic Monotonic { get; }

        public ServerClock Clock { get; }

        public MemorySecretStore Secrets { get; }

        public AuthSession Auth { get; }

        public ApiClient Api { get; }

        public string Directory { get; }

        public GameCache Cache { get; }

        public InstantDelay Delay { get; }

        public GameClient Client { get; }

        public void Dispose()
        {
            if (System.IO.Directory.Exists(Directory))
            {
                System.IO.Directory.Delete(Directory, true);
            }
        }
    }

    public static class Async
    {
        /// <summary>
        /// Zaman uyumsuz test gövdesini eşzamanlama bağlamı olmadan (iş parçacığı havuzunda) koşar ve bekler. Editörün ana iş
        /// parçacığı bağlamına devam postalanmadığı için kilitlenmez; takılırsa süre sınırıyla düşer.
        /// </summary>
        public static void Run(Func<Task> body)
        {
            var task = Task.Run(body);
            if (!task.Wait(TimeSpan.FromSeconds(30)))
            {
                throw new TimeoutException("Test 30 saniyede bitmedi.");
            }
        }
    }
}
