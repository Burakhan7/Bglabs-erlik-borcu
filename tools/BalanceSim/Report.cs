using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ErlikBorcu.BalanceSim;

/// <summary>
/// Raporlar. Bütün sayılar tamsayıdır (ortalamalar iki haneli sabit noktayla yazılır), satır sonu <c>\n</c>, kültür
/// bağımsız: aynı seed ve aynı girdi bayt bayt aynı raporu verir.
/// </summary>
public static class Report
{
    public const string InsideCanon = "KANON ARALIĞI İÇİNDE";
    public const string OutsideCanon = "KANON ARALIĞI DIŞINDA";

    private static readonly string[] Columns =
    {
        "profil", "tutsu", "gun", "donus", "derin_sefer", "derin_kahramansiz", "olum", "gomulen", "siradan_dakika",
        "loot_zaman", "kor_zaman", "loot_tutsu", "kor_tutsu", "loot_derin", "kor_derin", "tutsu_adet", "tutsu_dakika",
        "bosa_cevrimdisi_dakika", "bekleme_dakika", "karalik_kademesi",
    };

    public static string I(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>total / n, iki ondalık, yarım yukarı.</summary>
    public static string Average(long total, long n)
    {
        if (n == 0)
        {
            return "-";
        }

        var hundredths = (total * 100 + n / 2) / n;
        return I(hundredths / 100) + "." + I(hundredths % 100).PadLeft(2, '0');
    }

    public static string OnOff(bool value) => value ? "on" : "off";

    public static string Csv(IEnumerable<SimulationResult> results)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(",", Columns)).Append('\n');
        foreach (var r in results)
        {
            foreach (var d in r.Days)
            {
                sb.Append(string.Join(",", Fields(r, d))).Append('\n');
            }
        }

