using System.Text.Json.Nodes;
using Xunit.Abstractions;

namespace ErlikCli.Tests;

/// <summary>
/// F3-04: <c>intro &lt;niyet&gt;</c> komutu, CI'nin "çalışan API'ye gerçek HTTP ile" adımındaki sırayla, girişi açık süreç içi
/// sunucuya. Giriş sürerken avlunun eylemleri ve adım atlama 409 ile reddedilir (çıkış kodu 1); süre dolunca öğretici sefer
/// toplanır, eşya eritilir, giriş biter ve sıradan sefer açılır.
/// </summary>
[Trait("Category", "Docker")]
public sealed class IntroCommandTests : CliHarness
{
    private readonly ITestOutputHelper _log;

    public IntroCommandTests(ITestOutputHelper log)
    {
        _log = log;
    }

    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["Intro:Enabled"] = "true" };

    [Fact]
    public async Task IntroCommands_InTheOrderOfTheCiStep()
    {
        Assert.Equal(0, await Run("guest", "--heir", "Er"));
        Assert.Equal(0, await Run("intro", "witness_death"));
        Assert.Equal(0, await Run("intro", "accept_name"));
        Assert.Equal(0, await Run("door", "accept", "1"));
        Assert.Contains("Kapı: accepted", Output);

        Assert.Equal(1, await Run("expedition", "start", "--minutes", "30"));
        Assert.Contains("409 intro_in_progress", Output);
        Assert.Equal(1, await Run("intro", "accept_name"));
        Assert.Contains("409 intro_step_mismatch", Output);

        Assert.Equal(0, await Run("intro", "start_tutorial"));
        Assert.Equal(0, await Run("sync", "--json"));
        Assert.Equal("tutorial_expedition", JsonNode.Parse(Output)!["intro"]!["step"]!.GetValue<string>());
        Assert.Equal(0, await Run("inventory", "list"));
        Assert.Equal(1, await Run("intro", "collect_tutorial"));
        Assert.Contains("409 not_finished", Output);

        // CI gerçek saatte burada durur; testte sunucunun saati ilerler ve giriş sonuna kadar oynanır.
        Api.Time.Advance(TimeSpan.FromSeconds(60));
        Assert.Equal(0, await Run("intro", "collect_tutorial"));
        Assert.Equal(0, await Run("sync", "--json"));
        var item = JsonNode.Parse(Output)!["inventory"]!.AsArray().Single()!["id"]!.GetValue<Guid>().ToString("N")[..8];
        Assert.Equal(0, await Run("inventory", "melt", item));
        Assert.Equal(0, await Run("sync", "--json"));
        Assert.Equal("done", JsonNode.Parse(Output)!["intro"]!["step"]!.GetValue<string>());
        Assert.Equal(1, await Run("intro", "witness_death"));
        Assert.Contains("409 intro_done", Output);
        Assert.Equal(0, await Run("expedition", "start", "--minutes", "30"));
    }

    [Theory]
    [InlineData("play-floor1")]
    [InlineData("forge-boss")]
    public async Task FloorScenarios_OnAnIntroServer_PassTheIntroFirst(string scenario)
    {
        var code = await CliAsync(FloorGateTests.Kol, scenario);
        _log.WriteLine(Output);
        Assert.True(code == 0, Output);
        Assert.Contains("Giriş kısa yoldan oynandı (death → done)", Output);
    }

    private async Task<int> Run(params string[] args)
    {
        var code = await CliAsync(null, args);
        _log.WriteLine("$ erlik " + string.Join(" ", args) + " → " + code + "\n" + Output);
        return code;
    }
}
