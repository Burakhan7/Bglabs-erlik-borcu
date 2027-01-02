using System.Text.Json;
using ErlikBorcu.ContentBuilder;

namespace ErlikBorcu.ContentBuilder.Tests;

public class ProgramTests
{
    private static string ExemptionsFile => Path.Combine(AppContext.BaseDirectory, "exemptions.txt");

    /// <summary>Düzey dosyası verilmezse her kural hata sayılır (boş dosya).</summary>
    private static (int Code, string Output) Run(params string[] args)
    {
        var levels = Path.Combine(Path.GetTempPath(), "erlik-levels-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(levels, "");
        try
        {
            return RunWith(args.Concat(new[] { "--rule-levels", levels }).ToArray());
        }
        finally
        {
            File.Delete(levels);
        }
    }

    private static (int Code, string Output) RunWith(params string[] args)
    {
        var stdout = new StringWriter();
        var code = Program.Run(args.Concat(new[] { "--exemptions", ExemptionsFile }).ToArray(), stdout, new StringWriter());
        return (code, stdout.ToString());
    }

    private static (int Code, string Output) RunWithLevels(string levels, params string[] args)
    {
        var path = Path.Combine(Path.GetTempPath(), "erlik-levels-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(path, levels);
        try
        {
            return RunWith(args.Concat(new[] { "--rule-levels", path }).ToArray());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void RuleAtWarningLevel_IsPrinted_ButDoesNotFail()
    {
        using var content = new TestContent();
        content.Replace("replikler.csv", "rep_0005,soz_0001,on_item_melt", "rep_0005,soz_0001,on_item_burn");

        var (code, output) = RunWithLevels("replik-sayisi = uyari\n", "validate", "--sheets", content.Directory);

        Assert.Equal(Program.Ok, code);
        Assert.Contains("[replik-sayisi] uyarı: \"on_item_melt\" için 4 replik", output);
        Assert.Contains("Geçti (2 uyarı)", output);
    }

    [Fact]
    public void RuleAtErrorLevel_Fails()
    {
        using var content = new TestContent();
        content.Replace("replikler.csv", "rep_0005,soz_0001,on_item_melt", "rep_0005,soz_0001,on_item_burn");

        var (code, output) = RunWithLevels("replik-sayisi = hata\n", "validate", "--sheets", content.Directory);

        Assert.Equal(Program.Invalid, code);
        Assert.Contains("2 hata, 0 uyarı", output);
    }

    [Fact]
    public void WarningsDoNotHideErrors()
    {
        using var content = new TestContent();
        content.Replace("replikler.csv", "rep_0005,soz_0001,on_item_melt", "rep_0005,soz_0001,on_item_burn");
        content.Replace("katlar.csv", "boss_0001", "boss_0009");

        var (code, output) = RunWithLevels("replik-sayisi = uyari\n", "validate", "--sheets", content.Directory);

        Assert.Equal(Program.Invalid, code);
        Assert.Contains("1 hata, 2 uyarı", output);
    }

    [Theory]
    [InlineData("replik-sayisi = sessiz\n")]
    [InlineData("olmayan-kural = uyari\n")]
    [InlineData("replik-sayisi\n")]
    public void InvalidRuleLevelsFile_IsUsageError(string levels)
    {
        using var content = new TestContent();
        Assert.Equal(Program.Usage, RunWithLevels(levels, "validate", "--sheets", content.Directory).Code);
    }

    [Fact]
    public void ShippedRuleLevels_MakeLinesPerTriggerAWarning()
    {
        var levels = Rules.ReadLevels(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "rule-levels.txt")));
        Assert.Equal(Severity.Warning, levels[Rules.LinesPerTrigger]);
        Assert.Single(levels);
    }

    [Fact]
    public void Validate_ValidContent_ReturnsZero()
    {
        using var content = new TestContent();
        Assert.Equal(Program.Ok, Run("validate", "--sheets", content.Directory).Code);
    }

    [Fact]
    public void Validate_InvalidContent_ReturnsNonZero_AndNamesFileLineAndRule()
    {
        using var content = new TestContent();
        content.Replace("katlar.csv", "boss_0001", "boss_0009");

        var (code, output) = Run("validate", "--sheets", content.Directory);

        Assert.Equal(Program.Invalid, code);
        Assert.Contains("katlar.csv:2: [baglanti]", output);
    }

    [Fact]
    public void Build_WritesPackageWithVersionAndSourceHashes()
    {
        using var content = new TestContent();
        var output = Path.Combine(content.Directory, "dist", "content.json");

        Assert.Equal(Program.Ok, Run("build", "--sheets", content.Directory, "--out", output).Code);

        using var json = JsonDocument.Parse(File.ReadAllBytes(output));
        var root = json.RootElement;
        Assert.Equal(1, root.GetProperty("formatVersion").GetInt32());
        Assert.Equal(12, root.GetProperty("contentVersion").GetString()!.Length);
        Assert.Equal(12, root.GetProperty("sources").GetArrayLength());
        Assert.All(root.GetProperty("sources").EnumerateArray(), s => Assert.Equal(64, s.GetProperty("sha256").GetString()!.Length));
        Assert.Equal("Goldblack", root.GetProperty("tables").GetProperty("bosslar")[0].GetProperty("ad").GetString());
    }

    [Fact]
    public void Build_IsDeterministic_AndVersionFollowsContent()
    {
        using var content = new TestContent();
        var a = Path.Combine(content.Directory, "a.json");
        var b = Path.Combine(content.Directory, "b.json");
        var c = Path.Combine(content.Directory, "c.json");

        Run("build", "--sheets", content.Directory, "--out", a);
        Run("build", "--sheets", content.Directory, "--out", b);
        content.Replace("affixler.csv", ",100", ",90");
        Run("build", "--sheets", content.Directory, "--out", c);

        Assert.Equal(File.ReadAllBytes(a), File.ReadAllBytes(b));
        Assert.NotEqual(Version(a), Version(c));

        // Satır sonu her platformda LF: Windows'ta üretilen paket Linux'takiyle aynı bayttır.
        Assert.DoesNotContain((byte)'\r', File.ReadAllBytes(a));

        static string Version(string path) =>
            JsonDocument.Parse(File.ReadAllBytes(path)).RootElement.GetProperty("contentVersion").GetString()!;
    }

    [Fact]
    public void Build_InvalidContent_WritesNothing()
    {
        using var content = new TestContent();
        content.Replace("katlar.csv", "boss_0001", "boss_0009");
        var output = Path.Combine(content.Directory, "content.json");

        Assert.Equal(Program.Invalid, Run("build", "--sheets", content.Directory, "--out", output).Code);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void UnknownCommand_ReturnsUsageError()
    {
        Assert.Equal(Program.Usage, Program.Run(new[] { "deploy" }, new StringWriter(), new StringWriter()));
    }
}
