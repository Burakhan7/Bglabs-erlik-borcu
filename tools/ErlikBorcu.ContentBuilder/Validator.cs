using ErlikBorcu.Core.Barks;
using System.Text.RegularExpressions;

namespace ErlikBorcu.ContentBuilder;

public sealed record LoadResult(List<Table> Tables, List<ValidationError> Errors);

public static class Validator
{
    /// <summary>Tabloları okur. Okunamayan dosya ya da eksik sütun, hata olarak döner.</summary>
    public static LoadResult Load(string sheetsDirectory, string displayDirectory)
    {
        var tables = new List<Table>();
        var errors = new List<ValidationError>();
        foreach (var schema in Schema.Tables)
        {
            var path = Path.Combine(sheetsDirectory, schema.FileName);
            var display = displayDirectory.Length == 0 ? schema.FileName : $"{displayDirectory}/{schema.FileName}";
            if (!File.Exists(path))
            {
                errors.Add(new ValidationError(display, 0, Rules.Csv, "dosya yok"));
                continue;
            }

            var bytes = File.ReadAllBytes(path);
            List<CsvRecord> records;
            try
            {
                records = Csv.Parse(new System.Text.UTF8Encoding(false, true).GetString(bytes));
            }
            catch (Exception e) when (e is FormatException or System.Text.DecoderFallbackException)
            {
                errors.Add(new ValidationError(display, 0, Rules.Csv, e is FormatException ? e.Message : "UTF-8 değil"));
                continue;
            }

            if (records.Count == 0)
            {
                errors.Add(new ValidationError(display, 1, Rules.Header, "dosya boş"));
                continue;
            }

            var header = records[0].Fields.ToArray();
            var missing = schema.Columns.Except(header).ToArray();
            var unknown = header.Except(schema.Columns).ToArray();
            if (missing.Length > 0)
            {
                errors.Add(new ValidationError(display, 1, Rules.Header, "eksik sütun: " + string.Join(", ", missing)));
            }

            if (unknown.Length > 0)
            {
                errors.Add(new ValidationError(display, 1, Rules.Header, "bilinmeyen sütun: " + string.Join(", ", unknown)));
            }

            if (missing.Length > 0)
            {
                continue;
            }

            var index = header.Select((h, i) => (h, i)).GroupBy(x => x.h).ToDictionary(g => g.Key, g => g.First().i);
            var rows = new List<Row>();
            foreach (var record in records.Skip(1))
            {
                if (record.Fields.Count != header.Length)
                {
                    errors.Add(new ValidationError(display, record.Line, Rules.Csv,
                        $"{record.Fields.Count} alan var, başlıkta {header.Length} sütun var"));
                    continue;
                }

                rows.Add(new Row(record.Line, index, record.Fields));
            }

            tables.Add(new Table(schema, display, header, bytes, rows));
        }

        return new LoadResult(tables, errors);
    }

