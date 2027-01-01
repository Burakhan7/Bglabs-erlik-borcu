using System.Text.Json.Nodes;
using ErlikBorcu.Core.Content;

namespace ErlikCli;

/// <summary>
/// Komutlar. Her komut sunucunun yanıtını okunur biçimde basar; <c>--json</c> ile ham yanıt. Çıkış kodu: 0 başarı,
/// 1 sunucu reddetti ya da senaryo tutmadı, 2 kullanım/bağlantı hatası.
/// </summary>
public static class CliApp
{
    public const string Usage = """
        Erlik Borcu komut satırı istemcisi (F2-09). Sunucuyla yalnızca HTTP üzerinden konuşur.

        Kullanım: erlik <komut> [seçenekler] [--server local|staging|<url>] [--profile <ad>] [--json]

          guest [--heir <ad>] [--replace]        misafir hesap aç, ilk sync (mirasçı adı, varsayılan Er)
          sync                                   oyun özeti
          intro witness_death|accept_name|start_tutorial|collect_tutorial   girişin niyeti (F3-04)
          expedition start [--queue 0] [--heroes all|a,b] [--layer kat_0001] [--minutes 60]
          expedition collect [--queue 0]
          deep start --truth|--lie [--heroes all|a,b] [--layer kat_0001]
          deep collect
          death bury|melt <kahraman>
          inventory list
          inventory equip <eşya> <kahraman> [--slot weapon|armor|ring]
          inventory unequip|melt|reroll <eşya>
          door accept|decline <kapıdaki>
          door replace <kapıdaki> <kahraman>
          boss start [--heroes all|a,b] [--layer kat_0001]
          boss submit [--claim victory|defeat] [--hash <hex>]   savaşı Core'da yerelde oynatıp kaydı gönderir
          boss abandon
          play-floor1 [--heir <ad>] [--minutes 60]   misafirden Kat 1 bossuna (Goldblack) kadar oynar
          forge-boss [--heir <ad>]               üç sahte boss denemesi; üçü de reddedilmeli, ödül yazılmamalı
          play-intro [--heir <ad>] [--no-return] misafirden girişin beş adımı ve girişi izleyen ilk dönüş (F3-04)

        Başvurular: listedeki sıra numarası (1'den), kimliğin ilk 4+ hanesi ya da tam kimlik; kahramanda ad da olur.
        Hedef: --server verilmezse ERLIK_SERVER, o da yoksa local (http://127.0.0.1:8080). staging adresi ERLIK_STAGING_URL'den.
        Kimlik (kurulum sırrı, jetonlar): ./.erlikcli/<hedef>/<profil>.json (ERLIK_CLI_HOME ile değişir). Depoya girmez.
        Sunucu kendi saatini kullanır: sefer süresi gerçek zamanda geçer, istemci saati ileri alamaz.
        """;

    public static async Task<int> RunAsync(IReadOnlyList<string> argv, CliHost host, CancellationToken ct = default)
    {
        try
        {
            var args = Args.Parse(argv);
            if (args.Positional.Count == 0 || args.Flag("help"))
            {
                host.Out.WriteLine(Usage);
                return args.Positional.Count == 0 && !args.Flag("help") ? 2 : 0;
            }

            var command = args.At(0)!;
            var target = Target.Resolve(args.Option("server"), host);
            var profile = args.Option("profile") ??
                (command is Scenarios.PlayFloor1 or Scenarios.ForgeBoss or Scenarios.PlayIntro ? command : "default");
            var pack = LoadPack(host.ContentPath);
            var json = args.Flag("json");
            using var client = new ApiClient(target, Credentials.PathFor(host, target, profile));
            var session = new Session(host, client, pack, new Printer(host.Out, pack), json, ct);
            var run = Command(command, args.At(1), args, session);
            args.EnsureAllUsed();
            return await run();
        }
        catch (CliException e)
        {
            host.Error.WriteLine("hata: " + e.Message);
            return 2;
        }
    }

    public static ContentPack LoadPack(string path) =>
        File.Exists(path) ? ContentPack.Load(File.ReadAllBytes(path)) : throw new CliException($"İçerik paketi yok: {path}");

