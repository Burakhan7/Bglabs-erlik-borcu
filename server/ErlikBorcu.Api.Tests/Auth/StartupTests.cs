using Microsoft.Extensions.Options;

namespace ErlikBorcu.Api.Tests.Auth;

/// <summary>İmza anahtarı yoksa, base64 değilse ya da 32 bayttan kısaysa uygulama açılmaz.</summary>
public class StartupTests
{
    [Theory]
    [InlineData("")]
    [InlineData("base64-değil!")]
    [InlineData("MDEyMzQ1Njc4OTAxMjM0NTY3ODkwMTIzNDU2Nzg5MA==")] // 31 bayt
    public void App_DoesNotStart_WithMissingOrShortSigningKey(string key)
    {
        using var api = new TestApi(settings: new Dictionary<string, string?> { ["Auth:SigningKey"] = key });

        var error = Assert.ThrowsAny<Exception>(() => api.CreateClient());

        var validation = Chain(error).OfType<OptionsValidationException>().FirstOrDefault();
        Assert.NotNull(validation);
        Assert.Contains("Auth:SigningKey", validation.Message);
    }

    [Fact]
    public void App_Starts_With32ByteKey()
    {
        using var api = new TestApi(settings: new Dictionary<string, string?> { ["Auth:SigningKey"] = TestApi.NewSigningKey(32) });

        using var client = api.CreateClient();
    }

    private static IEnumerable<Exception> Chain(Exception? e)
    {
        for (; e != null; e = e.InnerException)
        {
            yield return e;
        }
    }
}
