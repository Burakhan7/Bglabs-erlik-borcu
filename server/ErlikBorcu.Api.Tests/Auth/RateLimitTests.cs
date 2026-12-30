using System.Net;

namespace ErlikBorcu.Api.Tests.Auth;

public class RateLimitTests
{
    private static TestApi Api(string policy, int permits) => new(settings: new Dictionary<string, string?>
    {
        [$"RateLimits:{policy}:PermitLimit"] = permits.ToString(),
        [$"RateLimits:{policy}:WindowSeconds"] = "600",
    });

    [Fact]
    public async Task Guest_OverLimit_Returns429()
    {
        using var api = Api("Guest", 2);
        using var client = api.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            using var response = await client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.TooManyRequests }, statuses);
    }

    [Fact]
    public async Task Login_OverLimit_Returns429_EvenWithCorrectSecret()
    {
        using var api = Api("Login", 2);
        using var client = api.CreateClient();
        var secret = TestApi.NewInstallSecret();
        using var guest = await client.PostJson("/auth/guest", new { install_secret = secret });
        var account = (await guest.Read<TokenBody>()).AccountId;

        var statuses = new List<HttpStatusCode>();
        foreach (var s in new[] { TestApi.NewInstallSecret(), TestApi.NewInstallSecret(), secret })
        {
            using var response = await client.PostJson("/auth/login", new { account_id = account, install_secret = s });
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests }, statuses);
    }

    [Fact]
    public async Task Guest_LimitIsSeparateFromLoginAndRefresh()
    {
        using var api = Api("Guest", 1);
        using var client = api.CreateClient();
        using var guest = await client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });
        var tokens = await guest.Read<TokenBody>();
        using var limited = await client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });

        using var refresh = await client.PostJson("/auth/refresh", new { refresh_token = tokens.RefreshToken });

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
    }

    [Fact]
    public async Task Window_ResetsAfterItEnds()
    {
        using var api = new TestApi(settings: new Dictionary<string, string?>
        {
            ["RateLimits:Guest:PermitLimit"] = "1",
            ["RateLimits:Guest:WindowSeconds"] = "1",
        });
        using var client = api.CreateClient();

        // Pencere sınırlayıcının ilk istekle oluştuğu anda başlar ve izin istek işlenmeden alınır. İki istek sırayla
        // gönderilseydi soğuk başlangıçtaki ilk isteğin süresi (yavaş CI'da 1 saniyeyi aşabiliyor) ikinciyi yeni
        // pencereye düşürürdü; aynı anda gönderilince ikisi de aynı pencerede izin ister.
        var burst = await Task.WhenAll(
            client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() }),
            client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() }));
        var burstStatuses = burst.Select(r => r.StatusCode).OrderBy(s => (int)s).ToArray();
        foreach (var response in burst) response.Dispose();

        // Sınırlayıcı gerçek saati kullanır (FakeTimeProvider'ı değil); bir saniyelik pencere beklenir.
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        using var third = await client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });

        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.TooManyRequests }, burstStatuses);
        Assert.Equal(HttpStatusCode.Created, third.StatusCode);
    }
}
