using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ErlikBorcu.Api.Tests.Auth;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ErlikBorcu.Api.Tests.Sync;

/// <summary>
/// Oyun uçlarının uçtan uca testleri için ortak düzen: her test sınıfı örneğine boş bir PostgreSQL veritabanı,
/// sahte saat (<see cref="TestApi.Time"/>) ve misafir oyuncular.
/// </summary>
public abstract class PostgresApiTest : IAsyncLifetime
{
    /// <summary>Bir oyun gününün 01:10 UTC'si; gelecekte, çünkü sahte saat geri gidemez.</summary>
    protected static readonly DateTimeOffset T0 = DateTimeOffset.FromUnixTimeSeconds(new GameDay(30_000).StartUtcSeconds).AddMinutes(10);

    /// <summary>Paketin ilk katı (Bölüm 1); sefer testlerinin varsayılan katı.</summary>
    protected static string FirstLayerId => Pack.Layers.OrderBy(l => l.Order).First().Id.Value;

    /// <summary>Sunucunun kullandığı içerik paketi (istemcinin content.json'u).</summary>
    protected static ContentPack Pack => LazyPack.Value;

    private static readonly Lazy<ContentPack> LazyPack = new(() =>
    {
        using var api = new TestApi();
        return api.Services.GetRequiredService<ContentPack>();
    });

    /// <summary>İlk /sync'te gönderilen mirasçı adı.</summary>
    protected const string Heir = "Er";

    private string _admin = "";
    private string _database = "";

    protected TestApi Api { get; private set; } = null!;

    /// <summary>Test sunucusunun ek ayarları (ör. girişi açan <c>Intro:Enabled</c>).</summary>
    protected virtual IReadOnlyDictionary<string, string?>? Settings => null;

    protected HttpClient Client { get; private set; } = null!;

    protected string ConnectionString => new NpgsqlConnectionStringBuilder(_admin) { Database = _database }.ConnectionString;

