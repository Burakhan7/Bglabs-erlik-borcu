using System.Text.Json.Nodes;
using Xunit.Abstractions;

namespace ErlikCli.Tests;

/// <summary>
/// Her komut, ayrı CLI çağrılarıyla (kimlik dosyadan okunur, jeton yenilenir) süreç içi sunucuya karşı. Saat testte
/// <c>Api.Time</c> ile ilerler; CLI'nin sunucu saatini değiştiren bir yolu yoktur.
/// </summary>
[Trait("Category", "Docker")]
public sealed class CommandTests : CliHarness
{
    private readonly ITestOutputHelper _log;

    public CommandTests(ITestOutputHelper log)
    {
        _log = log;
    }

    [Fact]
    public async Task EveryCommand_AgainstTheInProcessServer()
    {
        var kol = FloorGateTests.Kol;

        // guest: hesap açılır, kimlik dosyaya yazılır; sır ve jetonlar çıktıya hiç düşmez.
        Assert.Equal(0, await RunAsync(kol, "guest", "--heir", "Er"));
        Assert.Contains("Misafir hesap açıldı", Output);
        var credentials = JsonNode.Parse(File.ReadAllText(CredentialsFile("default")))!;
        foreach (var secret in new[] { "install_secret", "refresh_token", "access_token" })
        {
            Assert.DoesNotContain(credentials[secret]!.GetValue<string>(), Output);
        }

        Assert.Equal(2, await RunAsync(kol, "guest"));
        Assert.Contains("zaten bir hesap var", Output);

        // sync --json: ham yanıt.
        Assert.Equal(0, await RunAsync(kol, "sync", "--json"));
        var state = JsonNode.Parse(Output)!;
        Assert.Equal("Er", state["generation"]!["heir_name"]!.GetValue<string>());
        Assert.Single(state["lodge"]!["door"]!.AsArray());

        Assert.Equal(0, await RunAsync(kol, "door", "accept", "1"));
        Assert.Contains("Kapı: accepted", Output);

        // Sıradan sefer: bitmeden toplanamaz (409), süre dolunca toplanır.
        Assert.Equal(0, await RunAsync(kol, "expedition", "start", "--minutes", "120", "--heroes", "Maren,Aldric,Tolun"));
        Assert.Equal(1, await RunAsync(kol, "expedition", "collect"));
        Assert.Contains("409 not_finished", Output);
        Api.Time.Advance(TimeSpan.FromMinutes(121));
        Assert.Equal(0, await RunAsync(kol, "expedition", "collect", "--queue", "0"));
        Assert.Contains("Dönüş (ordinary 0): tamam", Output);
        Assert.Contains("boss kapısı açık", Output);

        // Envanter: affix'li bir eşyayı kuşan, reroll, çıkar, erit.
        Assert.Equal(0, await RunAsync(kol, "sync", "--json"));
        state = JsonNode.Parse(Output)!;
        var item = state["inventory"]!.AsArray().First(i => i!["rarity"]!.GetValue<string>() != "common")!["id"]!.GetValue<Guid>().ToString("N")[..8];
        Assert.Equal(0, await RunAsync(kol, "inventory", "list"));
        Assert.Contains(item, Output);
        Assert.Equal(0, await RunAsync(kol, "inventory", "equip", item, "Maren"));
        Assert.Contains("Maren kuşanmış", Output);
        Assert.Equal(0, await RunAsync(kol, "inventory", "reroll", item));
        Assert.Contains("Kara Örs: reroll", Output);
        Assert.Equal(1, await RunAsync(kol, "inventory", "melt", item));
        Assert.Contains("409 item_equipped", Output);
        Assert.Equal(0, await RunAsync(kol, "inventory", "unequip", item));
        Assert.Equal(0, await RunAsync(kol, "inventory", "melt", item));
        Assert.Contains("Kara Örs: melt", Output);

        // Kapı: dönüşte kadro alt sınırından gelen kahraman birinin yerine alınır (Sarya: başlangıçtaki şablon kahraman, F3-01).
        Assert.Equal(0, await RunAsync(kol, "door", "replace", "1", "Sarya"));
        Assert.Contains("Kapı: accepted", Output);
        Assert.Contains("ayrılan", Output);

        // Boss: aç, bırak; yeniden aç, yerelde oynatıp gönder. Sahte sonuç (--claim/--hash) reddedilir.
        Assert.Equal(0, await RunAsync(kol, "boss", "start"));
        Assert.Contains("Boss oturumu", Output);
        Assert.Equal(0, await RunAsync(kol, "boss", "abandon"));
        Assert.Contains("Boss sonucu: abandoned", Output);
        Assert.Equal(2, await RunAsync(kol, "boss", "abandon"));
        Assert.Contains("Açık boss oturumu yok", Output);
        Assert.Equal(0, await RunAsync(kol, "boss", "start", "--layer", "kat_0001"));
        Assert.Equal(0, await RunAsync(kol, "boss", "submit", "--claim", "victory", "--hash", new string('0', 64)));
        Assert.Contains("Boss sonucu: rejected", Output);
        Assert.Equal(0, await RunAsync(kol, "boss", "start"));
        Assert.Equal(0, await RunAsync(kol, "boss", "submit"));
        Assert.Contains("Yerel savaş (Core, otomatik oyuncu)", Output);
        Assert.Matches("Boss sonucu: (won|lost)", Output);

        // Derin sefer: risk ekranındaki seçim zorunlu; 120 dakika sonra toplanır, düşen varsa karar verilir.
        Assert.Equal(2, await RunAsync(kol, "deep", "start"));
        Assert.Equal(0, await RunAsync(kol, "deep", "start", "--truth", "--heroes", "Maren"));
        Assert.Contains("Derin sefer:", Output);
        Api.Time.Advance(TimeSpan.FromMinutes(121));
        Assert.Equal(0, await RunAsync(kol, "deep", "collect"));
        Assert.Equal(0, await RunAsync(kol, "sync", "--json"));
        var pending = JsonNode.Parse(Output)!["locks"]!["pending_deaths"]!.AsArray();
        if (pending.Count > 0)
        {
            Assert.Equal(0, await RunAsync(kol, "death", "bury", pending[0]!.GetValue<Guid>().ToString()));
        }
        else
        {
            Assert.Equal(1, await RunAsync(kol, "death", "melt", "Maren"));
            Assert.Contains("409 not_fallen", Output);
        }

        // Kapıda bekleyen varsa geri çevir.
        Assert.Equal(0, await RunAsync(kol, "sync", "--json"));
        if (JsonNode.Parse(Output)!["lodge"]!["door"]!.AsArray().Count > 0)
        {
            Assert.Equal(0, await RunAsync(kol, "door", "decline", "1"));
            Assert.Contains("Kapı: declined", Output);
        }

        // Kullanım hataları ağa çıkmadan düşer.
        Assert.Equal(2, await RunAsync(kol, "sync", "--bogus", "x"));
        Assert.Contains("--bogus", Output);
        Assert.Equal(2, await RunAsync(kol, "fly"));
        Assert.Equal(2, await RunAsync(kol, "inventory", "equip"));
    }

