using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ErlikBorcu.Api.Tests.Auth;
using ErlikBorcu.Application.Sync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ErlikBorcu.Api.Tests.Privacy;

/// <summary>
/// İşlenmeyen istisna (F2-07): Development dışında yanıt ayrıntısız bir ProblemDetails'tir. İstisnanın iletisi (burada
/// içinde karalık sayısı olan uydurma bir veri hatası), türü ve yığını istemciye gitmez. Development'ta geliştirici
/// sayfası açıktır; bu test onu da gösterir, yani yukarıdaki denetim boşuna geçmiyordur.
/// </summary>
public sealed class ErrorPageTests
{
    private const string Secret = "karalik=37 before=35 after=37";

    [Theory]
    [InlineData("Staging")]
    [InlineData("Production")]
    public async Task UnhandledException_IsADetaillessProblem_OutsideDevelopment(string environment)
    {
        var (status, type, body) = await FailingSyncAsync(environment);

        Assert.Equal(HttpStatusCode.InternalServerError, status);
        Assert.Equal("application/problem+json", type);
        var problem = JsonNode.Parse(body)!.AsObject();
        Assert.Equal(500, problem["status"]!.GetValue<int>());
        Assert.False(problem.ContainsKey("detail"));
        Assert.DoesNotContain("karalik", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);
        Assert.DoesNotContain("ErlikBorcu", body, StringComparison.Ordinal);
        Assert.DoesNotContain(PrivacyScan.Integers(body), n => n is 35 or 37);
    }

    [Fact]
    public async Task Development_ShowsTheExceptionDetail()
    {
        var (status, _, body) = await FailingSyncAsync("Development");

        Assert.Equal(HttpStatusCode.InternalServerError, status);
        Assert.Contains(Secret, body, StringComparison.Ordinal);
    }

    private static async Task<(HttpStatusCode Status, string? Type, string Body)> FailingSyncAsync(string environment)
    {
        using var api = new TestApi(environment: environment, services: s =>
        {
            s.RemoveAll<IGameStore>();
            s.AddSingleton<IGameStore>(new FailingStore());
        });
        using var client = api.CreateClient();
        using var guest = await client.PostJson("/auth/guest", new { install_secret = TestApi.NewInstallSecret() });
        var tokens = await guest.Read<TokenBody>();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/sync") { Content = JsonContent.Create(new { state_version = 0, heir_name = "Er" }) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await client.SendAsync(request);
        return (response.StatusCode, response.Content.Headers.ContentType?.MediaType, await response.Content.ReadAsStringAsync());
    }

    /// <summary>Veri bozukluğu gibi bir istisna; iletisi karalık sayısı taşır (gerçek kodda taşımaz, burada bilerek).</summary>
    private sealed class FailingStore : IGameStore
    {
        public Task<IGameSession?> OpenAsync(Guid accountId, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Karalık günlüğü tutmuyor: " + Secret);
    }
}
