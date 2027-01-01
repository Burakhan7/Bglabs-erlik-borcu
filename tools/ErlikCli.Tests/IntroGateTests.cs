using Xunit.Abstractions;

namespace ErlikCli.Tests;

/// <summary>
/// F3-04'ün kapısı: "İlk 10 dakika oynanıyor: ölüm, ad, ilk kahraman, öğretici sefer, ilk eritme; metinler kanondaki gibi."
/// CLI'nin <c>play-intro</c> senaryosu girişi açık süreç içi sunucuya (gerçek PostgreSQL, sahte saat) karşı, misafirden
/// girişin sonuna ve girişi izleyen ilk dönüşe kadar oynar. CI'da core-server işinin kapı adımındadır (Category=Gate).
/// </summary>
[Trait("Category", "Gate")]
[Trait("Category", "Docker")]
public sealed class IntroGateTests : CliHarness
{
    private readonly ITestOutputHelper _log;

    public IntroGateTests(ITestOutputHelper log)
    {
        _log = log;
    }

    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["Intro:Enabled"] = "true" };

    [Fact]
    public async Task PlayIntro_FromGuest_PlaysTheFiveSteps_AndTheFirstReturn()
    {
        var code = await CliAsync(FloorGateTests.Kol, "play-intro");
        _log.WriteLine(Output);

        Assert.True(code == 0, Output);
        Assert.Contains("✓ play-intro: giriş bitti (beş adım)", Output);
        Assert.Contains("«Adın artık Erlik. Ama ben sana bir süre daha Er diyeceğim. Unvan giyilir; daha omzuna oturmadı.»", Output);
        Assert.Contains("«Gördün mü? Bir satır daha ödendi.»", Output);
        foreach (var refused in new[] { "intro_step_mismatch", "tutorial_already_started", "not_finished", "intro_done" })
        {
            Assert.Contains("409 " + refused, Output);
        }

        var account = AccountOf("play-intro");
        Assert.Equal(new[] { "5|1|1" }, await QueryAsync($"""
            SELECT g.intro_step || '|' || (SELECT count(*) FROM ledger_pages p WHERE p.account_id = g.account_id)
                || '|' || (SELECT count(*) FROM ledger_paid r WHERE r.account_id = g.account_id)
            FROM generations g WHERE g.account_id = '{account}'
            """));
        Assert.Equal(new[] { "8" }, await QueryAsync($"SELECT count(*) FROM heroes WHERE account_id = '{account}' AND status IN (0, 1)"));
    }
}
