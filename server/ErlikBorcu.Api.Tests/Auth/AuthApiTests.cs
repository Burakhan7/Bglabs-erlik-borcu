using System.Net;
using System.Text;
using System.Text.Json;
using Npgsql;

namespace ErlikBorcu.Api.Tests.Auth;

/// <summary>
/// Uç nokta davranışı. Aynı testler iki depoyla koşar: <see cref="AuthApiInMemoryTests"/> (her yerde) ve
/// <see cref="AuthApiPostgresTests"/> (Category=Docker; CI'da core-server'ın PostgreSQL'iyle).
/// </summary>
public abstract class AuthApiTests : IAsyncLifetime
{
    protected TestApi Api { get; private set; } = null!;

    protected HttpClient Client { get; private set; } = null!;


    protected abstract Task<TestApi> CreateApiAsync();

    public async Task InitializeAsync()
    {
        try
        {
            Api = await CreateApiAsync();
            Client = Api.CreateClient();
        }
        catch
        {
            // xUnit, InitializeAsync hata verirse DisposeAsync'i çağırmaz.
            await DisposeAsync();
            throw;
        }
    }

    public virtual Task DisposeAsync()
    {
        Client?.Dispose();
        Api?.Dispose();
        return Task.CompletedTask;
    }

    private async Task<(string Secret, TokenBody Tokens)> RegisterAsync()
    {
        var secret = TestApi.NewInstallSecret();
        using var response = await Client.PostJson("/auth/guest", new { install_secret = secret });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (secret, await response.Read<TokenBody>());
    }

    private async Task<HttpResponseMessage> RefreshAsync(string token) =>
        await Client.PostJson("/auth/refresh", new { refresh_token = token });

    [Fact]
    public async Task Guest_ReturnsAccountAnd15MinuteJwt_AndMeAcceptsIt()
    {
        var (_, tokens) = await RegisterAsync();

        Assert.NotEqual(Guid.Empty, tokens.AccountId);
        Assert.Equal("Bearer", tokens.TokenType);
        Assert.Equal(Api.Time.GetUtcNow() + TimeSpan.FromMinutes(15), tokens.AccessTokenExpiresAt);
        Assert.Equal(Api.Time.GetUtcNow() + TimeSpan.FromDays(30), tokens.RefreshTokenExpiresAt);

        using var me = await Client.GetMe(tokens.AccessToken);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(tokens.AccountId, (await me.Read<MeBody>()).AccountId);
    }

