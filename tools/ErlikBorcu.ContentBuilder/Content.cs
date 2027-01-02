namespace ErlikBorcu.ContentBuilder;

/// <summary>Tablodaki bir satır; sütun adıyla okunur.</summary>
public sealed class Row
{
    private readonly IReadOnlyDictionary<string, int> _index;
    private readonly IReadOnlyList<string> _fields;

    public Row(int line, IReadOnlyDictionary<string, int> index, IReadOnlyList<string> fields)
    {
        Line = line;
        _index = index;
        _fields = fields;
    }

    public int Line { get; }

    public string this[string column] =>
        _index.TryGetValue(column, out var i) && i < _fields.Count ? _fields[i] : "";
}

public sealed record Table(TableSchema Schema, string Path, string[] Header, byte[] Bytes, List<Row> Rows);

public enum Severity
{
    Error,
    Warning,
}

/// <summary>Bir kurala uymayan satır. Düzeyi kural düzeyleri dosyası belirler.</summary>
public sealed record ValidationError(string File, int Line, string Rule, string Message, Severity Severity = Severity.Error)
{
    public override string ToString() =>
        $"{File}:{Line}: [{Rule}] {(Severity == Severity.Warning ? "uyarı: " : "")}{Message}";
}

public static class Rules
{
    public const string Csv = "csv";
    public const string Header = "baslik";
    public const string LineLength = "satir-uzunlugu";
    public const string LinesPerTrigger = "replik-sayisi";
    public const string Glossary = "sozluk";
    public const string Required = "zorunlu-sutun";
    public const string IdFormat = "kimlik-bicimi";
    public const string UniqueId = "benzersiz-kimlik";
    public const string Reference = "baglanti";

    /// <summary>Replik koşulu Core'un sözdizimine uyar (BarkConditions): bilinen anahtar, geçerli işlem ve değer.</summary>
    public const string Condition = "kosul";

    /// <summary>Crow'un bir tetikleyicisinde bir hitap (er, erlik, master) için hiç satır yok.</summary>
    public const string MissingAddress = "eksik-hitap";

    /// <summary>Kural 16: satış etiketli (satis) satır hiçbir hikâye karakterine verilmez.</summary>
    public const string Sales = "satis";

    /// <summary>Ata anıları: ata bir boss'un sözlük kaydıdır, sıra 1'den boşluksuz artar; ad_uydurma boş ya da evet.</summary>
    public const string Memory = "ani";

    /// <summary>
    /// Kat 1 içeriği (F3-08): boss statları ve hamleleri birlikte, kormos ve dalga, yüzleşme bölümleri (sahne 6-10, özet 1-2,
    /// karşılama durumları), sıralar 1'den boşluksuz.
    /// </summary>
    public const string Floor = "kat-icerigi";

    public static readonly string[] All =
    {
        Csv, Header, LineLength, LinesPerTrigger, Glossary, Required, IdFormat, UniqueId, Reference, Condition, MissingAddress, Sales, Memory, Floor,
    };

    /// <summary>"kural = hata|uyari" satırlarını okur; listede olmayan kural hatadır.</summary>
    public static Dictionary<string, Severity> ReadLevels(IEnumerable<string> lines)
    {
        var levels = new Dictionary<string, Severity>(StringComparer.Ordinal);
        var number = 0;
        foreach (var raw in lines)
        {
            number++;
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || !All.Contains(parts[0]))
            {
                throw new FormatException($"{number}. satır: \"{line}\" geçerli bir \"kural = düzey\" değil. Kurallar: {string.Join(", ", All)}");
            }

            levels[parts[0]] = parts[1] switch
            {
                "hata" => Severity.Error,
                "uyari" => Severity.Warning,
                _ => throw new FormatException($"{number}. satır: düzey \"{parts[1]}\" olamaz; hata ya da uyari yaz."),
            };
        }

        return levels;
    }
}