    public static List<ValidationError> Validate(
        LoadResult loaded,
        IEnumerable<string> exemptions,
        IReadOnlyDictionary<string, Severity>? levels = null)
    {
        var errors = new List<ValidationError>(loaded.Errors);
        var byName = loaded.Tables.ToDictionary(t => t.Schema.Name);
        var ids = new Dictionary<string, HashSet<string>>();

        foreach (var table in loaded.Tables)
        {
            var s = table.Schema;
            var idFormat = new Regex("^" + Regex.Escape(s.IdPrefix) + @"\d{4}$", RegexOptions.CultureInvariant);
            var seen = new Dictionary<string, int>();
            foreach (var row in table.Rows)
            {
                foreach (var column in s.Required.Where(c => row[c].Trim().Length == 0))
                {
                    errors.Add(new ValidationError(table.Path, row.Line, Rules.Required, $"{column} boş"));
                }

                var id = row["id"];
                if (id.Length == 0)
                {
                    continue;
                }

                if (!idFormat.IsMatch(id))
                {
                    errors.Add(new ValidationError(table.Path, row.Line, Rules.IdFormat, $"\"{id}\" {s.IdPrefix}NNNN biçiminde değil"));
                }

                if (seen.TryGetValue(id, out var firstLine))
                {
                    errors.Add(new ValidationError(table.Path, row.Line, Rules.UniqueId, $"\"{id}\" {firstLine}. satırda da var"));
                }
                else
                {
                    seen[id] = row.Line;
                }
            }

            ids[s.Name] = seen.Keys.ToHashSet(StringComparer.Ordinal);
        }

        foreach (var table in loaded.Tables)
        {
            foreach (var reference in table.Schema.References)
            {
                foreach (var row in table.Rows)
                {
                    var target = reference.TargetTable(row);
                    var value = row[reference.Column];
                    if (target == null || value.Length == 0 || !ids.TryGetValue(target, out var targetIds))
                    {
                        continue;
                    }

                    if (!targetIds.Contains(value))
                    {
                        errors.Add(new ValidationError(table.Path, row.Line, Rules.Reference,
                            $"{reference.Column} = \"{value}\", {target}.csv'de böyle bir kimlik yok"));
                    }
                }
            }
        }

        foreach (var table in loaded.Tables)
        {
            foreach (var row in table.Rows)
            {
                foreach (var column in table.Schema.TextColumns)
                {
                    foreach (var line in row[column].Split('\n'))
                    {
                        var length = line.EnumerateRunes().Count();
                        if (length > Schema.MaxLineLength)
                        {
                            errors.Add(new ValidationError(table.Path, row.Line, Rules.LineLength,
                                $"{column}: {length} karakter, en fazla {Schema.MaxLineLength}"));
                        }
                    }
                }
            }
        }

        if (byName.TryGetValue("replikler", out var lines))
        {
            // Hikâye anı tetikleyicileri (on_intro_…) kanondaki tek satırdır; çeşitleme istenmez.
            foreach (var group in lines.Rows.Where(r => r["tetikleyici"].Length > 0 && !Core.Content.Bark.IsStoryTrigger(r["tetikleyici"]))
                .GroupBy(r => r["tetikleyici"]))
            {
                var count = group.Count();
                if (count < Schema.MinLinesPerTrigger)
                {
                    errors.Add(new ValidationError(lines.Path, group.First().Line, Rules.LinesPerTrigger,
                        $"\"{group.Key}\" için {count} replik var, en az {Schema.MinLinesPerTrigger} gerekir"));
                }
            }
        }

        if (byName.TryGetValue("replikler", out var barks))
        {
            ValidateBarks(barks, byName.TryGetValue("sozluk", out var terms) ? terms : null, errors);
        }

        if (byName.TryGetValue("anilar", out var memories))
        {
            ValidateMemories(memories, byName.TryGetValue("bosslar", out var lords) ? lords : null, errors);
        }

        if (byName.TryGetValue("bosslar", out var bosses))
        {
            foreach (var row in bosses.Rows.Where(r => r["ad_uydurma"] is not ("" or "evet")))
            {
                errors.Add(new ValidationError(bosses.Path, row.Line, Rules.Memory, $"ad_uydurma = \"{row["ad_uydurma"]}\": boş ya da evet olmalı"));
            }
        }

        if (byName.TryGetValue("sozluk", out var glossary))
        {
            var scanner = new ProperNounScanner(glossary.Rows.Select(r => r["terim"]), exemptions);
            foreach (var table in loaded.Tables)
            {
                foreach (var row in table.Rows)
                {
                    foreach (var column in table.Schema.TextColumns.Concat(table.Schema.NameColumns))
                    {
                        var text = row[column];
                        if (table.Schema.Name == "sozluk" && column == "tanim")
                        {
                            text = ProperNounScanner.StripOldNameNote(text);
                        }

                        foreach (var term in scanner.FindUnknown(text).Distinct())
                        {
                            errors.Add(new ValidationError(table.Path, row.Line, Rules.Glossary,
                                $"{column}: \"{term}\" sözlükte yok (özel ad değilse muafiyet listesine ekle)"));
                        }
                    }
                }
            }
        }

        return errors
            .Select(e => levels != null && levels.TryGetValue(e.Rule, out var level) ? e with { Severity = level } : e)
            .OrderBy(e => Array.FindIndex(Schema.Tables, t => e.File.EndsWith(t.FileName, StringComparison.Ordinal)))
            .ThenBy(e => e.Line)
            .ToList();
    }

    /// <summary>Crow'un hitapları: her tetikleyicide her biri için en az bir satır olmalı (yazım bütçesi 5 × 3).</summary>
    public static readonly string[] CrowAddresses = { "er", "erlik", "master" };

    /// <summary>Hikâye karakterlerinin sözlük türleri (kural 16: hiçbiri satış yapmaz).</summary>
    private static readonly string[] StoryKinds = { "karakter", "ata" };

