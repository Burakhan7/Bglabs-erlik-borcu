using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace ErlikCli;

/// <summary>Bir HTTP yanıtı: durum kodu, gövde (JSON ise) ve ham metin.</summary>
public sealed record ApiResponse(string Path, int Status, JsonNode? Body, string Raw)
{
    public bool Ok => Status is 200 or 201 or 204;

    public string? Error => Body is JsonObject o && o["error"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}

/// <summary>
/// Sunucuyla tek konuşma yolu (HTTP). JWT süresi dolunca (401) refresh jetonuyla, o da geçmezse kurulum sırrıyla yeniden
/// girer; yeni jetonları kimlik dosyasına yazar. Oyun eylemlerine son bilinen <c>state_version</c>'ı ve yeni bir
/// <c>request_id</c> ekler; sürüm eskiyse (409 stale_state_version: hiçbir şey yazılmadı) /sync'le tazeleyip bir kez yeniler.
/// </summary>
public sealed class ApiClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _credentialsPath;
    private Credentials? _credentials;

    public ApiClient(Target target, string credentialsPath)
    {
        _http = target.Handler is { } handler ? new HttpClient(handler(), disposeHandler: true) : new HttpClient();
        _http.BaseAddress = target.BaseAddress;
        _http.Timeout = TimeSpan.FromSeconds(60);
        _credentialsPath = credentialsPath;
        _credentials = Credentials.Load(credentialsPath);
    }

    /// <summary>Son başarılı oyun özeti (/sync ya da eylem yanıtı).</summary>
    public JsonObject? State { get; private set; }

    public Guid? AccountId => _credentials?.AccountId;

    public bool HasAccount => _credentials != null;

    public void Dispose() => _http.Dispose();

    /// <summary>Yeni misafir hesap açar ve kimliği dosyaya yazar.</summary>
    public async Task<ApiResponse> RegisterGuestAsync(CancellationToken ct)
    {
        var secret = Credentials.NewInstallSecret();
        var response = await PostAsync("/auth/guest", new JsonObject { ["install_secret"] = secret }, auth: false, ct);
        if (response.Ok && response.Body is JsonObject tokens)
        {
            _credentials = new Credentials { AccountId = tokens["account_id"]!.GetValue<Guid>(), InstallSecret = secret };
            Apply(tokens);
            State = null;
        }

        return response;
    }

    /// <summary>
    /// /sync. Sürüm olarak son bilineni gönderir (ilk seferde 0); tutmazsa (409) sunucunun verdiği sürümle bir kez yeniler.
    /// Mirasçı adı yalnızca oyunu açan ilk sync'te okunur.
    /// </summary>
    public async Task<ApiResponse> SyncAsync(string? heirName, CancellationToken ct)
    {
        var version = State?["state_version"]?.GetValue<long>() ?? 0;
        var response = await PostAsync("/sync", SyncBody(version, heirName), auth: true, ct);
        if (response.Status == 409 && response.Body?["state_version"] is JsonValue current)
        {
            response = await PostAsync("/sync", SyncBody(current.GetValue<long>(), heirName), auth: true, ct);
        }

        if (response.Status == 200)
        {
            State = (JsonObject)response.Body!;
        }

        return response;
    }

    /// <summary>Oyun eylemi: gövdeye state_version ve request_id eklenir; 200 yanıtı yeni oyun özetidir.</summary>
    public async Task<ApiResponse> ActAsync(string path, JsonObject fields, CancellationToken ct)
    {
        if (State == null)
        {
            var sync = await SyncAsync(null, ct);
            if (!sync.Ok)
            {
                return sync;
            }
        }

        var response = await PostAsync(path, ActionBody(fields), auth: true, ct);
        if (response.Status == 409 && response.Error == "stale_state_version")
        {
            var sync = await SyncAsync(null, ct);
            if (!sync.Ok)
            {
                return sync;
            }

            response = await PostAsync(path, ActionBody(fields), auth: true, ct);
        }

        if (response.Status == 200)
        {
            State = (JsonObject)response.Body!;
        }

        return response;
    }

    private JsonObject ActionBody(JsonObject fields)
    {
        var body = (JsonObject)fields.DeepClone();
        body["state_version"] = State!["state_version"]!.GetValue<long>();
        body["request_id"] = Guid.NewGuid();
        return body;
    }

    private static JsonObject SyncBody(long version, string? heirName)
    {
        var body = new JsonObject { ["state_version"] = version };
        if (heirName != null)
        {
            body["heir_name"] = heirName;
        }

        return body;
    }

    private async Task<ApiResponse> PostAsync(string path, JsonObject body, bool auth, CancellationToken ct)
    {
        if (auth && _credentials == null)
        {
            throw new CliException("Bu hedefte ve profilde hesap yok. Önce: erlik guest");
        }

        if (auth && (_credentials!.AccessToken == null || _credentials.AccessTokenExpiresAt <= DateTimeOffset.UtcNow.AddSeconds(30)))
        {
            await RenewAsync(ct);
        }

        var response = await SendAsync(path, body, auth, ct);
        if (auth && response.Status == (int)HttpStatusCode.Unauthorized)
        {
            // Sunucunun saatine göre JWT'nin süresi geçmiş (testte sahte saat ileri gitmiş olabilir): yenile, bir kez daha dene.
            await RenewAsync(ct);
            response = await SendAsync(path, body, auth, ct);
        }

        return response;
    }

    private async Task<ApiResponse> SendAsync(string path, JsonObject body, bool auth, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        if (auth)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _credentials!.AccessToken);
        }

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (HttpRequestException e)
        {
            throw new CliException($"Sunucuya ulaşılamadı ({_http.BaseAddress}): {e.Message}");
        }

        using (response)
        {
            var raw = await response.Content.ReadAsStringAsync(ct);
            JsonNode? json = null;
            if (raw.Length > 0 && response.Content.Headers.ContentType?.MediaType is { } media && media.Contains("json", StringComparison.Ordinal))
            {
                json = JsonNode.Parse(raw);
            }

            return new ApiResponse(path, (int)response.StatusCode, json, raw);
        }
    }

    /// <summary>Refresh jetonuyla yeni JWT; geçmezse (süresi dolmuş, iptal) kurulum sırrıyla giriş.</summary>
    private async Task RenewAsync(CancellationToken ct)
    {
        var c = _credentials!;
        var refreshed = await SendAsync("/auth/refresh", new JsonObject { ["refresh_token"] = c.RefreshToken }, auth: false, ct);
        if (!refreshed.Ok)
        {
            refreshed = await SendAsync("/auth/login",
                new JsonObject { ["account_id"] = c.AccountId.ToString(), ["install_secret"] = c.InstallSecret }, auth: false, ct);
        }

        if (!refreshed.Ok || refreshed.Body is not JsonObject tokens)
        {
            throw new CliException($"Oturum yenilenemedi ({refreshed.Status} {refreshed.Error}). Yeni hesap için: erlik guest");
        }

        Apply(tokens);
    }

    private void Apply(JsonObject tokens)
    {
        var c = _credentials!;
        c.AccessToken = tokens["access_token"]!.GetValue<string>();
        c.AccessTokenExpiresAt = tokens["access_token_expires_at"]!.GetValue<DateTimeOffset>();
        c.RefreshToken = tokens["refresh_token"]!.GetValue<string>();
        c.Save(_credentialsPath);
    }
}
