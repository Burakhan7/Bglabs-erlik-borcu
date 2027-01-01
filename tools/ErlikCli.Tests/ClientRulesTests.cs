using System.Reflection;
using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace ErlikCli.Tests;

/// <summary>
/// Katman kuralı (F2-09): istemci sunucuyla yalnızca HTTP üzerinden konuşur; Api, Application, Domain ve Infrastructure'a
/// referans vermez, yalnızca Core'a. Ayrıca argüman, başvuru ve biçim kuralları (ağsız).
/// </summary>
public sealed class ClientRulesTests
{
    private static readonly string[] Server = { "ErlikBorcu.Api", "ErlikBorcu.Application", "ErlikBorcu.Domain", "ErlikBorcu.Infrastructure" };

    [Fact]
    public void Cli_ReferencesOnlyCore_NeverTheServer()
    {
        var references = typeof(CliApp).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        Assert.Contains("ErlikBorcu.Core", references);
        Assert.DoesNotContain(references, r => Server.Contains(r));
        Assert.DoesNotContain(references, r => r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) || r.StartsWith("Npgsql", StringComparison.Ordinal));

        var project = XDocument.Load(Path.Combine(RepoRoot(), "tools", "ErlikCli", "ErlikCli.csproj"));
        var projects = project.Descendants("ProjectReference").Select(p => Path.GetFileName(p.Attribute("Include")!.Value.Replace('\\', '/'))).ToList();
        Assert.Equal(new[] { "ErlikBorcu.Core.csproj" }, projects);
        Assert.Empty(project.Descendants("PackageReference"));
    }

    [Fact]
    public void Cli_RebuildsTheFrozenTeamThroughCoresPublicApi_WithoutReflection()
    {
        // F3-01: dondurulan kuşamdaki affix'ler RolledAffix.Restore ile kurulur; Core'un iç kurucusuna yansımayla erişilmez.
        var sources = Directory.GetFiles(Path.Combine(RepoRoot(), "tools", "ErlikCli"), "*.cs", SearchOption.TopDirectoryOnly);
        Assert.NotEmpty(sources);
        foreach (var file in sources)
        {
            var text = File.ReadAllText(file);
            Assert.False(text.Contains("System.Reflection", StringComparison.Ordinal) || text.Contains("BindingFlags", StringComparison.Ordinal),
                $"{Path.GetFileName(file)} yansıma kullanıyor.");
        }

        Assert.Contains("RolledAffix.Restore", File.ReadAllText(Path.Combine(RepoRoot(), "tools", "ErlikCli", "BossPlayer.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void CredentialsFolder_IsIgnoredByGit()
    {
        var ignore = File.ReadAllLines(Path.Combine(RepoRoot(), ".gitignore"));
        Assert.Contains(".erlikcli/", ignore);
    }

    [Fact]
    public void Args_ParseOptionsFlagsAndPositionals()
    {
        var a = Args.Parse(new[] { "door", "replace", "1", "--server=local", "--profile", "p1", "--json", "Maren" });
        Assert.Equal(new[] { "door", "replace", "1", "Maren" }, a.Positional);
        Assert.Equal("local", a.Option("server"));
        Assert.Equal("p1", a.Option("profile"));
        Assert.True(a.Flag("json"));
        a.EnsureAllUsed();

        var b = Args.Parse(new[] { "sync", "--minutes", "x", "--lie" });
        Assert.Throws<CliException>(() => b.Int("minutes", 0));
        Assert.Throws<CliException>(b.EnsureAllUsed);
        Assert.Throws<CliException>(() => Args.Parse(new[] { "sync", "--server" }));
        Assert.Throws<CliException>(() => Args.Parse(new[] { "sync", "--json=1" }));
    }

    [Fact]
    public void Target_LocalStagingUrlAndInProcess()
    {
        var host = new CliHost { Environment = _ => null };
        Assert.Equal(new Uri(Target.LocalUrl), Target.Resolve(null, host).BaseAddress);
        Assert.Equal("local", Target.Resolve("local", host).Key);
        Assert.Contains("ERLIK_STAGING_URL", Assert.Throws<CliException>(() => Target.Resolve("staging", host)).Message);
        Assert.Throws<CliException>(() => Target.Resolve("inproc", host));
        Assert.Throws<CliException>(() => Target.Resolve("ftp://x", host));

        var staging = new CliHost { Environment = n => n == "ERLIK_STAGING_URL" ? "https://staging.example.test" : null };
        Assert.Equal(new Uri("https://staging.example.test"), Target.Resolve("staging", staging).BaseAddress);
        var env = new CliHost { Environment = n => n == "ERLIK_SERVER" ? "http://127.0.0.1:9090" : null };
        Assert.Equal("127.0.0.1_9090", Target.Resolve(null, env).Key);
    }

    [Fact]
    public void Refs_ByIndexPrefixFullIdAndName()
    {
        var a = Guid.Parse("3f2a9c1e-0000-0000-0000-000000000001");
        var b = Guid.Parse("3f2a0000-0000-0000-0000-000000000002");
        var view = new GameView(new JsonObject
        {
            ["heroes"] = new JsonArray(new JsonObject { ["id"] = a, ["name"] = "Maren" }, new JsonObject { ["id"] = b, ["name"] = "Aldric" }),
        });
        Assert.Equal(b, Refs.Hero(view, "2"));
        Assert.Equal(a, Refs.Hero(view, "3f2a9"));
        Assert.Equal(a, Refs.Hero(view, a.ToString()));
        Assert.Equal(b, Refs.Hero(view, "aldric"));
        Assert.Contains("birden fazla", Assert.Throws<CliException>(() => Refs.Hero(view, "3f2a")).Message);
        Assert.Contains("yok", Assert.Throws<CliException>(() => Refs.Hero(view, "3f2")).Message);
        Assert.Throws<CliException>(() => Refs.Hero(view, "3"));
        Assert.Throws<CliException>(() => Refs.Hero(view, "3f2a9c1e-0000-0000-0000-000000000009"));
    }

    [Fact]
    public void Format_DepthFixedAndPercent_WithoutFloatingPoint()
    {
        Assert.Equal("%50.40", Printer.Depth(5040));
        Assert.Equal("%100.00", Printer.Depth(10000));
        Assert.Equal("10.50", Printer.Fx(10_500_000));
        Assert.Equal("-0.25", Printer.Fx(-250_000));
        Assert.Equal("%7", Printer.Percent(70_000));
        Assert.Equal("%2.50", Printer.Percent(25_000));
    }

    [Fact]
    public void ChangeOneInput_ChangesExactlyOneLine()
    {
        var session = new JsonObject
        {
            ["team"] = new JsonArray(new JsonObject { ["combat_id"] = "hero_0001" }, new JsonObject { ["combat_id"] = "hero_0002" }),
        };
        var log = new[] { "hero_0001 Attack boss", "hero_0002 Defend -", "hero_0001 Skill hero_0002", "hero_0002 Attack boss" };
        var (index, forged) = Scenarios.ChangeOneInput(session, log);
        Assert.Equal(2, index);
        Assert.Equal("hero_0002 Skill hero_0002", forged[2]);
        Assert.Equal(1, log.Zip(forged).Count(p => p.First != p.Second));

        var solo = new JsonObject { ["team"] = new JsonArray(new JsonObject { ["combat_id"] = "hero_0001" }) };
        Assert.Equal("hero_0001 Defend -", Scenarios.ChangeOneInput(solo, new[] { "hero_0001 Attack boss" }).Log[0]);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ErlikBorcu.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("ErlikBorcu.sln bulunamadı.");
    }
}
