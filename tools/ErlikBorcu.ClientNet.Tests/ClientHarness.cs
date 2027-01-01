using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Api.Tests.Sync;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using Microsoft.Extensions.Time.Testing;
using Newtonsoft.Json.Linq;
using Npgsql;
using Xunit;

namespace ErlikBorcu.ClientNet.Tests
{
    /// <summary>
    /// Unity istemcisinin ağ yığını (AuthSession → ApiClient → GameClient, GameCache) süreç içi sunucuya karşı. Taşıyıcı
    /// UnityWebRequest yerine HttpClient'tır (<see cref="HttpClientTransport"/>); gerisi Unity'deki kodun kendisidir.
    /// İstemcinin tekdüze saati sunucunun sahte saatiyle birlikte ilerler (<see cref="AdvanceBoth"/>) ya da yalnızca sunucu
    /// ilerler (<see cref="AdvanceServerOnly"/>: istemci jetonun süresinin dolduğunu 401'den öğrenir).
    /// </summary>
    public abstract class ClientHarness : PostgresApiTest, IAsyncLifetime
    {
        /// <summary>Kapı testinin (F2-09) seed'i: ilk katın boss kapısı birkaç seferde açılır.</summary>
        public const ulong Kol = 0x5EED_F209_0000_0000UL;

        private readonly string _cacheDirectory = Path.Combine(Path.GetTempPath(), "erlik-clientnet-" + Guid.NewGuid().ToString("N"));

        protected ManualMonotonic Monotonic { get; } = new ManualMonotonic();

        protected MemorySecretStore Secrets { get; private set; }

        protected HttpClientTransport Transport { get; private set; }

        protected GameClient Game { get; private set; }

        /// <summary>İstemcinin tipli HTTP katmanı (GameClient'ın kullandığı örnek).</summary>
        protected ApiClient Net { get; private set; }

        protected GameCache Cache { get; private set; }

        protected FakeTimeProvider ServerTime => Api.Time;

        async Task IAsyncLifetime.InitializeAsync()
        {
            await InitializeAsync();
            Build(new MemorySecretStore());
        }

        async Task IAsyncLifetime.DisposeAsync()
        {
            await DisposeAsync();
            if (Directory.Exists(_cacheDirectory))
            {
                Directory.Delete(_cacheDirectory, recursive: true);
            }
        }

        /// <summary>Yeni bir istemci yığını (uygulamanın yeniden açılması): aynı sır deposu ve önbellek klasörü, yeni bellek.</summary>
        protected void Build(MemorySecretStore secrets)
        {
            Secrets = secrets;
            var handler = new FixedKolHandler(ConnectionString, Kol) { InnerHandler = Api.Server.CreateHandler() };
            Transport = new HttpClientTransport(new HttpClient(handler) { BaseAddress = new Uri("http://localhost") });
            var clock = new ServerClock(Monotonic);
            var auth = new AuthSession(Transport, secrets, "test", clock);
            Cache = new GameCache(_cacheDirectory, "test");
            Net = new ApiClient(Transport, auth, clock);
            Game = new GameClient(Net, Cache, clock, new AdvancingDelay(this), new ReportStore(_cacheDirectory, "test"));
        }

        /// <summary>
        /// Başlatma formunu oyuncu gibi doldurur (F3-05): türü seçer, formun seçilebilir gösterdiği ilk <paramref name="heroes"/>
        /// kahramanı seçer, derinde sözü seçer ve düğmenin niyetini istemci katmanına gönderir.
        /// </summary>
        protected async Task<ApiResponse<SyncResponse>> StartFromFormAsync(YardContent content, YardNavigation navigation, StartKind kind = StartKind.Ordinary,
            int heroes = 4, bool truth = true)
        {
            navigation.ResetDraft();
            navigation.SelectKind(kind);
            var form = YardModels.Build(YardInput.From(Game, content, busy: false), navigation).Well.StartForm;
            foreach (var hero in form.Team.Where(t => t.Enabled).Take(heroes).ToList())
            {
                navigation.ToggleHero(new Guid(hero.Id));
            }

            if (kind == StartKind.Deep)
            {
                navigation.SelectTelling(truth);
            }

            form = YardModels.Build(YardInput.From(Game, content, busy: false), navigation).Well.StartForm;
            Assert.True(form.Start.Enabled, form.Start.Reason);
            var c = form.Command;
            return c.Kind == StartKind.Deep
                ? await Game.StartDeepAsync(c.Team, c.Layer, c.Truth, CancellationToken.None)
                : await Game.StartOrdinaryAsync(c.Queue, c.Team, c.Layer, c.Minutes, CancellationToken.None);
        }