    [Fact]
    public async Task ExpiredTokens_AreRenewed_FromTheCredentialsFile()
    {
        Assert.Equal(0, await RunAsync(null, "guest"));
        // JWT 15 dakika, refresh jetonu günlerce geçerli: sunucu saati bir gün ilerleyince JWT düşer, refresh yeniler.
        Api.Time.Advance(TimeSpan.FromDays(1));
        var before = JsonNode.Parse(File.ReadAllText(CredentialsFile("default")))!["refresh_token"]!.GetValue<string>();
        Assert.Equal(0, await RunAsync(null, "sync"));
        Assert.NotEqual(before, JsonNode.Parse(File.ReadAllText(CredentialsFile("default")))!["refresh_token"]!.GetValue<string>());
        // Refresh jetonu da geçersizse kurulum sırrıyla yeniden girilir.
        var file = JsonNode.Parse(File.ReadAllText(CredentialsFile("default")))!;
        file["refresh_token"] = new string('A', 43);
        File.WriteAllText(CredentialsFile("default"), file.ToJsonString());
        Api.Time.Advance(TimeSpan.FromHours(1));
        Assert.Equal(0, await RunAsync(null, "sync"));
        Assert.Contains("Sürüm", Output);
    }

    private async Task<int> RunAsync(ulong? kol, params string[] args)
    {
        var code = await CliAsync(kol, args);
        _log.WriteLine($"$ erlik {string.Join(' ', args)}  → {code}");
        _log.WriteLine(Output);
        return code;
    }
}