    [Fact]
    public async Task Guest_ResponseUsesSnakeCase()
    {
        using var response = await Client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        var names = doc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal);
        Assert.Equal(new[] { "access_token", "access_token_expires_at", "account_id", "refresh_token", "refresh_token_expires_at", "token_type" }, names);
    }

    [Fact]
    public async Task Jwt_ContainsOnlyAccountIdJtiAndTimes()
    {
        var (_, tokens) = await RegisterAsync();

        var parts = tokens.AccessToken.Split('.');
        Assert.Equal(3, parts.Length);
        using var header = JsonDocument.Parse(Base64UrlDecode(parts[0]));
        Assert.Equal("HS256", header.RootElement.GetProperty("alg").GetString());
        using var payload = JsonDocument.Parse(Base64UrlDecode(parts[1]));
        var claims = payload.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal);
        Assert.Equal(new[] { "exp", "iat", "jti", "nbf", "sub" }, claims);
        Assert.Equal(tokens.AccountId.ToString(), payload.RootElement.GetProperty("sub").GetString());
        Assert.Equal(15 * 60, payload.RootElement.GetProperty("exp").GetInt64() - payload.RootElement.GetProperty("iat").GetInt64());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("kısa-ve-base64-olmayan!")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")] // 31 bayt
    public async Task Guest_RejectsSecretShorterThan32BytesOrMalformed(string? secret)
    {
        using var response = await Client.PostJson("/auth/guest", new { install_secret = secret });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_install_secret", (await response.Read<ErrorBody>()).Error);
    }

    [Fact]
    public async Task Guest_SameSecretTwice_Returns409()
    {
        var (secret, _) = await RegisterAsync();

        using var again = await Client.PostJson("/auth/guest", new { install_secret = secret });

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("already_registered", (await again.Read<ErrorBody>()).Error);
    }

    [Fact]
    public async Task Login_WithCorrectSecret_ReturnsTokensForSameAccount()
    {
        var (secret, registered) = await RegisterAsync();

        using var response = await Client.PostJson("/auth/login", new { account_id = registered.AccountId, install_secret = secret });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tokens = await response.Read<TokenBody>();
        Assert.Equal(registered.AccountId, tokens.AccountId);
        Assert.NotEqual(registered.RefreshToken, tokens.RefreshToken);
        using var me = await Client.GetMe(tokens.AccessToken);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Login_WrongSecretUnknownAccountAndBadId_AllGiveSameError()
    {
        var (_, registered) = await RegisterAsync();
        var bodies = new object[]
        {
            new { account_id = registered.AccountId, install_secret = TestApi.NewInstallSecret() },
            new { account_id = Guid.NewGuid(), install_secret = TestApi.NewInstallSecret() },
            new { account_id = "hesap-değil", install_secret = TestApi.NewInstallSecret() },
            new { account_id = registered.AccountId, install_secret = "kısa" },
        };

        var responses = new List<string>();
        foreach (var body in bodies)
        {
            using var response = await Client.PostJson("/auth/login", body);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            responses.Add(await response.Content.ReadAsStringAsync());
        }

        Assert.All(responses, r => Assert.Equal("{\"error\":\"invalid_credentials\"}", r));
    }

    [Fact]
    public async Task Me_WithoutTokenOrWithGarbage_Returns401()
    {
        using var none = await Client.GetMe(null);
        using var garbage = await Client.GetMe("a.b.c");

        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, garbage.StatusCode);
    }

    [Fact]
    public async Task Me_WithTokenSignedByAnotherKey_Returns401()
    {
        var (_, tokens) = await RegisterAsync();
        using var other = new TestApi();
        using var otherClient = other.CreateClient();

        using var response = await otherClient.GetMe(tokens.AccessToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_JwtExpiresAfter15Minutes()
    {
        var (_, tokens) = await RegisterAsync();

        Api.Time.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1));
        using var before = await Client.GetMe(tokens.AccessToken);
        Api.Time.Advance(TimeSpan.FromSeconds(1));
        using var after = await Client.GetMe(tokens.AccessToken);

        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task Refresh_RotatesToken_AndNewAccessTokenWorksAfterOldExpired()
    {
        var (_, first) = await RegisterAsync();
        Api.Time.Advance(TimeSpan.FromMinutes(20));

        using var response = await RefreshAsync(first.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var second = await response.Read<TokenBody>();
        Assert.Equal(first.AccountId, second.AccountId);
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.Equal(Api.Time.GetUtcNow() + TimeSpan.FromDays(30), second.RefreshTokenExpiresAt);
        using var oldMe = await Client.GetMe(first.AccessToken);
        using var newMe = await Client.GetMe(second.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, oldMe.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newMe.StatusCode);
    }

    [Fact]
    public async Task Refresh_ReusingOldToken_RevokesWholeFamily()
    {
        var (_, first) = await RegisterAsync();
        using var r2 = await RefreshAsync(first.RefreshToken);
        var second = await r2.Read<TokenBody>();
        using var r3 = await RefreshAsync(second.RefreshToken);
        var third = await r3.Read<TokenBody>();

        // first iki adım önce döndürüldü; yeniden gelmesi çalınmış olabileceği anlamına gelir.
        using var reuse = await RefreshAsync(first.RefreshToken);
        using var latest = await RefreshAsync(third.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal("invalid_refresh_token", (await reuse.Read<ErrorBody>()).Error);
        Assert.Equal(HttpStatusCode.Unauthorized, latest.StatusCode);
    }

    [Fact]
    public async Task Refresh_FamilyRevocationDoesNotTouchOtherSessions()
    {
        var (secret, first) = await RegisterAsync();
        using var login = await Client.PostJson("/auth/login", new { account_id = first.AccountId, install_secret = secret });
        var otherSession = await login.Read<TokenBody>();
        using var rotated = await RefreshAsync(first.RefreshToken);
        using var reuse = await RefreshAsync(first.RefreshToken);

        using var other = await RefreshAsync(otherSession.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Fact]
    public async Task Refresh_ExpiresAfter30DaysWithoutUse()
    {
        var (_, tokens) = await RegisterAsync();

        Api.Time.Advance(TimeSpan.FromDays(30));
        using var response = await RefreshAsync(tokens.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("yok")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")] // 32 bayt ama hiç verilmemiş
    public async Task Refresh_UnknownToken_Returns401(string? token)
    {
        using var response = await RefreshAsync(token!);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_refresh_token", (await response.Read<ErrorBody>()).Error);
    }

    [Fact]
    public async Task Logout_RevokesRefreshToken()
    {
        var (_, tokens) = await RegisterAsync();

        using var logout = await Client.PostJson("/auth/logout", new { refresh_token = tokens.RefreshToken });
        using var refresh = await RefreshAsync(tokens.RefreshToken);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Logout_UnknownToken_Returns204()
    {
        using var logout = await Client.PostJson("/auth/logout", new { refresh_token = "yok" });

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
    }

    private static string Base64UrlDecode(string text)
    {
        var s = text.Replace('-', '+').Replace('_', '/');
        return Encoding.UTF8.GetString(Convert.FromBase64String(s.PadRight(s.Length + ((4 - (s.Length % 4)) % 4), '=')));
    }
}

public sealed class AuthApiInMemoryTests : AuthApiTests
{
    protected override Task<TestApi> CreateApiAsync() => Task.FromResult(new TestApi());

    [Fact]
    public async Task Guest_StoresOnlySecretHash()
    {
        var secret = TestApi.NewInstallSecret();
        using var response = await Client.PostJson("/auth/guest", new { install_secret = secret });
        var tokens = await response.Read<TokenBody>();

        var credential = Assert.Single(Api.Store.Credentials);
        Assert.Equal(tokens.AccountId, credential.AccountId);
        Assert.Equal(System.Security.Cryptography.SHA256.HashData(Convert.FromBase64String(ToBase64(secret))), credential.SecretHash);
        var stored = Assert.Single(Api.Store.Tokens);
        Assert.Equal(32, stored.TokenHash.Length);
        Assert.NotEqual(tokens.RefreshToken, Convert.ToBase64String(stored.TokenHash));
    }

    private static string ToBase64(string base64Url)
    {
        var s = base64Url.Replace('-', '+').Replace('_', '/');
        return s.PadRight(s.Length + ((4 - (s.Length % 4)) % 4), '=');
    }
}

/// <summary>
/// Gerçek PostgreSQL: her test kendi boş veritabanını açar, API açılışta migration'ı uygular, test sonunda silinir.
/// Yönetici bağlantısı ERLIK_TEST_POSTGRES'ten (CI: core-server'ın servis konteyneri).
/// </summary>
[Trait("Category", "Docker")]
public sealed class AuthApiPostgresTests : AuthApiTests
{
    private string _admin = "";
    private string _database = "";

    public static string AdminConnectionString() =>
        Environment.GetEnvironmentVariable("ERLIK_TEST_POSTGRES")
        ?? throw new InvalidOperationException(
            "ERLIK_TEST_POSTGRES tanımlı değil. Örnek: Host=127.0.0.1;Port=5432;Database=postgres;Username=erlik;Password=… (veritabanı açma yetkisi olan kullanıcı)");

    protected override async Task<TestApi> CreateApiAsync()
    {
        _admin = AdminConnectionString();
        _database = "erlik_test_" + Guid.NewGuid().ToString("N");
        await using (var connection = new NpgsqlConnection(_admin))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{_database}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        return new TestApi(new NpgsqlConnectionStringBuilder(_admin) { Database = _database }.ConnectionString);
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        if (_database.Length == 0)
        {
            return;
        }

        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(_admin);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Migration_CreatesAuthTables()
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_admin) { Database = _database }.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = 'public'", connection);
        var tables = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                tables.Add(reader.GetString(0));
            }
        }

        // Tablo listesinin tamamı Infrastructure.Tests › MigrationTests'te.
        Assert.Subset(tables.ToHashSet(), new HashSet<string> { "__EFMigrationsHistory", "accounts", "guest_credentials", "refresh_tokens" });
    }

    [Fact]
    public async Task Refresh_ConcurrentUseOfSameToken_OnlyOneWins()
    {
        using var guest = await Client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });
        var tokens = await guest.Read<TokenBody>();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => Client.PostJson("/auth/refresh", new { refresh_token = tokens.RefreshToken })));

        Assert.True(responses.Count(r => r.StatusCode == HttpStatusCode.OK) <= 1);
        foreach (var r in responses)
        {
            r.Dispose();
        }
    }
}