    /// <summary>Komutu seçer ve seçeneklerini okur; ağa çıkmadan önce bilinmeyen seçenek denetlenir.</summary>
    private static Func<Task<int>> Command(string command, string? sub, Args a, Session s)
    {
        switch (command, sub)
        {
            case ("guest", _):
                var heir = a.Option("heir") ?? "Er";
                var replace = a.Flag("replace");
                return () => Guest(s, heir, replace);
            case ("sync", _):
                return () => SyncOnly(s);
            case ("intro", "witness_death" or "accept_name" or "start_tutorial" or "collect_tutorial"):
                return () => Act(s, _ => ("/intro/advance", new JsonObject { ["intent"] = sub }));
            case ("expedition", "start"):
                var queue = a.Int("queue", 0);
                var heroes = a.Option("heroes");
                var layer = a.Option("layer");
                // Test kısaltması (F3-05 bulgusu): kanonda sıradan sefer 24 saattir ve oyun ekranı her zaman 1440 dk gönderir.
                // Sunucu 30–1440 dk'yı kabul eder; CLI kapı senaryolarının sahte saatle kısa sürmesi için 60 dk varsayar.
                var minutes = a.Int("minutes", 60);
                return () => Act(s, v => ("/expeditions/ordinary/start", new JsonObject
                {
                    ["queue_index"] = queue, ["hero_ids"] = Session.Ids(Session.Team(v, heroes)), ["layer"] = s.Layer(layer).Id.Value,
                    ["duration_minutes"] = minutes,
                }));
            case ("expedition", "collect"):
                var q = a.Int("queue", 0);
                return () => Act(s, _ => ("/expeditions/collect", new JsonObject { ["kind"] = "ordinary", ["queue_index"] = q }));
            case ("deep", "start"):
                var truth = a.Flag("truth");
                var lie = a.Flag("lie");
                if (truth == lie)
                {
                    throw new CliException("deep start --truth ya da --lie ister (risk ekranındaki seçim).");
                }

                var deepHeroes = a.Option("heroes");
                var deepLayer = a.Option("layer");
                return () => Act(s, v => ("/expeditions/deep/start", new JsonObject
                {
                    ["hero_ids"] = Session.Ids(Session.Team(v, deepHeroes)), ["layer"] = s.Layer(deepLayer).Id.Value, ["telling"] = truth ? "truth" : "lie",
                }));
            case ("deep", "collect"):
                return () => Act(s, _ => ("/expeditions/collect", new JsonObject { ["kind"] = "deep" }));
            case ("death", "bury" or "melt"):
                var dead = Required(a, 2, "kahraman");
                return () => Act(s, v => ("/expeditions/death-decision", new JsonObject { ["hero_id"] = Refs.Hero(v, dead), ["decision"] = sub }));
            case ("inventory", "list"):
                return () => InventoryList(s);
            case ("inventory", "equip"):
                var item = Required(a, 2, "eşya");
                var wearer = Required(a, 3, "kahraman");
                var slot = a.Option("slot");
                return () => Act(s, v =>
                {
                    var id = Refs.Item(v, item);
                    var itemSlot = slot ?? GameView.Str(v.Inventory.First(i => GameView.Id(i) == id), "slot");
                    return ("/inventory/equip", new JsonObject { ["item_id"] = id, ["hero_id"] = Refs.Hero(v, wearer), ["slot"] = itemSlot });
                });
            case ("inventory", "unequip" or "melt" or "reroll"):
                var target = Required(a, 2, "eşya");
                return () => Act(s, v => ("/inventory/" + sub, new JsonObject { ["item_id"] = Refs.Item(v, target) }));
            case ("door", "accept" or "decline"):
                var door = Required(a, 2, "kapıdaki kahraman");
                return () => Act(s, v => ("/door/" + sub, new JsonObject { ["door_hero_id"] = Refs.Door(v, door) }));
            case ("door", "replace"):
                var incoming = Required(a, 2, "kapıdaki kahraman");
                var outgoing = Required(a, 3, "kahraman");
                return () => Act(s, v => ("/door/replace", new JsonObject { ["door_hero_id"] = Refs.Door(v, incoming), ["hero_id"] = Refs.Hero(v, outgoing) }));
            case ("boss", "start"):
                var bossHeroes = a.Option("heroes");
                var bossLayer = a.Option("layer");
                return () => Act(s, v => ("/boss/start", new JsonObject
                {
                    ["hero_ids"] = Session.Ids(Session.Team(v, bossHeroes)), ["layer"] = s.Layer(bossLayer).Id.Value,
                }));
            case ("boss", "submit"):
                var claim = a.Option("claim");
                var hash = a.Option("hash");
                if (claim is not (null or "victory" or "defeat"))
                {
                    throw new CliException("--claim victory ya da defeat olmalı.");
                }

                return () => BossSubmit(s, claim, hash);
            case ("boss", "abandon"):
                return () => Act(s, v => ("/boss/abandon", new JsonObject
                {
                    ["session_id"] = v.BossSession is { } open ? GameView.Id(open) : throw new CliException("Açık boss oturumu yok."),
                }));
            case (Scenarios.PlayFloor1, _):
                var floorHeir = a.Option("heir") ?? "Er";
                // Test kısaltması: iki 60 dk sefer boss kapısını açar (derinlik hızı dakika başınadır); oyunda sefer 24 saattir.
                var first = a.Int("minutes", 60);
                return () => new Scenarios(s).PlayFloor1Async(floorHeir, first);
            case (Scenarios.ForgeBoss, _):
                var forgeHeir = a.Option("heir") ?? "Er";
                return () => new Scenarios(s).ForgeBossAsync(forgeHeir);
            case (Scenarios.PlayIntro, _):
                var introHeir = a.Option("heir") ?? "Er";
                var firstReturn = !a.Flag("no-return");
                return () => new Scenarios(s).PlayIntroAsync(introHeir, firstReturn);
            default:
                throw new CliException($"Bilinmeyen komut: {string.Join(' ', new[] { command, sub }.Where(x => x != null))}. Yardım: erlik --help");
        }
    }

