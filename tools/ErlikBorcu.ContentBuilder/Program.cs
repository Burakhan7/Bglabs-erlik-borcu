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

        Çıkış kodu: 0 geçti, 1 kural ihlali var, 2 kullanım hatası.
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

        var loaded = Validator.Load(sheets, sheets.Replace('\\', '/').TrimEnd('/'));
        var errors = Validator.Validate(loaded, Validator.ReadExemptions(exemptions));
        var annotate = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
        foreach (var error in errors)
        {
            stdout.WriteLine(error);
            if (annotate)
            {
                // GitHub, PR'daki dosya satırının yanında gösterir.
                stdout.WriteLine($"::error file={error.File},line={Math.Max(error.Line, 1)},title={error.Rule}::{error.Message}");
            }
        }

        if (errors.Count > 0)
        {
            stdout.WriteLine($"{errors.Count} hata. İçerik geçersiz.");
            return Invalid;
        }

        var rows = loaded.Tables.Sum(t => t.Rows.Count);
        if (command == "validate")
        {
            stdout.WriteLine($"Geçti: {loaded.Tables.Count} tablo, {rows} satır.");
            return Ok;
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(output));
        if (directory != null)
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllBytes(output, PackageWriter.Write(loaded.Tables));
        stdout.WriteLine($"Paket yazıldı: {output} ({loaded.Tables.Count} tablo, {rows} satır).");
        return Ok;
    }
}
