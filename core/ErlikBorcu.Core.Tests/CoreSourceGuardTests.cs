using System.Text.RegularExpressions;

namespace ErlikBorcu.Core.Tests;

/// <summary>
/// ErlikBorcu.Core'un kaynak kodunu tarar: yasaklar metot gövdelerinde de yakalanır (imzalara bakan
/// CoreDeterminismGuardTests'i tamamlar). Yorumlar ve metin sabitleri taranmaz.
/// </summary>
public class CoreSourceGuardTests
{
    private static readonly (string Name, Regex Pattern)[] Banned =
    {
        ("kayan noktalı ya da decimal tür", new Regex(@"\b(float|double|decimal|Single|Double|Decimal|MathF)\b")),
        ("kayan noktalı ya da decimal sabit", new Regex(@"\b\d+\.\d+([eE][+-]?\d+)?[fFdDmM]?\b|\b\d+[fFdDmM]\b")),
        ("saat", new Regex(@"\bDateTime(Offset)?\s*\.\s*(Now|UtcNow|Today)\b|\bEnvironment\s*\.\s*TickCount|\bStopwatch\b")),
        ("UnityEngine", new Regex(@"\bUnityEngine\b")),
        ("System.Random / Guid.NewGuid", new Regex(@"\bnew\s+(System\s*\.\s*)?Random\s*\(|\bGuid\s*\.\s*NewGuid\b")),
    };

    public static List<string> FindViolations(string source)
    {
        var code = StripCommentsAndStrings(source);
        var violations = new List<string>();
        var lines = code.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            foreach (var (name, pattern) in Banned)
            {
                var match = pattern.Match(lines[i]);
                if (match.Success)
                {
                    violations.Add($"{i + 1}. satır: {name} ({match.Value.Trim()})");
                }
            }
        }

        return violations;
    }

    /// <summary>Yorumları ve metin/karakter sabitlerini boşlukla değiştirir; satır numaraları korunur.</summary>
    private static string StripCommentsAndStrings(string s) =>
        Regex.Replace(
            s,
            @"//[^\n]*|/\*.*?\*/|@""(?:[^""]|"""")*""|\$?""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])+'",
            m => Regex.Replace(m.Value, @"[^\n]", " "),
            RegexOptions.Singleline);

    [Fact]
    public void CoreSources_UseNoFloatingPointClockOrUnity()
    {
        var root = FindRepositoryRoot();
        var files = Directory.GetFiles(Path.Combine(root, "core", "ErlikBorcu.Core"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToArray();
        Assert.NotEmpty(files);

        var violations = files
            .SelectMany(f => FindViolations(File.ReadAllText(f)).Select(v => $"{Path.GetRelativePath(root, f)}: {v}"))
            .ToArray();

        Assert.True(violations.Length == 0, "ErlikBorcu.Core'da yasak kullanım:\n" + string.Join("\n", violations));
    }

    [Theory]
    [InlineData("var x = 1.5f;")]
    [InlineData("double d = 0;")]
    [InlineData("var h = 2.0;")]
    [InlineData("var t = DateTime.Now;")]
    [InlineData("var t = DateTime.UtcNow;")]
    [InlineData("using UnityEngine;")]
    [InlineData("var r = new Random(1);")]
    [InlineData("var r = new System.Random();")]
    [InlineData("var g = Guid.NewGuid();")]
    [InlineData("var f = MathF.Sqrt(2);")]
    [InlineData("decimal m = 0;")]
    [InlineData("var m = 10m;")]
    [InlineData("var m = 1.5M;")]
    [InlineData("var m = System.Decimal.One;")]
    [InlineData("static long F(long x) { var t = (decimal)x; return (long)t; }")]
    public void Scanner_CatchesBannedUsage(string code)
    {
        Assert.NotEmpty(FindViolations(code));
    }

    [Theory]
    [InlineData("// float ve double yok, DateTime.Now da yok")]
    [InlineData("/* UnityEngine */ var x = 1;")]
    [InlineData("var s = \"float double 1.5\";")]
    [InlineData("const ulong G = 0x9E3779B97F4A7C15UL;")]
    [InlineData("var rng = new XorShift128Plus(1); var n = rng.NextInt(0, 10);")]
    [InlineData("namespace ErlikBorcu.Core.Random { }")]
    [InlineData("var x = Int128Math.MulDivRound(a, 1_000_000, d);")]
    [InlineData("// decimal yok")]
    public void Scanner_IgnoresCommentsStringsAndAllowedCode(string code)
    {
        Assert.Empty(FindViolations(code));
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ErlikBorcu.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("ErlikBorcu.sln bulunamadı.");
    }
}
