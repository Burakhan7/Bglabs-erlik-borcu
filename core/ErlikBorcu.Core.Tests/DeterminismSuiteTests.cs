using System.Diagnostics;
using ErlikBorcu.Core.Determinism;
using ErlikBorcu.Core.Items;
using Xunit.Abstractions;

namespace ErlikBorcu.Core.Tests;

/// <summary>
/// F1-11 determinizm seti. Altın dosya core/determinism/golden.txt; kurallar ya da set bilinçli değiştiğinde
/// <c>ERLIK_WRITE_GOLDEN=1</c> ile yeniden yazılır.
/// </summary>
public class DeterminismSuiteTests
{
    private static readonly string GoldenPath = Path.Combine(Repo.Root, "core", "determinism", "golden.txt");

    /// <summary>tools/reference/determinism_ref.py'nin hesapladığı alt küme hash'i.</summary>
    private const string PythonSubsetHash = "ecb84f50da1341de12897b26de4d39bb75060c242c647def5a21c51019ae86ef";

    private static readonly Lazy<DeterminismReport> Report = new(DeterminismSuite.Run);

    private readonly ITestOutputHelper _output;

    public DeterminismSuiteTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void Suite_matches_golden_hash()
    {
        var watch = Stopwatch.StartNew();
        var report = Report.Value;
        _output.WriteLine($"{report.Scenarios.Count} senaryo, {watch.ElapsedMilliseconds} ms, hash {report.Hash}");

        if (Environment.GetEnvironmentVariable("ERLIK_WRITE_GOLDEN") == "1")
        {
            File.WriteAllText(GoldenPath, report.ToGoldenText());
        }

        // Python referansıyla satır satır karşılaştırmak için bütün kanonik kayıtlar.
        var dump = Environment.GetEnvironmentVariable("ERLIK_DUMP_RECORDS");
        if (!string.IsNullOrEmpty(dump))
        {
            File.WriteAllText(dump, string.Concat(report.Scenarios.Select(s => s.Record + "\n")));
        }

        var mismatch = report.CompareTo(File.ReadAllText(GoldenPath));
        Assert.True(mismatch == null, mismatch?.ToString());
    }

    [Fact]
    public void Suite_has_the_planned_mix()
    {
        var counts = Report.Value.Scenarios.GroupBy(s => s.Kind).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(DeterminismSuite.Count, Report.Value.Scenarios.Count);
        Assert.Equal(250, counts[ScenarioKind.Ordinary]);
        Assert.Equal(150, counts[ScenarioKind.Deep]);
        Assert.Equal(200, counts[ScenarioKind.Boss]);
        Assert.Equal(150, counts[ScenarioKind.Items]);
        Assert.Equal(100, counts[ScenarioKind.Anvil]);
        Assert.Equal(100, counts[ScenarioKind.Budget]);
        Assert.Equal(50, counts[ScenarioKind.Blackening]);
        Assert.Equal(Enumerable.Range(0, DeterminismSuite.Count), Report.Value.Scenarios.Select(s => s.Index));
    }

    /// <summary>Kayıtlar her türde birbirinden farklı (sabit sonuç üreten senaryo hash'i korumaz).</summary>
    [Fact]
    public void Scenarios_are_not_degenerate()
    {
        foreach (var group in Report.Value.Scenarios.GroupBy(s => s.Kind))
        {
            var distinct = group.Select(s => s.Record.Substring(s.Record.IndexOf('|', 5))).Distinct().Count();
            Assert.True(distinct * 10 >= group.Count() * 9, $"{group.Key}: {distinct}/{group.Count()} farklı");
        }

        var boss = Report.Value.Scenarios.Where(s => s.Kind == ScenarioKind.Boss).Select(s => s.Record.Split('|')[2]).ToList();
        Assert.Contains("Victory", boss);
        Assert.Contains("Defeat", boss);
        Assert.DoesNotContain(boss, b => b == "invalid");
        Assert.Contains(Report.Value.Scenarios, s => s.Kind == ScenarioKind.Deep && s.Record.Split('|')[13] == "1");
    }

    [Fact]
    public void Suite_is_repeatable_in_process()
    {
        Assert.Equal(Report.Value.Hash, DeterminismSuite.Run().Hash);
    }

    /// <summary>Bilerek kırma: bir senaryonun tek girdisi değişince hash değişir ve ilk fark o senaryoyu gösterir.</summary>
    [Theory]
    [InlineData(17, ScenarioKind.Ordinary)]
    [InlineData(333, ScenarioKind.Deep)]
    [InlineData(512, ScenarioKind.Boss)]
    [InlineData(640, ScenarioKind.Items)]
    [InlineData(801, ScenarioKind.Anvil)]
    [InlineData(901, ScenarioKind.Budget)]
    [InlineData(977, ScenarioKind.Blackening)]
    public void Changing_one_input_changes_the_hash_and_names_the_scenario(int index, ScenarioKind kind)
    {
        var tampered = DeterminismSuite.Run(index);
        Assert.NotEqual(Report.Value.Hash, tampered.Hash);

        var mismatch = tampered.CompareTo(Report.Value.ToGoldenText());
        Assert.NotNull(mismatch);
        Assert.Equal(index, mismatch!.Index);
        Assert.Equal(kind, mismatch.Kind);
        Assert.Contains($"senaryo {index} ({kind})", mismatch.ToString());
        Assert.Null(Report.Value.CompareTo(Report.Value.ToGoldenText()));
    }

    [Fact]
    public void Only_the_suite_hash_differing_is_reported()
    {
        var golden = Report.Value.ToGoldenText().Replace("suite " + Report.Value.Hash, "suite " + new string('0', 64));
        var mismatch = Report.Value.CompareTo(golden);
        Assert.NotNull(mismatch);
        Assert.Equal(-1, mismatch!.Index);
    }

    [Fact]
    public void Golden_file_uses_lf_and_has_suite_line()
    {
        var text = File.ReadAllText(GoldenPath);
        Assert.DoesNotContain("\r", text);
        Assert.Contains("suite " + Report.Value.Hash + "\n", text);
    }

    /// <summary>
    /// Python alt kümesi: sıradan 0-49, derin 250-274, boss 400-424, Karalık 950-999 kayıtlarının
    /// <c>\n</c> ile bitip birleştirilmesinin SHA-256'sı. tools/reference/determinism_ref.py aynı değeri basar.
    /// </summary>
    [Fact]
    public void Python_subset_hash_matches()
    {
        Assert.Equal(PythonSubsetHash, SubsetHash(Report.Value));
    }

    internal static string SubsetHash(DeterminismReport report)
    {
        var ranges = new[] { (0, 50), (250, 275), (400, 425), (950, 1000) };
        var records = ranges.SelectMany(r => report.Scenarios.Skip(r.Item1).Take(r.Item2 - r.Item1)).Select(s => s.Record + "\n");
        return Hashing.Sha256.HexOf(string.Concat(records));
    }

    [Fact]
    public void Item_canonical_text_matches_the_test_helper()
    {
        var pack = DeterminismSuite.LoadPack();
        var gen = new ItemGenerator(pack);
        var item = gen.Generate(pack.Layers[2], new Random.KolSeed(20261222).Gen(0).Descent(0).Sefer(1).Minute(0).CreateRandom());
        Assert.Equal(ItemGeneratorTests.Describe(item), Canonical.Item(item));
    }
}
