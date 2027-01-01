using System.Text.Json.Nodes;
using ErlikBorcu.Core.Content;

namespace ErlikCli;

/// <summary>Bir komutun çalışma bağlamı: hedef sunucu, hesap, içerik paketi, çıktı.</summary>
public sealed class Session
{
    public const int MaxTeam = ErlikBorcu.Core.Lodge.ExpeditionCapacity.MaxTeamSize;

    public Session(CliHost host, ApiClient client, ContentPack pack, Printer print, bool json, CancellationToken ct)
    {
        Host = host;
        Client = client;
        Pack = pack;
        Print = print;
        Json = json;
        Ct = ct;
    }

    public CliHost Host { get; }

    public ApiClient Client { get; }

    public ContentPack Pack { get; }

    public Printer Print { get; }

    public bool Json { get; }

    public CancellationToken Ct { get; }

    /// <summary>İlk kat (Bölüm 1, kat sırası 1).</summary>
    public Layer FirstLayer => Pack.Layers.OrderBy(l => l.Order).First();

    public Layer Layer(string? id) => id == null
        ? FirstLayer
        : Pack.TryGetLayer(new LayerId(id), out var layer) ? layer : throw new CliException($"İçerik paketinde böyle bir kat yok: {id}");

    /// <summary>/sync; reddedilirse hata. Sunucunun içerik sürümü yereldekinden farklıysa uyarır (boss savaşı tutmayabilir).</summary>
    public async Task<GameView> SyncAsync(string? heirName = null)
    {
        var r = await Client.SyncAsync(heirName, Ct);
        if (!r.Ok)
        {
            throw new CliException(r.Error == "heir_name_required" || r.Error == "invalid_heir_name"
                ? $"Oyun açılmamış: ilk sync mirasçı adı ister ({r.Error})."
                : $"/sync reddedildi: {r.Status} {r.Error}");
        }

        var view = new GameView((JsonObject)r.Body!);
        var version = GameView.Str(view.Body, "content_version");
        if (version != Pack.ContentVersion && !_warned)
        {
            _warned = true;
            Host.Error.WriteLine($"uyarı: sunucunun içerik sürümü {version}, yereldeki {Pack.ContentVersion}.");
        }

        return view;
    }

    private bool _warned;

    public Task<ApiResponse> ActAsync(string path, JsonObject fields) => Client.ActAsync(path, fields, Ct);

    /// <summary>
    /// Takım: <paramref name="spec"/> virgülle ayrılmış kahraman başvuruları, ya da boş/<c>all</c>: görevde olmayan, karar
    /// beklemeyen kahramanlardan en fazla <see cref="MaxTeam"/> tanesi (önce sağlamlar, sonra yaralılar; liste sırasıyla).
    /// </summary>
    public static IReadOnlyList<Guid> Team(GameView view, string? spec)
    {
        if (!string.IsNullOrEmpty(spec) && spec != "all")
        {
            return spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(r => Refs.Hero(view, r)).ToList();
        }

        var team = view.Heroes.Where(h => GameView.Str(h, "status") is "alive" or "wounded" && !view.Busy(GameView.Id(h)))
            .OrderBy(h => GameView.Str(h, "status") == "alive" ? 0 : 1).Take(MaxTeam).Select(h => GameView.Id(h)).ToList();
        return team.Count > 0 ? team : throw new CliException("Takıma alınabilecek kahraman yok (hepsi görevde ya da göm/erit kararı bekliyor).");
    }

    public static JsonArray Ids(IEnumerable<Guid> ids) => new(ids.Select(i => (JsonNode)JsonValue.Create(i)!).ToArray());

    /// <summary>Eylem yanıtını basar (okunur ya da ham); 0 başarı, 1 ret.</summary>
    public int Show(ApiResponse r)
    {
        if (Json)
        {
            Print.Raw(r);
        }
        else if (r.Ok && r.Body is JsonObject body && body.ContainsKey("state_version") && body.ContainsKey("heroes"))
        {
            Print.Action(new GameView(body));
        }
        else if (r.Ok)
        {
            Print.Raw(r);
        }
        else
        {
            Print.Rejected(r);
        }

        return r.Ok ? 0 : 1;
    }
}
