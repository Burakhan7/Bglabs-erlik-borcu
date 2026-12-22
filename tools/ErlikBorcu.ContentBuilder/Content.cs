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

/// <summary>Bir kurala uymayan satır.</summary>
public sealed record ValidationError(string File, int Line, string Rule, string Message)
{
    public override string ToString() => $"{File}:{Line}: [{Rule}] {Message}";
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
}
