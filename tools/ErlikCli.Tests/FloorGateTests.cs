using Xunit.Abstractions;

namespace ErlikCli.Tests;

/// <summary>
/// Faz 2 kapısı (F2-09): "Kat 1 sonuna kadar oynanıyor; boss sonucu sahtelenmeye çalışıldığında sunucu reddediyor."
/// CLI'nin iki senaryosu süreç içi sunucuya (gerçek PostgreSQL, sahte saat) karşı, sabit kol_seed ve sabit başlangıç
/// saatiyle koşar: her koşuda aynı seferler, aynı ganimet, aynı boss savaşı. CI'da core-server işinde ayrı adımdır.
/// </summary>
[Trait("Category", "Gate")]
[Trait("Category", "Docker")]
public sealed class FloorGateTests : CliHarness
{
    private readonly ITestOutputHelper _log;

    public FloorGateTests(ITestOutputHelper log)
    {
        _log = log;
    }

    /// <summary>Sabit kol_seed: play-floor1'in bu seed ağacında Goldblack'i yendiği ve forge-boss'un ilk oturumunun da kazanılan bir savaş olduğu değer.</summary>
    public const ulong Kol = 0x5EED_F209_0000_0000UL;

    [Fact]
    public async Task PlayFloor1_FromGuest_DefeatsGoldblack()
    {
        var code = await CliAsync(Kol, "play-floor1");
        _log.WriteLine(Output);

        Assert.True(code == 0, Output);
        Assert.Contains("✓ play-floor1: Goldblack yenildi", Output);
        // Takım kuşamlı dondurulur: istemci savaşı kuşamın affix'leriyle kurar ve statları sunucununkilerle aynı bulur.
        Assert.Matches(@"dondurulan kuşam: [1-9]\d* eşya", Output);
        Assert.Contains("Kuşanma:", Output);
        var account = AccountOf("play-floor1");
        // Sunucunun kaydı: oturum kazanıldı (won = 1), katın derinliği %100 ve boss yenildi.
        Assert.Equal(new[] { "1|10000|true" }, await QueryAsync($"""
            SELECT s.status || '|' || f.depth || '|' || f.boss_defeated
            FROM boss_sessions s JOIN floor_progress f ON f.generation_id = s.generation_id AND f.layer_id = s.layer_id
            WHERE s.account_id = '{account}'
            """));
    }

    [Fact]
    public async Task ForgeBoss_ThreeForgeries_AreRejected_AndWriteNoReward()
    {
        var code = await CliAsync(Kol, "forge-boss");
        _log.WriteLine(Output);

        Assert.True(code == 0, Output);
        Assert.Contains("✓ forge-boss: üç sahte deneme de reddedildi", Output);
        var account = AccountOf("forge-boss");
        // Üç oturum da rejected (3); kazanılan oturum yok, kat temizlenmedi. (Sunucu (b)'de kaydı geçerli bulup kendi
        // hesapladığı hash'i saklar, ama yanıta yalnızca doğrulanmış sonuçta hash koyar.)
        Assert.Equal(new[] { "3", "3", "3" }, await QueryAsync($"SELECT status FROM boss_sessions WHERE account_id = '{account}' ORDER BY number"));
        Assert.Equal(new[] { "False" }, await QueryAsync($"SELECT boss_defeated FROM floor_progress WHERE account_id = '{account}'"));
        Assert.Contains("(a) Değiştirilmiş kayıt", Output);
        Assert.Contains("(b) Uydurma sonuç", Output);
        Assert.Contains("(c) Başka oturumun kaydı", Output);
    }
}
