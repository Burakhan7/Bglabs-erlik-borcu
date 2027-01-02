using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ErlikBorcu.Core.Content;

namespace ErlikCli;

/// <summary>Sunucu yanıtlarını okunur biçimde yazar. <c>--json</c> verilince yanıt ham basılır (bkz. <see cref="CliApp"/>).</summary>
public sealed class Printer
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly TextWriter _out;
    private readonly ContentPack _pack;

    public Printer(TextWriter output, ContentPack pack)
    {
        _out = output;
        _pack = pack;
    }

    public void Line(string text = "") => _out.WriteLine(text);

    public void Raw(ApiResponse response) =>
        _out.WriteLine(response.Body != null ? response.Body.ToJsonString(Indented) : response.Raw);

    /// <summary>Reddedilen istek: durum kodu, hata kodu, (varsa) güncel sürüm ve çakışan kahraman.</summary>
    public void Rejected(ApiResponse r)
    {
        var sb = new StringBuilder($"✗ {r.Path}: {r.Status} {r.Error ?? Trim(r.Raw)}");
        if (r.Body?["state_version"] is JsonValue v)
        {
            sb.Append(CultureInfo.InvariantCulture, $" (sürüm {v})");
        }

        if (r.Body?["hero"] is JsonValue h && h.TryGetValue<Guid>(out var hero))
        {
            sb.Append(CultureInfo.InvariantCulture, $" kahraman {Refs.Short(hero)}");
        }

        _out.WriteLine(sb.ToString());
    }

    /// <summary>Eylem yanıtının eyleme özgü kısmı (toplama, örs, boss, kapı), ardından özet.</summary>
    public void Action(GameView view)
    {
        Results(view);
        Summary(view);
    }

    public void Results(GameView view)
    {
        var b = view.Body;
        if (b["collected"] is JsonObject c)
        {
            Collected(view, c);
        }

        if (b["anvil"] is JsonObject a)
        {
            var result = a["result"] is JsonObject item ? " → " + ItemText(item) : "";
            // F3-06: Crow'un tepkisinin bandı (sayaç değil) ve Ledger'a yazılan sayfa.
            var tone = a["crow_tone"] is JsonValue t ? " · Crow: " + t : "";
            var page = a["page_written"] is JsonValue pg ? " · Ledger'a sayfa " + pg : "";
            _out.WriteLine($"Kara Örs: {Str(a, "action")} {Refs.Short(GameView.Id(a, "item"))}: +{a["embers_gained"]} kor, −{a["embers_spent"]} kor{result}{tone}{page}");
        }

        if (b["boss_result"] is JsonObject r)
        {
            BossResult(view, r);
        }

        if (b["door_result"] is JsonObject d)
        {
            var hero = d["hero"] is JsonValue h && h.TryGetValue<Guid>(out var id) ? $" → kadroda {HeroName(view, id)}" : "";
            var departed = d["departed"] is JsonValue x && x.TryGetValue<Guid>(out var gone) ? $", ayrılan {Refs.Short(gone)}" : "";
            _out.WriteLine($"Kapı: {Str(d, "status")}{hero}{departed}");
        }
    }

    public void Summary(GameView view)
    {
        var b = view.Body;
        var g = b["generation"]!;
        _out.WriteLine($"Sürüm {view.Version} · sunucu saati {Time(view.ServerTime)} · oyun günü {b["game_day"]} (sonraki gün {Time(b["next_day_starts_at"]!.GetValue<DateTimeOffset>())})");
        _out.WriteLine($"Kuşak {g["number"]} · mirasçı {Str(g, "heir_name")} · kor {g["embers"]} · iniş {g["descent"]} · kor çarpanı {Fx(g["ember_multiplier"]!.GetValue<long>())} · Karga: {Str(b, "crow_address")} · ayna: {Str(b, "mirror_face")}");

        if (b["intro"] is JsonObject intro && (Str(intro, "step") != "done" || intro["story_moment"]!.GetValue<bool>()))
        {
            var tutorial = intro["tutorial"] is JsonObject t
                ? $" · öğretici sefer {(t["started_at"] is JsonValue ? (t["finished"]!.GetValue<bool>() ? "bitti" : "sürüyor, biter " + Time(t["ends_at"]!.GetValue<DateTimeOffset>())) : "başlamadı")}"
                : "";
            _out.WriteLine($"Giriş: adım {Str(intro, "step")}{tutorial} · hikâye anı {(intro["story_moment"]!.GetValue<bool>() ? "evet" : "hayır")}");
        }

        var lodge = b["lodge"]!;
        _out.WriteLine($"Kadro ({lodge["roster"]} · temel {lodge["base_roster"]} · konak {lodge["slots"]} yuva):");
        var i = 0;
        foreach (var h in view.Heroes)
        {
            i++;
            var busy = view.Busy(GameView.Id(h)) ? " · görevde" : "";
            var story = h["story"]!.GetValue<bool>() ? " · hikâyeli" : "";
            _out.WriteLine($"  {i,2}  {Refs.Short(GameView.Id(h))}  {Str(h, "name"),-10} {Str(h, "class"),-8} {Str(h, "status"),-8} güven {h["trust"]}{story}{busy}");
        }

        Inventory(view, all: false);

        foreach (var q in view.Queues)
        {
            var e = q["expedition"] as JsonObject;
            var text = e == null
                ? "boş"
                : $"{LayerName(Str(e, "layer"))} {e["minutes_elapsed"]}/{e["duration_minutes"]} dk{(e["finished"]!.GetValue<bool>() ? " · bitti" : "")}{(e["defeated"]!.GetValue<bool>() ? " · yenildi" : "")} · derinlik {Depth(e["depth"]!.GetValue<int>())} · öldürme {e["kills"]} · kor {e["embers"]} · ganimet {e["loot"]!.AsArray().Count} · takım {Team(view, e["team"]!)}";
            _out.WriteLine($"Kuyruk {q["index"]} (bütçe {q["budget_remaining_minutes"]} dk): {text}");
        }

        if (view.Deep is { } d)
        {
            _out.WriteLine($"Derin sefer: {LayerName(Str(d, "layer"))} · {Str(d, "telling")} · {d["minutes_elapsed"]}/{d["duration_minutes"]} dk{(d["finished"]!.GetValue<bool>() ? " · bitti" : $" · bitiş {Time(d["ends_at"]!.GetValue<DateTimeOffset>())}")} · derinlik {Depth(d["depth"]!.GetValue<int>())} · kor {d["embers"]} · takım {Team(view, d["team"]!)}");
        }

        foreach (var f in view.Floors)
        {
            var state = f["boss_defeated"]!.GetValue<bool>() ? "boss yenildi" : f["boss_gate_open"]!.GetValue<bool>() ? "boss kapısı açık" : "kapı kapalı";
            _out.WriteLine($"Kat {LayerName(Str(f, "layer"))}: derinlik {Depth(f["depth"]!.GetValue<int>())} · {state}");
        }

        i = 0;
        foreach (var door in view.Door)
        {
            i++;
            _out.WriteLine($"Kapıda {i}: {Refs.Short(GameView.Id(door))} {Str(door, "kind")} · {Str(door, "name")} ({Str(door, "class")}, {Str(door, "profession")}) — {Str(door, "wish")}");
        }

        if (view.BossSession is { } s)
        {
            BossSession(view, s);
        }

        var locks = b["locks"]!;
        if (locks["pending_death_decision"]!.GetValue<bool>())
        {
            _out.WriteLine($"Karar bekleniyor (göm/erit): {string.Join(", ", view.PendingDeaths.Select(Refs.Short))}; kilitli: {string.Join(", ", locks["locked_actions"]!.AsArray().Select(a => a!.GetValue<string>()))}");
        }
    }

    /// <summary>
    /// Envanter, sıra numaralarıyla (başvuru için). <paramref name="all"/> değilse kuşanılmamış affix'siz Common'lar
    /// tek satırda sayılır; numaralar yine bütün listenin sırasıdır.
    /// </summary>
    public void Inventory(GameView view, bool all)
    {
        _out.WriteLine($"Envanter ({view.Inventory.Count}):");
        var i = 0;
        var hidden = 0;
        foreach (var item in view.Inventory)
        {
            i++;
            var worn = item["equipped_hero"] is JsonValue e && e.TryGetValue<Guid>(out var hero) ? hero : (Guid?)null;
            if (!all && worn == null && Str(item, "rarity") == "common" && item["affixes"]!.AsArray().Count == 0)
            {
                hidden++;
                continue;
            }

            var on = worn is { } w ? $" · {HeroName(view, w)} kuşanmış" : "";
            _out.WriteLine($"  {i,2}  {Refs.Short(GameView.Id(item))}  {ItemText(item)}{on}");
        }

        if (hidden > 0)
        {
            _out.WriteLine($"      + {hidden} affix'siz common (hepsi: erlik inventory list)");
        }
    }

    public void BossSession(GameView view, JsonObject s)
    {
        _out.WriteLine($"Boss oturumu {Refs.Short(GameView.Id(s))}: {Str(s, "boss_name")} ({LayerName(Str(s, "layer"))}) · boss canı {s["boss_max_hp"]} · bitiş {Time(s["expires_at"]!.GetValue<DateTimeOffset>())} · boss_seed {Str(s, "boss_seed")}");
        foreach (var m in s["team"]!.AsArray())
        {
            _out.WriteLine($"    {Str(m, "combat_id"),-14} {Str(m, "class"),-8} can {m!["max_hp"]} · hasar {Fx(m["damage"]!.GetValue<long>())} · dayanıklılık {Fx(m["toughness"]!.GetValue<long>())} · hız {Fx(m["speed"]!.GetValue<long>())}{(m["injured"]!.GetValue<bool>() ? " · yaralı" : "")} · kuşam {m["equipment"]!.AsArray().Count}");
        }
    }

    public void BossResult(GameView view, JsonObject r)
    {
        var error = r["error"] is JsonValue e ? $" · hata {e}{(r["error_index"] is JsonValue ix ? $" (adım {ix})" : "")}" : "";
        var hash = r["hash"] is JsonValue h ? $" · hash {h.GetValue<string>()[..16]}…" : "";
        _out.WriteLine($"Boss sonucu: {Str(r, "status")}{error}{hash} · kor +{r["embers"]} · eşya {r["items"]!.AsArray().Count} · kat temizlendi: {(r["floor_cleared"]!.GetValue<bool>() ? "evet" : "hayır")}");
        NewItems(r["items"]!.AsArray());
    }

    public string ItemText(JsonObject item)
    {
        var name = Str(item, "item") is { Length: > 0 } id && _pack.TryGetItem(new ItemId(id), out var baseItem) ? baseItem.Name + " · " : "";
        var affixes = item["affixes"]!.AsArray().Select(a =>
        {
            var id = Str(a, "affix");
            var label = _pack.TryGetAffix(new AffixId(id), out var affix) ? affix.Name : id;
            return $"{label} +{Percent(a!["value"]!.GetValue<long>())}";
        });
        var set = Str(item, "set") is { Length: > 0 } s ? $" · set {s}" : "";
        var heirloom = item["heirloom"] is JsonValue hv && hv.GetValue<bool>() ? " · yadigâr" : "";
        return $"{name}{Str(item, "slot")} {Str(item, "rarity")} [{string.Join(", ", affixes)}]{set}{heirloom}";
    }

    public string LayerName(string id) => _pack.TryGetLayer(new LayerId(id), out var layer) ? $"{layer.Order}. {layer.Name}" : id;

    public static string HeroName(GameView view, Guid id) =>
        view.Heroes.FirstOrDefault(h => GameView.Id(h) == id) is { } h ? Str(h, "name") : Refs.Short(id);

    /// <summary>Derinlik, onbinde bir: 5040 → %50.40.</summary>
    public static string Depth(int basisPoints) =>
        string.Create(CultureInfo.InvariantCulture, $"%{basisPoints / 100}.{basisPoints % 100:00}");

    /// <summary>Ham Fixed (1.0 = 1_000_000), iki ondalık, kayan nokta kullanmadan.</summary>
    public static string Fx(long raw)
    {
        var sign = raw < 0 ? "-" : "";
        var abs = Math.Abs(raw);
        return string.Create(CultureInfo.InvariantCulture, $"{sign}{abs / 1_000_000}.{abs % 1_000_000 / 10_000:00}");
    }

    /// <summary>Affix değeri: ham Fixed kesir (0.07 = %7), yüzde olarak; küsurat varsa iki ondalık.</summary>
    public static string Percent(long raw)
    {
        var abs = Math.Abs(raw);
        var whole = abs / 10_000;
        var rest = abs % 10_000 / 100;
        var sign = raw < 0 ? "-" : "";
        return rest == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{sign}%{whole}")
            : string.Create(CultureInfo.InvariantCulture, $"{sign}%{whole}.{rest:00}");
    }

    /// <summary>
    /// Yeni eşyalar: affix'li olanlar tek tek, affix'siz Common'lar tek satırda sayıyla (dönüşte onlarca düşebilir).
    /// </summary>
    public void NewItems(JsonArray items, string indent = "    ")
    {
        var commons = 0;
        foreach (var node in items)
        {
            var item = (JsonObject)node!;
            if (Str(item, "rarity") == "common" && item["affixes"]!.AsArray().Count == 0)
            {
                commons++;
                continue;
            }

            _out.WriteLine($"{indent}+ {Refs.Short(GameView.Id(item))} {ItemText(item)}");
        }

        if (commons > 0)
        {
            _out.WriteLine($"{indent}+ {commons} affix'siz common eşya");
        }
    }

    public static string Time(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

    private static string Team(GameView view, JsonNode team) => string.Join(", ", team.AsArray().Select(t => HeroName(view, t!.GetValue<Guid>())));

    private void Collected(GameView view, JsonObject c)
    {
        var fallen = c["fallen"] is JsonValue f && f.TryGetValue<Guid>(out var hero) ? $" · düşen {HeroName(view, hero)} (göm/erit kararı bekliyor)" : "";
        _out.WriteLine($"Dönüş ({Str(c, "kind")}{(c["queue_index"] is JsonValue q ? " " + q : "")}): {(c["defeated"]!.GetValue<bool>() ? "yenildi" : "tamam")} · kor +{c["embers"]} · {c["items"]!.AsArray().Count} eşya{fallen}");
        foreach (var r in c["returned"]!.AsArray())
        {
            _out.WriteLine($"    {HeroName(view, GameView.Id(r!, "hero"))}: {Str(r, "status")}");
        }

        NewItems(c["items"]!.AsArray());
    }

    private static string Str(JsonNode? node, string key) => GameView.Str(node, key);

    private static string Trim(string raw) => raw.Length > 200 ? raw[..200] + "…" : raw;
}
