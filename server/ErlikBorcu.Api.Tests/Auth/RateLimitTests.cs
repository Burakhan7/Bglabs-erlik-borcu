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
    public async Task FullWindow_IsNotForgotten_WhenThePartitionSitsIdle()
    {
        // ASP.NET Core'un bölümlü sınırlayıcısı (gerçek zamanlı, ~100 ms'de bir) IdleDuration'ı 10 saniyeyi geçen bölümü
        // atar; yerine gelen yeni sınırlayıcının penceresi boştur. Pencere doluyken bölüm boşta sayılmamalı: yoksa sınıra
        // takılan IP 10 saniye bekleyip yeni pencere alır (10 dakikada 1 yerine 10 saniyede 1).
        using var api = Api("Guest", 1);
        using var client = api.CreateClient();
        var windowStart = (api.Time.GetUtcNow().ToUnixTimeSeconds() / 600 + 1) * 600;
        api.Time.SetUtcNow(DateTimeOffset.FromUnixTimeSeconds(windowStart + 10));

        using var first = await client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });
        api.Time.Advance(TimeSpan.FromSeconds(60));
        // Temizleyicinin en az bir kez çalışması için gerçek zaman geçer.
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        using var second = await client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
    }

    [Fact]
    public async Task Window_ResetsAfterItEnds()
    {
        // Sınırlayıcı sunucunun saatiyle (TimeProvider) işler: test gerçek süre beklemez, sahte saati ilerletir.
        using var api = Api("Guest", 1);
        using var client = api.CreateClient();
        // Bir sonraki pencerenin 10. saniyesi (pencereler Unix zamanına hizalı; sahte saat geri gidemez).
        var windowStart = (api.Time.GetUtcNow().ToUnixTimeSeconds() / 600 + 1) * 600;
        api.Time.SetUtcNow(DateTimeOffset.FromUnixTimeSeconds(windowStart + 10));

        using var first = await client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });
        using var second = await client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });
        api.Time.Advance(TimeSpan.FromSeconds(580));
        using var stillLimited = await client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });
        api.Time.Advance(TimeSpan.FromSeconds(10));
        using var third = await client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, stillLimited.StatusCode);
        Assert.Equal(HttpStatusCode.Created, third.StatusCode);
    }
}
