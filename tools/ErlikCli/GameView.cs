using System.Text.Json.Nodes;

namespace ErlikCli;

/// <summary>Oyun özetinden (/sync yanıtı) CLI'nin okuduğu alanlar. Sunucu sözleşmesi: README › Sunucu › /sync.</summary>
public sealed class GameView
{
    public GameView(JsonObject body)
    {
        Body = body;
    }

    public JsonObject Body { get; }

    public long Version => Body["state_version"]!.GetValue<long>();

    public DateTimeOffset ServerTime => Body["server_time"]!.GetValue<DateTimeOffset>();

    public long Embers => Body["generation"]?["embers"]?.GetValue<long>() ?? 0;

    public IReadOnlyList<JsonObject> Heroes => List("heroes");

    /// <summary>
    /// Envanter, CLI'nin kendi sırasıyla (yuva, nadirlik büyükten küçüğe, kimlik): sunucu yanıtındaki sıra eylem yanıtıyla
    /// /sync arasında değişebildiği için sıra numarasıyla başvuru bu sıraya dayanır ve çağrılar arasında kaymaz.
    /// </summary>
    public IReadOnlyList<JsonObject> Inventory => _inventory ??= List("inventory")
        .OrderBy(i => Array.IndexOf(SlotOrder, Str(i, "slot")))
        .ThenByDescending(i => Array.IndexOf(RarityOrder, Str(i, "rarity")))
        .ThenBy(i => Id(i))
        .ToList();

    private static readonly string[] SlotOrder = { "weapon", "armor", "ring" };

    private static readonly string[] RarityOrder = { "common", "wrought", "rare", "epic", "ancestral" };

    private IReadOnlyList<JsonObject>? _inventory;

    public IReadOnlyList<JsonObject> Queues => List("queues");

    public IReadOnlyList<JsonObject> Floors => List("floors");

    public IReadOnlyList<JsonObject> Door => Body["lodge"]?["door"] is JsonArray a ? a.Select(n => (JsonObject)n!).ToList() : new List<JsonObject>();

    public JsonObject? Deep => Body["deep"] as JsonObject;

    public JsonObject? BossSession => Body["boss_session"] as JsonObject;

    public IReadOnlyList<Guid> PendingDeaths =>
        Body["locks"]?["pending_deaths"] is JsonArray a ? a.Select(n => n!.GetValue<Guid>()).ToList() : new List<Guid>();

    public JsonObject? Floor(string layer) => Floors.FirstOrDefault(f => Str(f, "layer") == layer);

    public JsonObject? Queue(int index) => Queues.FirstOrDefault(q => q["index"]!.GetValue<int>() == index);

    /// <summary>Kahraman şu an bir seferde ya da boss oturumunda mı (takım listelerinden).</summary>
    public bool Busy(Guid hero) =>
        Queues.Any(q => q["expedition"] is JsonObject e && e["team"]!.AsArray().Any(t => t!.GetValue<Guid>() == hero)) ||
        (Deep?["team"]?.AsArray().Any(t => t!.GetValue<Guid>() == hero) ?? false) ||
        (BossSession?["team"]?.AsArray().Any(t => t!["hero"]!.GetValue<Guid>() == hero) ?? false);

    public static string Str(JsonNode? node, string key) => node?[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";

    public static Guid Id(JsonNode node, string key = "id") => node[key]!.GetValue<Guid>();

    private IReadOnlyList<JsonObject> List(string key) =>
        Body[key] is JsonArray a ? a.Select(n => (JsonObject)n!).ToList() : new List<JsonObject>();
}

/// <summary>
/// Kahraman, eşya ve kapıdaki kahramana başvuru: listelerdeki sıra numarası (1'den), tam kimlik ya da kimliğin başı
/// (en az 4 hane, tek eşleşme); kahramanda ad da olur.
/// </summary>
public static class Refs
{
    public static Guid Hero(GameView view, string reference) =>
        Resolve(view.Heroes, reference, "kahraman", h => GameView.Str(h, "name"));

    public static Guid Item(GameView view, string reference) => Resolve(view.Inventory, reference, "eşya", null);

    public static Guid Door(GameView view, string reference) =>
        Resolve(view.Door, reference, "kapıdaki kahraman", d => GameView.Str(d, "name"));

    public static string Short(Guid id) => id.ToString("N")[..8];

    private static Guid Resolve(IReadOnlyList<JsonObject> list, string reference, string what, Func<JsonObject, string>? name)
    {
        if (int.TryParse(reference, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) &&
            n >= 1 && n <= list.Count && reference.Length < 4)
        {
            return GameView.Id(list[n - 1]);
        }

        if (Guid.TryParse(reference, out var full))
        {
            return list.Any(i => GameView.Id(i) == full) ? full : throw new CliException($"Böyle bir {what} yok: {reference}");
        }

        var key = reference.Replace("-", "", StringComparison.Ordinal).ToLowerInvariant();
        var matches = list.Where(i => key.Length >= 4 && GameView.Id(i).ToString("N").StartsWith(key, StringComparison.Ordinal)).ToList();
        if (matches.Count == 0 && name != null)
        {
            matches = list.Where(i => string.Equals(name(i), reference, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return matches.Count switch
        {
            1 => GameView.Id(matches[0]),
            0 => throw new CliException($"Böyle bir {what} yok: {reference}"),
            _ => throw new CliException($"'{reference}' birden fazla {what} ile eşleşiyor; daha uzun kimlik yaz."),
        };
    }
}
