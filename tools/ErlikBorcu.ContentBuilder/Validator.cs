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

        ValidateFloor(byName, errors);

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

    /// <summary>Boss hamlesinin türleri (boss_hamleleri.tur).</summary>
    public static readonly string[] MoveKinds = { "vurus", "dalga", "guclenme" };

    /// <summary>Yüzleşmenin bölümleri ve karşılama durumları (yuzlesmeler.bolum, .durum).</summary>
    public static readonly string[] ConfrontationSections = { "sahne", "ozet", "karsilama" };

    public static readonly string[] GreetingSituations = { "ikinci_inis", "sonraki_inis", "benzer" };

    /// <summary>
    /// Kat içeriği (F3-08): boss'un statları ve hamleleri birlikte gelir; kormosun adı sözlükte düşmandır ve kendi katında
    /// dalgaya girer; dalgalar katın düşman havuzundadır; yüzleşmenin sahnesi 6-10, özeti 1-2 satırdır, karşılamanın durumu
    /// tanımlıdır; bütün sıralar 1'den boşluksuz artar.
    /// </summary>
    private static void ValidateFloor(IReadOnlyDictionary<string, Table> byName, List<ValidationError> errors)
    {
        byName.TryGetValue("sozluk", out var glossary);
        var kinds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in glossary?.Rows ?? new List<Row>())
        {
            kinds.TryAdd(row["id"], row["tur"]);
        }

        void Error(Table table, Row row, string message) => errors.Add(new ValidationError(table.Path, row.Line, Rules.Floor, message));

        int? Int(Table table, Row row, string column, int min)
        {
            var text = row[column];
            if (text.Length == 0)
            {
                return null;
            }

            if (!int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value) || value < min)
            {
                Error(table, row, $"{column} = \"{text}\": {min} ya da büyük tamsayı olmalı");
                return null;
            }

            return value;
        }

        void Orders(Table table, IEnumerable<(Row Row, string Group, int Order)> orders)
        {
            foreach (var group in orders.GroupBy(o => o.Group, StringComparer.Ordinal))
            {
                var sorted = group.OrderBy(o => o.Order).ThenBy(o => o.Row.Line).ToList();
                for (var i = 0; i < sorted.Count; i++)
                {
                    if (sorted[i].Order != i + 1)
                    {
                        Error(table, sorted[i].Row, $"{group.Key}: sıra 1'den boşluksuz artmalı, {i + 1} beklenirken {sorted[i].Order}");
                        break;
                    }
                }
            }
        }

        var stats = new[] { "hasar", "dayaniklilik", "hiz", "can" };
        var fighting = new HashSet<string>(StringComparer.Ordinal);
        if (byName.TryGetValue("bosslar", out var bosses))
        {
            foreach (var row in bosses.Rows)
            {
                var filled = stats.Count(c => row[c].Length > 0);
                if (filled != 0 && filled != stats.Length)
                {
                    Error(bosses, row, "hasar, dayaniklilik, hiz ve can birlikte dolu ya da birlikte boş olmalı");
                }

                foreach (var column in stats)
                {
                    Int(bosses, row, column, 1);
                }

                if (filled > 0)
                {
                    fighting.Add(row["id"]);
                }
            }
        }

        if (byName.TryGetValue("boss_hamleleri", out var moves))
        {
            var orders = new List<(Row, string, int)>();
            foreach (var row in moves.Rows)
            {
                if (row["tur"].Length > 0 && !MoveKinds.Contains(row["tur"]))
                {
                    Error(moves, row, $"tur = \"{row["tur"]}\": {string.Join(", ", MoveKinds)} olmalı");
                }

                if (row["boss_id"].Length > 0 && bosses != null && !fighting.Contains(row["boss_id"]))
                {
                    Error(moves, row, $"{row["boss_id"]} boss'unun statları (hasar, dayaniklilik, hiz, can) boş");
                }

                Int(moves, row, "agirlik", 1);
                Int(moves, row, "guc", 0);
                if (Int(moves, row, "sira", 1) is int order)
                {
                    orders.Add((row, row["boss_id"], order));
                }
            }

            Orders(moves, orders);
            if (bosses != null)
            {
                var moving = moves.Rows.Select(r => r["boss_id"]).ToHashSet(StringComparer.Ordinal);
                foreach (var row in bosses.Rows.Where(r => fighting.Contains(r["id"]) && !moving.Contains(r["id"])))
                {
                    Error(bosses, row, "statları olan boss'un boss_hamleleri.csv'de en az bir hamlesi olmalı");
                }
            }
        }

        var kormosLayer = new Dictionary<string, string>(StringComparer.Ordinal);
        if (byName.TryGetValue("kormoslar", out var kormos))
        {
            foreach (var row in kormos.Rows)
            {
                if (kinds.TryGetValue(row["sozluk_id"], out var kind) && kind != "dusman")
                {
                    Error(kormos, row, $"sozluk_id = \"{row["sozluk_id"]}\" bir düşman (tur dusman) değil");
                }

                foreach (var column in stats)
                {
                    Int(kormos, row, column, 1);
                }

                kormosLayer[row["id"]] = row["kat_id"];
            }
        }

        if (byName.TryGetValue("dalgalar", out var waves))
        {
            var pools = new Dictionary<string, string>(StringComparer.Ordinal);
            if (byName.TryGetValue("katlar", out var layers))
            {
                foreach (var row in layers.Rows)
                {
                    pools[row["dusman_havuzu"]] = row["id"];
                }
            }

            var orders = new List<(Row, string, int)>();
            foreach (var row in waves.Rows)
            {
                var pool = row["dusman_havuzu"];
                pools.TryGetValue(pool, out var layer);
                if (pool.Length > 0 && layer == null)
                {
                    Error(waves, row, $"dusman_havuzu = \"{pool}\" hiçbir katın düşman havuzu değil");
                }

                foreach (var id in row["kormoslar"].Split('|'))
                {
                    if (!kormosLayer.TryGetValue(id, out var home))
                    {
                        Error(waves, row, $"kormoslar: \"{id}\" kormoslar.csv'de yok");
                    }
                    else if (layer != null && home != layer)
                    {
                        Error(waves, row, $"kormoslar: {id} {home} katının kormosu, bu dalga {layer} katında");
                    }
                }

                if (Int(waves, row, "sira", 1) is int order)
                {
                    orders.Add((row, pool, order));
                }
            }

            Orders(waves, orders);
        }

        if (byName.TryGetValue("yuzlesmeler", out var lines))
        {
            var lords = (bosses?.Rows ?? new List<Row>()).Select(r => r["sozluk_id"]).ToHashSet(StringComparer.Ordinal);
            var orders = new List<(Row, string, int)>();
            foreach (var row in lines.Rows)
            {
                var section = row["bolum"];
                var situation = row["durum"];
                if (row["ata"].Length > 0 && bosses != null && !lords.Contains(row["ata"]))
                {
                    Error(lines, row, $"ata = \"{row["ata"]}\" hiçbir boss'un sözlük kaydı değil");
                }

                if (section.Length > 0 && !ConfrontationSections.Contains(section))
                {
                    Error(lines, row, $"bolum = \"{section}\": {string.Join(", ", ConfrontationSections)} olmalı");
                }

                if (section == "karsilama" ? !GreetingSituations.Contains(situation) : situation.Length > 0)
                {
                    Error(lines, row, section == "karsilama"
                        ? $"durum = \"{situation}\": karşılamada {string.Join(", ", GreetingSituations)} olmalı"
                        : "durum yalnızca karşılamada dolu olur");
                }

                if (Int(lines, row, "sira", 1) is int order)
                {
                    orders.Add((row, row["ata"] + " " + section + (section == "karsilama" ? " " + situation : ""), order));
                }
            }

            Orders(lines, orders);
            foreach (var group in lines.Rows.Where(r => r["ata"].Length > 0).GroupBy(r => r["ata"], StringComparer.Ordinal))
            {
                var scene = group.Count(r => r["bolum"] == "sahne");
                var summary = group.Count(r => r["bolum"] == "ozet");
                if (scene is < 6 or > 10)
                {
                    Error(lines, group.First(), $"{group.Key}: PC sahnesi 6-10 satır olmalı, {scene} satır var");
                }

                if (summary is < 1 or > 2)
                {
                    Error(lines, group.First(), $"{group.Key}: mobil özeti 1-2 satır olmalı, {summary} satır var");
                }

                foreach (var situation in GreetingSituations.Where(s => !group.Any(r => r["bolum"] == "karsilama" && r["durum"] == s)))
                {
                    Error(lines, group.First(), $"{group.Key}: {situation} karşılaması yok");
                }
            }
        }
    }

    public static IEnumerable<string> ReadExemptions(string path) =>
        File.ReadAllLines(path)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'));
}