    public async Task InitializeAsync()
    {
        _admin = AuthApiPostgresTests.AdminConnectionString();
        _database = "erlik_test_" + Guid.NewGuid().ToString("N");
        await ExecuteAsync(_admin, $"CREATE DATABASE \"{_database}\"");
        try
        {
            Api = new TestApi(ConnectionString, Settings);
            Api.Time.SetUtcNow(T0);
            Client = Api.CreateClient();
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        Client?.Dispose();
        Api?.Dispose();
        NpgsqlConnection.ClearAllPools();
        await ExecuteAsync(_admin, $"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)");
    }

    /// <summary>
    /// Sunucuyu yeniden başlatır (aynı veritabanı, saat kaldığı yerden): bellekte hiçbir şey kalmaz. Oyuncular
    /// <see cref="Player.On"/> ile yeni istemciye geçer.
    /// </summary>
    protected void Restart()
    {
        var now = Api.Time.GetUtcNow();
        Client.Dispose();
        Api.Dispose();
        Api = new TestApi(ConnectionString, Settings);
        Api.Time.SetUtcNow(now);
        Client = Api.CreateClient();
    }

    protected async Task<Player> RegisterAsync()
    {
        using var response = await Client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });
        var tokens = await response.Read<TokenBody>();
        return new Player(Client, tokens.AccountId, tokens.AccessToken, tokens.RefreshToken);
    }

    /// <summary>Hesabın kol_seed'ini başka bir hesabınkiyle aynı yapar (aynı seed + aynı girdi testleri).</summary>
    protected Task CopyKolSeedAsync(Player from, Player to) => ExecuteAsync(ConnectionString,
        $"UPDATE accounts SET kol_seed = (SELECT kol_seed FROM accounts WHERE id = '{from.AccountId}') WHERE id = '{to.AccountId}'");

    protected async Task<List<string>> QueryAsync(string sql, int columns = 1)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            for (var i = 0; i < columns; i++)
            {
                rows.Add(reader.IsDBNull(i) ? "∅" : reader.GetValue(i).ToString()!);
            }
        }

        return rows;
    }

    protected static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Yanıttaki bütün alan yolları (dizi öğeleri []).</summary>
    protected static IEnumerable<string> Paths(JsonNode? node, string prefix = "") => node switch
    {
        JsonObject o => o.SelectMany(p => new[] { Join(prefix, p.Key) }.Concat(Paths(p.Value, Join(prefix, p.Key)))).Distinct(),
        JsonArray a => a.Count == 0 ? Array.Empty<string>() : new[] { prefix + "[]" }.Concat(a.SelectMany(i => Paths(i, prefix + "[]"))).Distinct(),
        _ => Array.Empty<string>(),
    };

    /// <summary>
    /// Karalıktan yanıta giden tek bilgi (F2-07): Karga'nın hitabı ve aynadaki yüz, "hitap|ayna". Gövdede adı karalık ya da
    /// blackening olan bir alan yoktur.
    /// </summary>
    protected static string Standing(JsonObject body)
    {
        Assert.DoesNotContain(Paths(body), p => p.Contains("karalik", StringComparison.OrdinalIgnoreCase) ||
            p.Contains("blackening", StringComparison.OrdinalIgnoreCase));
        return body["crow_address"]!.GetValue<string>() + "|" + body["mirror_face"]!.GetValue<string>();
    }

    private static string Join(string prefix, string key) => prefix.Length == 0 ? key : prefix + "." + key;

    /// <summary>
    /// Sahte saat saatlerce ilerlediği için (JWT 15 dakika) her istekten önce refresh ile yeni JWT alır.
    /// Son başarılı yanıtı (<see cref="Last"/>) tutar: kahraman kimlikleri ve state_version oradan okunur.
    /// </summary>
    protected sealed class Player
    {
        private readonly HttpClient _client;
        private string _refreshToken;

        public Player(HttpClient client, Guid accountId, string accessToken, string refreshToken)
        {
            _client = client;
            AccountId = accountId;
            AccessToken = accessToken;
            _refreshToken = refreshToken;
        }

        public Guid AccountId { get; }

        public string AccessToken { get; private set; }

        /// <summary>Aynı oyuncu başka bir istemciyle (yeniden başlatılan sunucu); yenileme jetonu veritabanındadır.</summary>
        public Player On(HttpClient client) => new(client, AccountId, AccessToken, _refreshToken) { Last = Last };

        /// <summary>Son 200 yanıtının gövdesi.</summary>
        public JsonObject? Last { get; private set; }

        public long Version => Last!["state_version"]!.GetValue<long>();

        /// <summary>Kadrodaki i'inci kahramanın kimliği (son yanıttan).</summary>
        public Guid HeroId(int i) => Last!["heroes"]!.AsArray()[i]!["id"]!.GetValue<Guid>();

        public async Task RefreshAsync()
        {
            using var response = await _client.PostJson("/auth/refresh", new { refresh_token = _refreshToken });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var tokens = await response.Read<TokenBody>();
            AccessToken = tokens.AccessToken;
            _refreshToken = tokens.RefreshToken;
        }

        public Task<HttpResponseMessage> SendAsync(object body, bool refresh = true) => PostAsync("/sync", body, refresh);

        public async Task<HttpResponseMessage> PostAsync(string path, object body, bool refresh = true)
        {
            if (refresh)
            {
                await RefreshAsync();
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body, options: TestApi.Json) };
            request.Headers.Authorization = new("Bearer", AccessToken);
            return await _client.SendAsync(request);
        }

        /// <summary>İsteği gönderir, beklenen durumu doğrular, gövdeyi döner; 200 ise <see cref="Last"/> olur.</summary>
        public async Task<JsonObject> PostOkAsync(string path, object body, HttpStatusCode expected = HttpStatusCode.OK)
        {
            using var response = await PostAsync(path, body);
            var json = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
            Assert.True(expected == response.StatusCode, $"{path}: {(int)response.StatusCode} {json.ToJsonString()}");
            if (response.StatusCode == HttpStatusCode.OK)
            {
                Last = json;
            }

            return json;
        }

        /// <summary>/sync; mirasçı adı her seferinde gider (yalnızca ilk kuşağı açan istekte okunur).</summary>
        public Task<JsonObject> SyncAsync(long version) => PostOkAsync("/sync", new { state_version = version, heir_name = Heir });
    }
}