    private static string Required(Args a, int index, string what) =>
        a.At(index) ?? throw new CliException($"{string.Join(' ', a.Positional.Take(index))}: {what} başvurusu eksik.");

    private static async Task<int> Guest(Session s, string heir, bool replace)
    {
        if (s.Client.HasAccount && !replace)
        {
            throw new CliException($"Bu profilde zaten bir hesap var ({s.Client.AccountId}). Başka hesap için --profile <ad>, üzerine yazmak için --replace.");
        }

        var r = await s.Client.RegisterGuestAsync(s.Ct);
        if (!r.Ok)
        {
            return s.Show(r);
        }

        if (!s.Json)
        {
            s.Print.Line($"Misafir hesap açıldı: {s.Client.AccountId}");
        }

        return s.Show(await s.Client.SyncAsync(heir, s.Ct));
    }

    private static async Task<int> SyncOnly(Session s) => s.Show(await s.Client.SyncAsync(null, s.Ct));

    private static async Task<int> InventoryList(Session s)
    {
        var r = await s.Client.SyncAsync(null, s.Ct);
        if (s.Json || !r.Ok)
        {
            return s.Show(r);
        }

        var view = new GameView((JsonObject)r.Body!);
        s.Print.Line($"Kor {view.Embers}");
        s.Print.Inventory(view, all: true);
        return 0;
    }

    /// <summary>Önce /sync (başvuruları çözmek ve sürümü almak için), sonra eylem.</summary>
    private static async Task<int> Act(Session s, Func<GameView, (string Path, JsonObject Body)> build)
    {
        var view = await s.SyncAsync();
        var (path, body) = build(view);
        return s.Show(await s.ActAsync(path, body));
    }

    /// <summary>
    /// Açık oturumun savaşını Core'da yerelde oynatır ve kaydı gönderir. <c>--claim</c> / <c>--hash</c> gönderilen sonucu
    /// ve hash'i değiştirir (sahte deneme; sunucu reddeder).
    /// </summary>
    private static async Task<int> BossSubmit(Session s, string? claim, string? hash)
    {
        var view = await s.SyncAsync();
        var open = view.BossSession ?? throw new CliException("Açık boss oturumu yok. Önce: erlik boss start");
        var play = BossPlayer.Play(s.Pack, open);
        if (!s.Json)
        {
            s.Print.Line($"Yerel savaş (Core, otomatik oyuncu): {play.Log.Length} girdi, {play.Result.Rounds} tur, {play.Outcome}, hash {play.Result.Hash[..16]}…");
        }

        return s.Show(await s.ActAsync("/boss/submit", Scenarios.SubmitBody(open, play.Log, claim ?? play.Outcome, hash ?? play.Result.Hash)));
    }
}