        return sb.ToString();
    }

    private static IEnumerable<string> Fields(SimulationResult r, DayRow d) => new[]
    {
        Player.Name(r.Options.Profile), OnOff(r.Options.Incense), I(d.Day), I(d.Returns), I(d.DeepStarted), I(d.DeepBlocked),
        I(d.Deaths), I(d.Buried), I(d.OrdinaryMinutes), I(d.LootTime), I(d.EmbersTime), I(d.LootIncense), I(d.EmbersIncense),
        I(d.LootDeep), I(d.EmbersDeep), I(d.IncenseUsed), I(d.IncenseMinutes), I(d.OfflineWastedMinutes), I(d.WaitingMinutes), d.Tier.ToString(),
    };

    /// <summary>Kanon aralığı yalnızca günde 4-6 dönüşlü profil için sorulur.</summary>
    public static string? CanonVerdict(PlayerProfile profile, int? day)
    {
        if (profile != Player.CanonProfile)
        {
            return null;
        }

        return day.HasValue && day.Value >= Player.CanonMinDay && day.Value <= Player.CanonMaxDay ? InsideCanon : OutsideCanon;
    }

    public static string Summary(SimulationResult r)
    {
        var o = r.Options;
        var n = r.Days.Count;
        var sb = new StringBuilder();
        sb.Append($"== {Player.Name(o.Profile)} | {I(n)} gün | seed {o.Seed.ToString(CultureInfo.InvariantCulture)} | tütsü {OnOff(o.Incense)} | hikâye {I(o.MaidenStories)}\n");
        sb.Append($"Gizli son: {I(r.RequiredDeaths)} gömülü ölüm gerekli (9 − {I(o.MaidenStories)} hikâye); gömülen {I(r.BuriedDeaths)}, kalan {I(r.RemainingDeaths)}.\n");
        sb.Append($"Gizli sona kalan derin sefer tahmini: {I(r.RemainingDeepEstimate)}.\n");
        if (r.ReachedDay.HasValue)
        {
            sb.Append($"Gizli son koşulu {I(r.ReachedDay.Value)}. günde sağlandı.\n");
        }
        else
        {
            var estimate = r.EstimatedDay;
            sb.Append(estimate.HasValue
                ? $"Gizli son koşulu {I(n)} günde sağlanmadı; tahmini gün {I(estimate.Value)} (bu koşunun günlük derin sefer ortalamasıyla).\n"
                : $"Gizli son koşulu {I(n)} günde sağlanmadı; derin sefer yapılmadığı için tahmin yok.\n");
        }

        sb.Append("Günlük ortalama:");
        sb.Append($" dönüş {Average(r.Days.Sum(d => (long)d.Returns), n)},");
        sb.Append($" derin sefer {Average(r.Days.Sum(d => (long)d.DeepStarted), n)},");
        sb.Append($" ölüm {Average(r.Days.Sum(d => (long)d.Deaths), n)},");
        sb.Append($" sıradan dakika {Average(r.Days.Sum(d => d.OrdinaryMinutes), n)},");
        sb.Append($" loot {Average(r.Days.Sum(d => d.TotalLoot), n)},");
        sb.Append($" kor {Average(r.Days.Sum(d => d.TotalEmbers), n)},");
        sb.Append($" tütsü dakikası {Average(r.Days.Sum(d => d.IncenseMinutes), n)},");
        sb.Append($" boşa çevrimdışı dakika {Average(r.Days.Sum(d => d.OfflineWastedMinutes), n)},");
        sb.Append($" bitmiş seferin beklediği dakika {Average(r.Days.Sum(d => d.WaitingMinutes), n)}\n");
        sb.Append($"Toplam: loot {I(r.Days.Sum(d => d.TotalLoot))} (zaman {I(r.Days.Sum(d => d.LootTime))}, tütsü {I(r.Days.Sum(d => d.LootIncense))}, derin {I(r.Days.Sum(d => d.LootDeep))}),");
        sb.Append($" kor {I(r.Days.Sum(d => d.TotalEmbers))} (zaman {I(r.Days.Sum(d => d.EmbersTime))}, tütsü {I(r.Days.Sum(d => d.EmbersIncense))}, derin {I(r.Days.Sum(d => d.EmbersDeep))}),");
        sb.Append($" derin sefer {I(r.Days.Sum(d => (long)d.DeepStarted))}, son Karalık kademesi {r.Days[n - 1].Tier}\n");
        var verdict = CanonVerdict(o.Profile, r.EstimatedDay);
        if (verdict != null)
        {
            sb.Append($"Kanon (günde 4-6 dönüş → {I(Player.CanonMinDay)}-{I(Player.CanonMaxDay)} gün): {verdict}\n");
        }

        return sb.ToString();
    }

    public static string Json(IEnumerable<SimulationResult> results)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartArray();
            foreach (var r in results)
            {
                w.WriteStartObject();
                w.WriteString("profil", Player.Name(r.Options.Profile));
                w.WriteNumber("gun_sayisi", r.Days.Count);
                w.WriteString("seed", r.Options.Seed.ToString(CultureInfo.InvariantCulture));
                w.WriteString("tutsu", OnOff(r.Options.Incense));
                w.WriteNumber("hikaye", r.Options.MaidenStories);
                w.WriteNumber("gereken_olum", r.RequiredDeaths);
                w.WriteNumber("gomulen", r.BuriedDeaths);
                w.WriteNumber("kalan_derin_sefer_tahmini", r.RemainingDeepEstimate);
                WriteNullable(w, "ulasilan_gun", r.ReachedDay);
                WriteNullable(w, "tahmini_gun", r.EstimatedDay);
                var verdict = CanonVerdict(r.Options.Profile, r.EstimatedDay);
                if (verdict != null)
                {
                    w.WriteString("kanon", verdict);
                }

                w.WriteStartArray("gunler");
                foreach (var d in r.Days)
                {
                    w.WriteStartObject();
                    var fields = Fields(r, d).ToArray();
                    for (var i = 2; i < Columns.Length; i++)
                    {
                        if (long.TryParse(fields[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                        {
                            w.WriteNumber(Columns[i], number);
                        }
                        else
                        {
                            w.WriteString(Columns[i], fields[i]);
                        }
                    }

                    w.WriteEndObject();
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        return Encoding.UTF8.GetString(stream.ToArray()).Replace("\r\n", "\n") + "\n";
    }

    private static void WriteNullable(Utf8JsonWriter w, string name, int? value)
    {
        if (value.HasValue)
        {
            w.WriteNumber(name, value.Value);
        }
        else
        {
            w.WriteNull(name);
        }
    }
}