        protected void AdvanceBoth(TimeSpan duration)
        {
            ServerTime.Advance(duration);
            Monotonic.Elapsed += duration;
        }

        protected void AdvanceServerOnly(TimeSpan duration) => ServerTime.Advance(duration);

        protected static void Ok<T>(ApiResponse<T> response, string what)
            where T : class
        {
            Assert.True(response.Ok, what + ": " + response.Outcome + " " + response.Status + " " + response.Message + " " + response.Body);
        }

        /// <summary>İstemcinin beklemesi: yeniden deneme aralıkları iki saati de ilerletir (gerçek bekleme yok).</summary>
        private sealed class AdvancingDelay : IDelay
        {
            private readonly ClientHarness _harness;

            public AdvancingDelay(ClientHarness harness)
            {
                _harness = harness;
            }

            public Task Wait(TimeSpan duration, CancellationToken cancellationToken)
            {
                _harness.AdvanceBoth(duration);
                return Task.CompletedTask;
            }
        }
    }

    public sealed class ManualMonotonic : IMonotonicClock
    {
        public TimeSpan Elapsed { get; set; }
    }

    /// <summary>UnityWebRequestTransport'un HttpClient karşılığı (aynı sözleşme: yanıt yoksa durum 0, Date başlığı okunur).</summary>
    public sealed class HttpClientTransport : IHttpTransport
    {
        private readonly HttpClient _client;
        private readonly object _gate = new object();
        private readonly List<HttpCall> _calls = new List<HttpCall>();

        public HttpClientTransport(HttpClient client)
        {
            _client = client;
        }

        /// <summary>Verilirse istek sunucuya gitmeden ağ hatasıyla döner (çağrı yine kaydedilir).</summary>
        public Func<HttpCall, bool> Drop { get; set; }

        /// <summary>Verilirse istek sunucuya gider ama yanıt istemciye ulaşmaz (ağ hatası): sunucu işlemiş olur.</summary>
        public Func<HttpCall, bool> LoseResponse { get; set; }

        /// <summary>Sunucuya gitmeden önce beklenir (eşzamanlı isteklerin aynı anda 401 alması için).</summary>
        public Func<HttpCall, Task> Before { get; set; }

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

        public async Task<HttpResult> SendAsync(HttpCall call, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                _calls.Add(call);
            }

            if (Before != null)
            {
                await Before(call);
            }

            if (Drop != null && Drop(call))
            {
                return HttpResult.NetworkFailure("test: bağlantı koptu");
            }

            using (var request = new HttpRequestMessage(new HttpMethod(call.Method), call.Path))
            {
                if (call.Body != null)
                {
                    request.Content = new StringContent(call.Body, Encoding.UTF8, "application/json");
                }

                if (call.BearerToken != null)
                {
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", call.BearerToken);
                }

                using (var response = await _client.SendAsync(request, cancellationToken))
                {
                    var body = await response.Content.ReadAsStringAsync(cancellationToken);
                    if (LoseResponse != null && LoseResponse(call))
                    {
                        return HttpResult.NetworkFailure("test: yanıt kayboldu");
                    }

                    return new HttpResult((int)response.StatusCode, body, response.Headers.Date?.ToString("r"));
                }
            }
        }
    }

    /// <summary>/auth/guest yanıtından sonra hesabın kol_seed'ini sabitler (yalnızca test host'unda; istemci ve sunucu bilmez).</summary>
    public sealed class FixedKolHandler : DelegatingHandler
    {
        private readonly string _connectionString;
        private readonly ulong _kol;

        public FixedKolHandler(string connectionString, ulong kol)
        {
            _connectionString = connectionString;
            _kol = kol;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var response = await base.SendAsync(request, ct);
            if (request.RequestUri.AbsolutePath == "/auth/guest" && response.StatusCode == HttpStatusCode.Created)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                var account = JObject.Parse(body).Value<string>("account_id");
                await using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(ct);
                    await using (var command = new NpgsqlCommand("UPDATE accounts SET kol_seed = @kol WHERE id = @id", connection))
                    {
                        command.Parameters.AddWithValue("kol", unchecked((long)_kol));
                        command.Parameters.AddWithValue("id", Guid.Parse(account));
                        Assert.Equal(1, await command.ExecuteNonQueryAsync(ct));
                    }
                }

                response.Content = new StringContent(body, Encoding.UTF8, "application/json");
            }

            return response;
        }
    }
}
