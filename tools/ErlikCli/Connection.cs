using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ErlikCli;

/// <summary>
/// <c>--server</c> ile seçilen hedef. <c>local</c>: yerel Docker (ops/docker-compose.yml, http://127.0.0.1:8080);
/// <c>staging</c>: adresi <c>ERLIK_STAGING_URL</c> ortam değişkeninden (depoda sunucu adresi yok); <c>inproc</c>: testteki
/// süreç içi sunucu; ya da doğrudan bir http(s) adresi. Verilmezse <c>ERLIK_SERVER</c>, o da yoksa <c>local</c>.
/// </summary>
public sealed record Target(string Key, Uri BaseAddress, Func<HttpMessageHandler>? Handler)
{
    public const string LocalUrl = "http://127.0.0.1:8080";

    public static Target Resolve(string? server, CliHost host)
    {
        server ??= host.Environment("ERLIK_SERVER");
        server = string.IsNullOrWhiteSpace(server) ? "local" : server.Trim();
        switch (server)
        {
            case "local":
                return new Target("local", new Uri(LocalUrl), null);
            case "staging":
                var url = host.Environment("ERLIK_STAGING_URL");
                if (string.IsNullOrWhiteSpace(url))
                {
                    throw new CliException("--server staging için ERLIK_STAGING_URL ortam değişkenine staging adresini yaz (depoda adres tutulmaz).");
                }

                return new Target("staging", Absolute(url), null);
            case "inproc":
                return host.InProcess == null
                    ? throw new CliException("--server inproc yalnızca testlerde (süreç içi sunucuyla) kullanılır.")
                    : new Target("inproc", new Uri("http://localhost"), host.InProcess);
            default:
                var uri = Absolute(server);
                return new Target(uri.Host + "_" + uri.Port, uri, null);
        }
    }

    private static Uri Absolute(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri
            : throw new CliException($"--server local, staging ya da bir http(s) adresi olmalı: {url}");
}

/// <summary>
/// Bir hesabın yerel kimliği: hesap kimliği, kurulum sırrı (yeniden giriş için) ve jetonlar. Dosya
/// <c>&lt;kimlik klasörü&gt;/&lt;hedef&gt;/&lt;profil&gt;.json</c>; klasör depoda .gitignore'dadır. İçeriği hiçbir zaman ekrana basılmaz.
/// </summary>
public sealed class Credentials
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public Guid AccountId { get; set; }

    public string InstallSecret { get; set; } = "";

    public string RefreshToken { get; set; } = "";

    public string? AccessToken { get; set; }

    public DateTimeOffset? AccessTokenExpiresAt { get; set; }

    public static string PathFor(CliHost host, Target target, string profile)
    {
        if (profile.Length == 0 || profile.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
        {
            throw new CliException($"--profile yalnızca harf, rakam, - ve _ içerebilir: {profile}");
        }

        return System.IO.Path.Combine(host.CredentialsDirectory, target.Key, profile + ".json");
    }

    public static Credentials? Load(string path) =>
        File.Exists(path) ? JsonSerializer.Deserialize<Credentials>(File.ReadAllText(path), Json) : null;

    public void Save(string path)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
    }

    /// <summary>Yeni kurulum sırrı: 32 bayt CSPRNG, base64url (sunucunun beklediği biçim).</summary>
    public static string NewInstallSecret() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
