namespace ErlikCli;

/// <summary>
/// Basit argüman okuyucu: konumsal sözcükler ve <c>--ad değer</c> / <c>--ad=değer</c> seçenekleri. Değer almayan
/// bayraklar <see cref="Flags"/>'tedir.
/// </summary>
public sealed class Args
{
    private static readonly HashSet<string> Flags = new(StringComparer.Ordinal) { "json", "truth", "lie", "help", "replace" };

    private readonly Dictionary<string, string> _options = new(StringComparer.Ordinal);
    private readonly HashSet<string> _flags = new(StringComparer.Ordinal);
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);

    private Args(List<string> positional)
    {
        Positional = positional;
    }

    public IReadOnlyList<string> Positional { get; }

    public static Args Parse(IReadOnlyList<string> argv)
    {
        var positional = new List<string>();
        var args = new Args(positional);
        for (var i = 0; i < argv.Count; i++)
        {
            var a = argv[i];
            if (!a.StartsWith("--", StringComparison.Ordinal) || a.Length == 2)
            {
                positional.Add(a);
                continue;
            }

            var name = a[2..];
            string? value = null;
            var eq = name.IndexOf('=');
            if (eq >= 0)
            {
                value = name[(eq + 1)..];
                name = name[..eq];
            }

            if (Flags.Contains(name))
            {
                if (value != null)
                {
                    throw new CliException($"--{name} değer almaz.");
                }

                args._flags.Add(name);
                continue;
            }

            if (value == null)
            {
                if (i + 1 >= argv.Count)
                {
                    throw new CliException($"--{name} bir değer ister.");
                }

                value = argv[++i];
            }

            args._options[name] = value;
        }

        return args;
    }

    public string? At(int index) => index < Positional.Count ? Positional[index] : null;

    public bool Flag(string name)
    {
        _used.Add(name);
        return _flags.Contains(name);
    }

    public string? Option(string name)
    {
        _used.Add(name);
        return _options.TryGetValue(name, out var v) ? v : null;
    }

    public int Int(string name, int fallback)
    {
        var v = Option(name);
        if (v == null)
        {
            return fallback;
        }

        return int.TryParse(v, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n)
            ? n
            : throw new CliException($"--{name} bir tamsayı olmalı: {v}");
    }

    /// <summary>Komutun okumadığı seçenek ya da bayrak varsa hata (yazım yanlışı sessizce yok sayılmasın).</summary>
    public void EnsureAllUsed()
    {
        var unknown = _options.Keys.Concat(_flags).Where(k => !_used.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        if (unknown.Count > 0)
        {
            throw new CliException("Bu komut şu seçenekleri tanımıyor: " + string.Join(", ", unknown.Select(k => "--" + k)));
        }
    }
}