    private static void ValidateBarks(Table barks, Table? glossary, List<ValidationError> errors)
    {
        // Yinelenen kimliği benzersiz-kimlik kuralı bildirir; burada ilki yeter.
        var kinds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in glossary?.Rows ?? Enumerable.Empty<Row>())
        {
            kinds.TryAdd(row["id"], row["tur"]);
        }

        var crowLines = new List<(Row Row, BarkAddress? Address)>();
        foreach (var row in barks.Rows)
        {
            BarkCondition condition;
            try
            {
                condition = BarkConditions.Parse(row["kosul"]);
            }
            catch (FormatException e)
            {
                errors.Add(new ValidationError(barks.Path, row.Line, Rules.Condition, $"kosul: {e.Message}"));
                continue;
            }

            var sales = row["kanon_etiketleri"].Split('|').Contains(Core.Content.Bark.SalesTag);
            if (sales && kinds.TryGetValue(row["konusan"], out var kind) && StoryKinds.Contains(kind))
            {
                errors.Add(new ValidationError(barks.Path, row.Line, Rules.Sales,
                    $"satış etiketli satır hikâye karakterine ({row["konusan"]}) verilemez (kural 16)"));
            }

            if (row["konusan"] == BarkEngine.Crow.Value && !sales && row["tetikleyici"].Length > 0)
            {
                crowLines.Add((row, condition.Address));
            }
        }

        // Hikâye anı tetikleyicisi tek hitapla söylenir (giriş Er'e); üç hitap istenmez.
        foreach (var trigger in crowLines.Where(l => !Core.Content.Bark.IsStoryTrigger(l.Row["tetikleyici"]))
            .GroupBy(l => l.Row["tetikleyici"], StringComparer.Ordinal))
        {
            foreach (var address in CrowAddresses)
            {
                var wanted = BarkConditions.AddressOf(address);
                if (!trigger.Any(l => l.Address == null || l.Address == wanted))
                {
                    errors.Add(new ValidationError(barks.Path, trigger.First().Row.Line, Rules.MissingAddress,
                        $"\"{trigger.Key}\" için Crow'un \"{address}\" hitabında satır yok"));
                }
            }
        }
    }

    /// <summary>
    /// Ata anıları: anısı olan ata bir katın efendisidir (bosslar.sozluk_id); her atanın sırası 1'den boşluksuz artar.
    /// Sıra, izli eritmenin hangi anıyı açtığını belirler (Core: LedgerMemories).
    /// </summary>
    private static void ValidateMemories(Table memories, Table? bosses, List<ValidationError> errors)
    {
        var lords = (bosses?.Rows ?? new List<Row>()).Select(r => r["sozluk_id"]).ToHashSet(StringComparer.Ordinal);
        var orders = new List<(Row Row, string Ancestor, int Order)>();
        foreach (var row in memories.Rows)
        {
            var ancestor = row["ata"];
            if (ancestor.Length > 0 && bosses != null && !lords.Contains(ancestor))
            {
                errors.Add(new ValidationError(memories.Path, row.Line, Rules.Memory, $"ata = \"{ancestor}\" hiçbir boss'un sözlük kaydı değil"));
            }

            if (!int.TryParse(row["sira"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var order)
                || order < 1)
            {
                if (row["sira"].Length > 0)
                {
                    errors.Add(new ValidationError(memories.Path, row.Line, Rules.Memory, $"sira = \"{row["sira"]}\": 1 ya da büyük tamsayı olmalı"));
                }

                continue;
            }

            orders.Add((row, ancestor, order));
        }

        foreach (var group in orders.GroupBy(o => o.Ancestor, StringComparer.Ordinal))
        {
            var sorted = group.OrderBy(o => o.Order).ThenBy(o => o.Row.Line).ToList();
            for (var i = 0; i < sorted.Count; i++)
            {
                if (sorted[i].Order != i + 1)
                {
                    errors.Add(new ValidationError(memories.Path, sorted[i].Row.Line, Rules.Memory,
                        $"{group.Key} anılarının sırası 1'den boşluksuz artmalı: {i + 1} beklenirken {sorted[i].Order}"));
                    break;
                }
            }
        }
    }

    public static IEnumerable<string> ReadExemptions(string path) =>
        File.ReadAllLines(path)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'));
}
