using System.Text.Json;
using ErlikBorcu.ContentBuilder;

namespace ErlikBorcu.ContentBuilder.Tests;

public class ProgramTests
{
    private static string ExemptionsFile => Path.Combine(AppContext.BaseDirectory, "exemptions.txt");

    private static (int Code, string Output) Run(params string[] args)
    {
        var stdout = new StringWriter();
        var code = Program.Run(args.Concat(new[] { "--exemptions", ExemptionsFile }).ToArray(), stdout, new StringWriter());
        return (code, stdout.ToString());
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
        Assert.Equal(7, root.GetProperty("sources").GetArrayLength());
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
