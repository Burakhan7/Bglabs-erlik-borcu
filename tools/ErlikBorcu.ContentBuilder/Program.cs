namespace ErlikBorcu.ContentBuilder;

public static class Program
{
    public const int Ok = 0;
    public const int Invalid = 1;
    public const int Usage = 2;

    private const string Help = """
        Kullanım: dotnet run --project tools/ErlikBorcu.ContentBuilder -- <komut> [seçenekler]

        Komutlar:
          validate   CSV'leri doğrular
          build      doğrular ve içerik paketini yazar

        Seçenekler:
          --sheets <klasör>       CSV klasörü (varsayılan: content/sheets)
          --out <dosya>           paket (varsayılan: content/dist/content.json; yalnızca build)
          --exemptions <dosya>    muafiyet listesi (varsayılan: aracın yanındaki exemptions.txt)
          --rule-levels <dosya>   kural düzeyleri (varsayılan: aracın yanındaki rule-levels.txt)

        Çıkış kodu: 0 geçti (uyarı olabilir), 1 hata düzeyinde ihlal var, 2 kullanım hatası.
        """;

    public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length == 0 || args[0] is not ("validate" or "build"))
        {
            stderr.WriteLine(Help);
            return Usage;
        }

        var command = args[0];
        var sheets = "content/sheets";
        var output = "content/dist/content.json";
        var exemptions = Path.Combine(AppContext.BaseDirectory, "exemptions.txt");
        var levelsFile = Path.Combine(AppContext.BaseDirectory, "rule-levels.txt");
        for (var i = 1; i < args.Length; i++)
        {
            if (i + 1 >= args.Length)
            {
                stderr.WriteLine($"{args[i]} için değer yok.\n\n{Help}");
                return Usage;
            }

            switch (args[i])
            {
                case "--sheets": sheets = args[++i]; break;
                case "--out": output = args[++i]; break;
                case "--exemptions": exemptions = args[++i]; break;
                case "--rule-levels": levelsFile = args[++i]; break;
                default:
                    stderr.WriteLine($"Bilinmeyen seçenek: {args[i]}\n\n{Help}");
                    return Usage;
            }
        }

        if (!Directory.Exists(sheets))
        {
            stderr.WriteLine($"CSV klasörü yok: {sheets}");
            return Usage;
        }

        if (!File.Exists(exemptions))
        {
            stderr.WriteLine($"Muafiyet listesi yok: {exemptions}");
            return Usage;
        }

        if (!File.Exists(levelsFile))
        {
            stderr.WriteLine($"Kural düzeyleri dosyası yok: {levelsFile}");
            return Usage;
        }

        Dictionary<string, Severity> levels;
        try
        {
            levels = Rules.ReadLevels(File.ReadAllLines(levelsFile));
        }
        catch (FormatException e)
        {
            stderr.WriteLine($"{levelsFile}: {e.Message}");
            return Usage;
        }

        var loaded = Validator.Load(sheets, sheets.Replace('\\', '/').TrimEnd('/'));
        var findings = Validator.Validate(loaded, Validator.ReadExemptions(exemptions), levels);
        var annotate = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
        foreach (var finding in findings)
        {
            stdout.WriteLine(finding);
            if (annotate)
            {
                // GitHub, PR'daki dosya satırının yanında gösterir.
                var kind = finding.Severity == Severity.Warning ? "warning" : "error";
                stdout.WriteLine($"::{kind} file={finding.File},line={Math.Max(finding.Line, 1)},title={finding.Rule}::{finding.Message}");
            }
        }

        var errors = findings.Count(f => f.Severity == Severity.Error);
        var warnings = findings.Count - errors;
        if (errors > 0)
        {
            stdout.WriteLine($"{errors} hata, {warnings} uyarı. İçerik geçersiz.");
            return Invalid;
        }

        var note = warnings > 0 ? $" ({warnings} uyarı)" : "";

        var rows = loaded.Tables.Sum(t => t.Rows.Count);
        if (command == "validate")
        {
            stdout.WriteLine($"Geçti{note}: {loaded.Tables.Count} tablo, {rows} satır.");
            return Ok;
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(output));
        if (directory != null)
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllBytes(output, PackageWriter.Write(loaded.Tables));
        stdout.WriteLine($"Paket yazıldı{note}: {output} ({loaded.Tables.Count} tablo, {rows} satır).");
        return Ok;
    }
}
