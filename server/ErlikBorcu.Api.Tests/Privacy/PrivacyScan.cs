using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ErlikBorcu.Api.Tests.Privacy;

/// <summary>
/// Gizlilik taramasının (F2-07) metin araçları: kimlik ve zaman damgası maskesi, tamsayı ayıklama, JSON gezintisi.
/// </summary>
public static class PrivacyScan
{
    /// <summary>Karalık adı taşıyan alan ya da başlık adı (büyük/küçük harf, snake/camel, Türkçe/İngilizce).</summary>
    public static readonly Regex ForbiddenName = new("(?i)kara|black|dark", RegexOptions.CultureInvariant);

    /// <summary>
    /// Defterin Owed sütunu (F3-07): Kat 6'da açılır; o zamana kadar hiçbir yanıtın alanında ya da değerinde, içerik
    /// paketinde de yoktur (kilitli sekme, boş sütun ya da soru işareti bile). "allowed" gibi sözcükler eşleşmez.
    /// </summary>
    public static readonly Regex ForbiddenOwed = new(@"(?i)(?<![a-z])owed(?![a-z])", RegexOptions.CultureInvariant);

    /// <summary>
    /// Sayı sayılmayan kalıplar, bu sırayla maskelenir: UUID, ISO 8601 ve HTTP tarihleri, 16+ haneli onaltılık değerler
    /// (hash, boss_seed, trace kimliği), JWT ve rakam içeren 32+ karakterlik jetonlar (refresh token). Bunların içindeki
    /// rakam dizileri rastlantıdır; karalık sayısı sanılmasın.
    /// </summary>
    private static readonly Regex[] Masks =
    {
        new(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}"),
        new(@"\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}:\d{2}(\.\d+)?(Z|[+-]\d{2}:\d{2})?"),
        new(@"\b(Mon|Tue|Wed|Thu|Fri|Sat|Sun), \d{2} [A-Z][a-z]{2} \d{4} \d{2}:\d{2}:\d{2} GMT"),
        new(@"eyJ[\w-]*\.[\w-]*\.[\w-]*"),
        // Yenileme jetonu 32 rastgele bayttır (43 karakter base64url); ~%0,07 olasılıkla hiç rakam içermez ve aşağıdaki
        // genel kalıba girmez. Alan adıyla maskelenir: aynı kademenin iki koşusu yoksa bayt bayt ayrışırdı.
        new(@"(?<=""refresh_token""\s*:\s*"")[\w-]+(?="")"),
        new(@"\b[0-9a-fA-F]{16,}\b"),
        new(@"(?<![\w-])(?=[\w-]*\d)[\w-]{32,}(?![\w-])"),
    };

    /// <summary>Bağımsız tamsayı: önünde ve arkasında harf, rakam, alt çizgi ya da nokta olmayan rakam dizisi.</summary>
    private static readonly Regex Integer = new(@"(?<![\w.])\d+(?![\w.])");

    public static string Mask(string text)
    {
        foreach (var mask in Masks)
        {
            text = mask.Replace(text, "«id»");
        }

        return text;
    }

    /// <summary>Maskelenmiş metindeki bağımsız tamsayılar (0-10^18 arası; daha büyükleri karalık olamaz).</summary>
    public static IEnumerable<long> Integers(string text) =>
        Integer.Matches(Mask(text)).Select(m => long.TryParse(m.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1)
            .Where(n => n >= 0);

    /// <summary>
    /// JSON'daki bütün sayılar (yol, değer): sayı alanları olduğu gibi; metin alanlarının içindeki bağımsız tamsayılar
    /// "yol~sıra" ile. Dizi öğeleri sırasıyla ([0], [1]).
    /// </summary>
    public static IEnumerable<(string Path, long Value)> Numbers(JsonNode? node, string path = "$")
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (key, value) in o)
                {
                    foreach (var n in Numbers(value, path + "." + key))
                    {
                        yield return n;
                    }
                }

                break;
            case JsonArray a:
                for (var i = 0; i < a.Count; i++)
                {
                    foreach (var n in Numbers(a[i], path + "[" + i.ToString(CultureInfo.InvariantCulture) + "]"))
                    {
                        yield return n;
                    }
                }

                break;
            case JsonValue v when v.TryGetValue<long>(out var number):
                yield return (path, number);
                break;
            case JsonValue v when v.TryGetValue<double>(out var real):
                // Kesirli sayı: tam kısmı da sızıntı olabilir (ör. ölçeklenmiş çarpan).
                yield return (path, (long)Math.Truncate(Math.Abs(real)));
                break;
            case JsonValue v when v.TryGetValue<string>(out var text):
                var k = 0;
                foreach (var n in Integers(text))
                {
                    yield return (path + "~" + k++.ToString(CultureInfo.InvariantCulture), n);
                }

                break;
        }
    }

    /// <summary>JSON'daki bütün alan adları.</summary>
    public static IEnumerable<string> Keys(JsonNode? node) => node switch
    {
        JsonObject o => o.SelectMany(p => new[] { p.Key }.Concat(Keys(p.Value))),
        JsonArray a => a.SelectMany(Keys),
        _ => Array.Empty<string>(),
    };

    public static JsonNode? Parse(string body)
    {
        if (body.Length == 0)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(body);
        }
        catch (System.Text.Json.JsonException)
        {
            return JsonValue.Create(body);
        }
    }
}
