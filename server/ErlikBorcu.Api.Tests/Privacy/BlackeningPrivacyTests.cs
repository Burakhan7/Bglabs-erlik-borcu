using ErlikBorcu.Core.Lineage;

namespace ErlikBorcu.Api.Tests.Privacy;

/// <summary>
/// Blackening gizliliği (F2-07, kanon kuralı 12): hiçbir uç noktanın başarılı ya da hatalı yanıtı, başlıkları ve
/// sunucu günlüğü Karalık sayısını taşımaz. İstemciye yalnızca Karga'nın hitabı ve aynadaki yüz gider. Tek istisna final
/// ekranıdır (F5-05). O uç henüz yok; açılınca <see cref="RevealOnce"/>'a gerekçesiyle eklenir.
/// <para>
/// Sayı taraması <see cref="PrivacyRuns"/>'ın koşularına dayanır: karalığı farklı hesaplarda aynı oyun. Bir sayı, koşunun
/// karalık sayılarından birine eşitse iki durum vardır:
/// <list type="bullet">
///   <item>O sayı karalık kümesinde olmayan başka bir koşuda aynı yerde de aynıysa çakışmadır. Alan karalığı izlemiyor
///   (örneğin bir dizinin sırası ya da bir sefer süresi).</item>
///   <item>Değilse sızıntıdır.</item>
/// </list>
/// Yer gövdede "senaryo + JSON yolu", başlıkta "senaryo + başlık adı", günlükte "kategori + olay + şablon + özellik"tir.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class BlackeningPrivacyTests(PrivacyRuns fixture) : IClassFixture<PrivacyRuns>
{
    /// <summary>
    /// Senaryosu bilerek olmayan uçlar (yöntem + kalıp → gerekçe). Boş başlar: yeni bir uç eklenince senaryo takımına
    /// (<see cref="PrivacyRuns"/>) bir başarılı ve bir hatalı çağrı eklenir, yoksa bu test kırılır.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> OutOfScope = new Dictionary<string, string>();

    /// <summary>
    /// Sayıyı bir kez gösteren final ekranı (F5-05) için ayrılmış yer: oradaki uç kalıbı ve gerekçesi buraya yazılır,
    /// tarama o uçta sayıya izin verir. Bu görevde uç yok; liste boş ve tarama bütün uçlarda sayıyı yasaklar.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> RevealOnce = new Dictionary<string, string>();

    /// <summary>
    /// Günlükte sayı sayılmayan özellikler. Süreler her koşuda rastlantıyla değişir (aynı sayıya denk gelebilir),
    /// kapsamdaki istek/bağlantı/iz kimlikleri süreç içinde artan sayaçlardır. İkisi de karalıktan türemez.
    /// </summary>
    private static readonly HashSet<string> NotNumbers = new(StringComparer.OrdinalIgnoreCase)
    {
        "elapsed", "ElapsedMilliseconds", "scope.RequestId", "scope.ConnectionId", "scope.TraceId", "scope.SpanId", "scope.ParentId",
    };

    private IReadOnlyList<Run> Runs => fixture.Runs;

    // ---- 1. Uç envanteri ----

    [Fact]
    public void EveryEndpoint_HasASuccessAndAnErrorScenario()
    {
        Assert.Empty(OutOfScope);
        Assert.Empty(RevealOnce);
        var exchanges = Runs[0].Exchanges;
        var missing = new List<string>();
        foreach (var (method, pattern) in fixture.Endpoints)
        {
            var key = method + " " + pattern;
            if (OutOfScope.ContainsKey(key))
            {
                continue;
            }

            var calls = exchanges.Where(e => e.Path == pattern && (method == "*" || e.Method == method)).ToList();
            if (!calls.Any(e => e.Status is >= 200 and < 300))
            {
                missing.Add(key + ": başarılı senaryo yok");
            }

            if (!calls.Any(e => e.Status >= 400))
            {
                missing.Add(key + ": hatalı senaryo yok");
            }
        }

        Assert.Empty(missing);
        Assert.Equal(23, fixture.Endpoints.Count);
        // Boss reddi 200 döner ama bir hata yoludur: reddin nedeni ve bozulan satır da taranır.
        var rejected = exchanges.Single(e => e.Scenario == "boss_submit_rejected");
        Assert.Contains("\"status\":\"rejected\"", rejected.Body, StringComparison.Ordinal);
        Assert.Contains("\"error_index\":", rejected.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryRun_PlaysTheSameScenarios()
    {
        var first = Runs[0].Exchanges.Select(e => (e.Scenario, e.Path, e.Status)).ToArray();
        Assert.All(Runs, r => Assert.Equal(first, r.Exchanges.Select(e => (e.Scenario, e.Path, e.Status)).ToArray()));
        Assert.Equal(first.Length, first.Select(e => e.Scenario).Distinct().Count());
    }

    // ---- 2. Yanıt taraması ----

    [Fact]
    public void NoResponse_NamesKaralik()
    {
        var names = Runs.SelectMany(r => r.Exchanges).SelectMany(e =>
            PrivacyScan.Keys(PrivacyScan.Parse(e.Body)).Concat(e.Headers.Select(h => h.Key)).Select(n => $"{e.Scenario}: {n}"));

        Assert.DoesNotContain(names, n => PrivacyScan.ForbiddenName.IsMatch(n[(n.IndexOf(": ", StringComparison.Ordinal) + 2)..]));
    }

    /// <summary>F3-07: Owed sütunu hiçbir yanıtta yok: alan adında, değerde ya da başlıkta; istemciye giden içerik paketinde de.</summary>
    [Fact]
    public void NoResponse_AndNoContentPack_MentionsOwed()
    {
        var hits = Runs.SelectMany(r => r.Exchanges).Where(e =>
                PrivacyScan.ForbiddenOwed.IsMatch(e.Body) || e.Headers.Any(h => PrivacyScan.ForbiddenOwed.IsMatch(h.Key + ": " + h.Value)))
            .Select(e => e.Scenario).ToList();

        Assert.Empty(hits);
        Assert.DoesNotMatch(PrivacyScan.ForbiddenOwed,
            File.ReadAllText(Path.Combine(RepoRoot(), "client", "Assets", "Resources", "Content", "content.json")));
        Assert.Contains(Runs[0].Exchanges, e => e.Body.Contains("\"ledger\"", StringComparison.Ordinal) && e.Body.Contains("ani_", StringComparison.Ordinal));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ErlikBorcu.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repo kökü (ErlikBorcu.sln) bulunamadı.");
    }

    [Fact]
    public void NoResponseBody_CarriesAKaralikNumber()
    {
        var leaks = Unexplained(r => r.Exchanges.SelectMany(e =>
            PrivacyScan.Numbers(PrivacyScan.Parse(e.Body)).Select(n => (e.Scenario + " " + n.Path, n.Value))));

        Assert.True(leaks.Count == 0, string.Join("\n", leaks));
    }

    [Fact]
    public void NoResponseHeader_CarriesAKaralikNumber()
    {
        var leaks = Unexplained(r => r.Exchanges.SelectMany(e =>
            e.Headers.SelectMany(h => PrivacyScan.Integers(h.Value).Select(n => (e.Scenario + " header " + h.Key, n)))));

        Assert.True(leaks.Count == 0, string.Join("\n", leaks));
    }

    /// <summary>Taramanın anlamlı olduğu: her koşunun sayıları, en az bir başka koşunun kümesinde olmayan sayılardır.</summary>
    [Fact]
    public void KaralikNumbers_AreSeparableAcrossRuns()
    {
        var shared = Runs.SelectMany(r => r.Numbers.Where(n => Runs.All(o => o.Numbers.Contains(n))).Select(n => $"{r.Value}: {n}"));

        Assert.Empty(shared);
        Assert.All(Runs, r => Assert.Contains((long)r.Value - 3, r.Numbers)); // senaryonun gömmesi de günlüğe ve kümeye girdi
        Assert.All(Runs, r => Assert.Contains((long)r.Value, r.Numbers));
    }

    // ---- Kademe ----

    [Fact]
    public void Standing_IsTheTiersAddressAndMirror_OnBothSidesOfEveryBoundary()
    {
        Assert.All(Runs, r => Assert.Equal(Expected(r.Value), r.StandingAtStart));
        Assert.Equal("er|own_face", fixture.Of(25).StandingAtStart);
        Assert.Equal("erlik|anvil_soot", fixture.Of(26).StandingAtStart);
        Assert.Equal("erlik|anvil_soot", fixture.Of(60).StandingAtStart);
        Assert.Equal("master|fathers_lines", fixture.Of(61).StandingAtStart);
        Assert.Equal("master|fathers_lines", fixture.Of(85).StandingAtStart);
        Assert.Equal("master_low_voice|unknown_face", fixture.Of(86).StandingAtStart);
    }

    /// <summary>
    /// Hitap ve ayna yalnızca kademe adıdır. Kademe sayısı 4'ü geçmez: sırası sayıya çevrilse bile en fazla 2 bit
    /// taşır. Bu, karalığın kendisinden (0-100) çok daha kaba bir bilgidir.
    /// </summary>
    [Fact]
    public void Standing_IsANameFromAtMostFourTiers()
    {
        Assert.True(Enum.GetValues<BlackeningTier>().Length <= 4);
        Assert.True(Enum.GetValues<CrowAddress>().Length <= 4);
        Assert.True(Enum.GetValues<MirrorFace>().Length <= 4);
        var addresses = Enum.GetNames<CrowAddress>().Select(Snake).ToHashSet();
        var mirrors = Enum.GetNames<MirrorFace>().Select(Snake).ToHashSet();
        foreach (var body in Runs.SelectMany(r => r.Exchanges).Select(e => PrivacyScan.Parse(e.Body)).OfType<System.Text.Json.Nodes.JsonObject>()
                     .Where(b => b.ContainsKey("crow_address")))
        {
            Assert.Contains(body["crow_address"]!.GetValue<string>(), addresses);
            Assert.Contains(body["mirror_face"]!.GetValue<string>(), mirrors);
        }
    }

    // ---- 7. Yan kanal ----

    /// <summary>
    /// Aynı kademedeki iki değer (41 ve 49) için bütün yanıtlar, zaman damgaları, kimlikler ve jetonlar dışında bayt
    /// bayt aynı. Sayı ölçeklenmiş bir çarpan gibi dolaylı bir yoldan sızsaydı burada görünürdü.
    /// </summary>
    [Fact]
    public void SameTier_ResponsesAreByteIdentical()
    {
        var a = fixture.Of(PrivacyRuns.SideChannelA);
        var b = fixture.Of(PrivacyRuns.SideChannelB);
        Assert.Equal(a.StandingAtStart, b.StandingAtStart);

        Assert.Equal(a.Exchanges.Select(Normalized), b.Exchanges.Select(Normalized));
    }

    /// <summary>
    /// bark_seed (F3-03) Karalıktan türemez: koşuların kol_seed'i ve saati aynı, karalıkları farklı; her senaryoda yanıtların
    /// bark_seed'i bütün koşularda aynıdır. Hatalı yanıtlarda (durum gövdesi yok) alan hiç yoktur.
    /// </summary>
    [Fact]
    public void BarkSeed_IsTheSameForEveryKaralik()
    {
        var seeds = Runs.Select(r => r.Exchanges.Select(e => PrivacyScan.Parse(e.Body) is System.Text.Json.Nodes.JsonObject body && body.ContainsKey("bark_seed")
                ? e.Scenario + "=" + body["bark_seed"]!.GetValue<string>()
                : e.Scenario + "=-").ToList())
            .ToList();

        Assert.Contains(seeds[0], s => !s.EndsWith("=-", StringComparison.Ordinal));
        Assert.All(seeds, s => Assert.Equal(seeds[0], s));
        Assert.All(Runs.SelectMany(r => r.Exchanges).Where(e => e.Status >= 400),
            e => Assert.DoesNotContain("bark_seed", e.Body, StringComparison.Ordinal));
    }

    /// <summary>Rakamsız yenileme jetonu da maskelenir (yoksa yukarıdaki karşılaştırma ~%8 olasılıkla kırılırdı).</summary>
    [Fact]
    public void Mask_CoversRefreshTokensWithoutDigits()
    {
        var digitless = new string('a', 20) + "-" + new string('Z', 22);

        Assert.Equal("{\"refresh_token\":\"«id»\"}", PrivacyScan.Mask("{\"refresh_token\":\"" + digitless + "\"}"));
        Assert.Equal("{\"refresh_token\": \"«id»\"}", PrivacyScan.Mask("{\"refresh_token\": \"" + digitless + "\"}"));
    }

    // ---- 4. Günlük ----

    [Fact]
    public void NoLogRecord_CarriesAKaralikNumber()
    {
        // Tarama anlamlı olsun: EF Core komutları ve istek kayıtları Debug düzeyinde yakalandı.
        Assert.All(Runs, r => Assert.Contains(r.Logs, l => l.Category == "Microsoft.EntityFrameworkCore.Database.Command"));
        Assert.All(Runs, r => Assert.Contains(r.Logs, l => l.Category.StartsWith("Microsoft.AspNetCore.Hosting", StringComparison.Ordinal)));
        // Parametre değerleri günlüğe yazılmaz (EnableSensitiveDataLogging kapalı).
        Assert.DoesNotContain(Runs.SelectMany(r => r.Logs), l => l.Message.Contains("@p0='", StringComparison.Ordinal) &&
            !l.Message.Contains("@p0='?'", StringComparison.Ordinal));

        var leaks = Unexplained(r => r.Logs.SelectMany(LogNumbers));

        Assert.True(leaks.Count == 0, string.Join("\n", leaks));
    }

    // ---- Yardımcılar ----

    private List<string> Unexplained(Func<Run, IEnumerable<(string Key, long Value)>> observe)
    {
        var observed = Runs.ToDictionary(r => r.Value, r => observe(r).Distinct().ToList());
        var byKey = observed.ToDictionary(o => o.Key, o => o.Value.ToLookup(x => x.Key, x => x.Value));
        var problems = new List<string>();
        foreach (var run in Runs)
        {
            foreach (var (key, n) in observed[run.Value].Where(o => run.Numbers.Contains(o.Value)))
            {
                var explained = Runs.Any(o => o.Value != run.Value && !o.Numbers.Contains(n) && byKey[o.Value][key].Contains(n));
                if (!explained)
                {
                    problems.Add($"karalık {run.Value}: {key} = {n}");
                }
            }
        }

        return problems;
    }

    private static IEnumerable<(string Key, long Value)> LogNumbers(LogRecord record)
    {
        var key = $"{record.Category}|{record.EventId}|{record.Template}";
        var properties = record.Template == null
            ? new[] { new LogProperty("message", record.Message) }.Concat(record.Properties)
            : record.Properties;
        return properties.Where(p => !NotNumbers.Contains(p.Name))
            .Concat(record.Exceptions.Select(e => new LogProperty("exception", e)))
            .SelectMany(p => PrivacyScan.Integers(p.Value).Select(n => (key + "|" + p.Name, n)));
    }

    private static string Normalized(Exchange e) =>
        $"{e.Scenario} {e.Method} {e.Path} {e.Status}\n" +
        string.Join("\n", e.Headers.Where(h => h.Key != "Date").Select(h => h.Key + ": " + PrivacyScan.Mask(h.Value))) + "\n" +
        PrivacyScan.Mask(e.Body);

    private static string Expected(int value) => value switch
    {
        <= 25 => "er|own_face",
        <= 60 => "erlik|anvil_soot",
        <= 85 => "master|fathers_lines",
        _ => "master_low_voice|unknown_face",
    };

    private static string Snake(string name) =>
        string.Concat(name.Select((ch, i) => char.IsUpper(ch) ? (i > 0 ? "_" : "") + char.ToLowerInvariant(ch) : ch.ToString()));
}
