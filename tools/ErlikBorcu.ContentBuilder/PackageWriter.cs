using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ErlikBorcu.ContentBuilder;

/// <summary>
/// Doğrulanmış tablolardan tek bir JSON içerik paketi yazar. Aynı CSV'ler her zaman bayt bayt aynı
/// paketi üretir: paketin içinde zaman damgası yoktur, sürüm CSV'lerin hash'inden gelir.
/// </summary>
public static class PackageWriter
{
    public const int FormatVersion = 1;

    public static byte[] Write(IReadOnlyList<Table> tables)
    {
        var sources = tables.Select(t => (t.Schema.FileName, Hash: Hex(SHA256.HashData(t.Bytes)))).ToArray();
        var combined = string.Concat(sources.OrderBy(s => s.FileName, StringComparer.Ordinal).Select(s => $"{s.FileName}\n{s.Hash}\n"));
        var contentHash = Hex(SHA256.HashData(Encoding.UTF8.GetBytes(combined)));

        using var stream = new MemoryStream();
        var options = new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using (var json = new Utf8JsonWriter(stream, options))
        {
            json.WriteStartObject();
            json.WriteNumber("formatVersion", FormatVersion);
            json.WriteString("contentVersion", contentHash[..12]);
            json.WriteString("contentHash", contentHash);
            json.WriteStartArray("sources");
            foreach (var (file, hash) in sources)
            {
                json.WriteStartObject();
                json.WriteString("file", file);
                json.WriteString("sha256", hash);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartObject("tables");
            foreach (var table in tables)
            {
                json.WriteStartArray(table.Schema.Name);
                foreach (var row in table.Rows)
                {
                    json.WriteStartObject();
                    foreach (var column in table.Header)
                    {
                        json.WriteString(column, row[column]);
                    }

                    json.WriteEndObject();
                }

                json.WriteEndArray();
            }

            json.WriteEndObject();
            json.WriteEndObject();
        }

        stream.WriteByte((byte)'\n');
        return NormalizeNewLines(stream.ToArray());
    }

    /// <summary>
    /// Girintili Utf8JsonWriter satır sonu olarak Environment.NewLine yazar (Windows'ta CRLF). Paket her
    /// platformda bayt bayt aynı olsun diye LF'ye çevrilir. Metin değerlerindeki satır sonları kaçışlı
    /// (\r, \n) yazıldığı için ham CR yalnızca girintiden gelir.
    /// </summary>
    private static byte[] NormalizeNewLines(byte[] json)
    {
        var result = new List<byte>(json.Length);
        for (var i = 0; i < json.Length; i++)
        {
            if (json[i] == (byte)'\r' && i + 1 < json.Length && json[i + 1] == (byte)'\n')
            {
                continue;
            }

            result.Add(json[i]);
        }

        return result.ToArray();
    }

    private static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();
}
