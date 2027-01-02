using System.Globalization;
using System.Text.Json.Nodes;
using ErlikBorcu.Core.Barks;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Random;

namespace ErlikCli;

/// <summary>
/// <c>play-intro</c> (F3-04): yeni misafir hesapla Night of Inheritance'ı baştan sona oynar ve sunucunun adım makinesini
/// dener. Giriş beş adımdır (death → name → first_hero → tutorial_expedition → first_melt → done); her adımda bir atlama
/// ya da tekrar denemesi 409 olmalıdır. Crow'un iki satırı istemcide olduğu gibi replik motorundan (Core) seçilir ve kanon
/// metniyle karşılaştırılır. Sonra girişi izleyen ilk Ata Yurdu dönüşü: temel kadronun kalanı kapıya gelir, hikâye anı
/// sürer.
/// </summary>
public sealed partial class Scenarios
{
    public const string PlayIntro = "play-intro";

    /// <summary>Kanon (Kurgu İncili › Night of Inheritance): Crow'un adı verdiği satır ve ilk eritmedeki satırı.</summary>
    public static readonly IReadOnlyDictionary<string, string> CanonCrow = new Dictionary<string, string>
    {
        ["on_intro_name"] = "Adın artık Erlik. Ama ben sana bir süre daha Er diyeceğim.\nUnvan giyilir; daha omzuna oturmadı.",
        ["on_intro_first_melt"] = "Gördün mü? Bir satır daha ödendi.",
    };

    public async Task<int> PlayIntroAsync(string heir, bool firstReturn)
    {
        try
        {
            var r = await _s.Client.RegisterGuestAsync(_s.Ct);
            if (!r.Ok)
            {
                throw new ScenarioFailed($"misafir hesap açılamadı: {r.Status} {r.Error}");
            }

            var view = await _s.SyncAsync(heir);
            Expect(view, "death");
            Step($"Misafir hesap açıldı, ilk sync (mirasçı {heir}): adım death · kadro {view.Heroes.Count} · kapı {view.Door.Count} · hikâye anı {StoryMoment(view)}");
            if (view.Heroes.Count != 0 || view.Door.Count != 0)
            {
                throw new ScenarioFailed("giriş boş kadroyla ve boş kapıyla başlamalı.");
            }

            await RefuseAsync("collect_tutorial", "intro_step_mismatch", "atlama (death'te collect_tutorial)");
            view = await IntroAsync("witness_death");
            Expect(view, "name");
            Step("death → name: babanın ölümü görüldü.");

            view = await IntroAsync("accept_name");
            Expect(view, "first_hero");
            Step($"name → first_hero · Crow ({GameView.Str(view.Body, "crow_address")}): «{Crow(view, "on_intro_name")}»");
            await RefuseAsync("witness_death", "intro_step_mismatch", "geri alma (first_hero'da witness_death)");

            var door = view.Door.SingleOrDefault() ?? throw new ScenarioFailed("kapıyı kimse çalmadı.");
            if (GameView.Str(door, "kind") != "intro")
            {
                throw new ScenarioFailed($"kapıdaki kahraman girişin değil ({GameView.Str(door, "kind")}).");
            }

            Step($"Kapı çalındı: {GameView.Str(door, "name")} ({GameView.Str(door, "class")}) · dilek: {GameView.Str(door, "wish")}");
            view = await MustAsync("/door/accept", new JsonObject { ["door_hero_id"] = GameView.Id(door) }, "kapı");
            Expect(view, "tutorial_expedition");
            var hero = view.Heroes.Single();
            Step($"first_hero → tutorial_expedition: {GameView.Str(hero, "name")} konağa alındı (hikâyeli: {hero["story"]})");

            view = await IntroAsync("start_tutorial");
            var tutorial = view.Body["intro"]!["tutorial"]!;
            Step($"Öğretici sefer başladı: {_s.Print.LayerName(GameView.Str(tutorial, "layer"))} · {tutorial["duration_seconds"]} sn");
            await RefuseAsync("start_tutorial", "tutorial_already_started", "ikinci başlatma");
            await RefuseAsync("collect_tutorial", "not_finished", "erken toplama");

            var ends = tutorial["ends_at"]!.GetValue<DateTimeOffset>();
            await _s.Host.Wait.WaitAsync(ends - view.ServerTime + TimeSpan.FromSeconds(1), _s.Ct);
            view = await IntroAsync("collect_tutorial");
            Expect(view, "first_melt");
            var collected = view.Body["collected"]!;
            var item = collected["items"]!.AsArray().Single()!;
            Step($"Dönüş: kor +{collected["embers"]} · {GameView.Str(item, "rarity")} {GameView.Str(item, "slot")} · kahraman {GameView.Str(collected["returned"]![0], "status")}");
            var queue = view.Queue(0)!;
            if (queue["budget_remaining_minutes"]!.GetValue<long>() != ErlikBorcu.Core.Expeditions.DailyBudget.ExpeditionQueue.DailyBudgetMinutes)
            {
                throw new ScenarioFailed("öğretici sefer günlük bütçeden düştü.");
            }

            await RefuseAsync("start_tutorial", "intro_step_mismatch", "yeniden çalıştırma");
            view = await MustAsync("/inventory/melt", new JsonObject { ["item_id"] = GameView.Id(item) }, "erit");
            Expect(view, "done");
            var ledger = view.Body["ledger"]!;
            var page = ledger["pages"]!.AsArray().SingleOrDefault() ?? throw new ScenarioFailed("defterin ilk sayfası yazılmadı.");
            var paid = ledger["paid"]!.AsArray().SingleOrDefault() ?? throw new ScenarioFailed("Paid sütununa satır eklenmedi.");
            Step($"first_melt → done · örs parladı · Crow: «{Crow(view, "on_intro_first_melt")}»");
            Step($"Defter: sayfa {page["number"]} ({GameView.Str(page, "kind")} · {GameView.Str(page, "ancestor")} · {GameView.Str(page, "memory")}) · Paid {paid["number"]} ({GameView.Str(paid, "source")} · sayfa {paid["page"]})");
            if (!StoryMoment(view))
            {
                throw new ScenarioFailed("giriş biter bitmez hikâye anı kalktı; ilk dönüş de hikâye anıdır.");
            }

            await RefuseAsync("witness_death", "intro_done", "bitmiş girişte niyet");
            if (firstReturn)
            {
                view = await FirstReturnAsync(view, GameView.Id(hero));
            }

            _s.Print.Line($"✓ play-intro: giriş bitti (beş adım), kadro {view.Heroes.Count}, hikâye anı {StoryMoment(view)}.");
            return 0;
        }
        catch (ScenarioFailed e)
        {
            _s.Print.Line($"✗ play-intro tutmadı: {e.Message}");
            return 1;
        }
    }

    /// <summary>
    /// Giriş açık sunucuda (staging) diğer senaryoların önü: girişin sunucuda kalan adımları denetimsiz, kısa yoldan oynanır
    /// (öğretici sefer gerçek zamanda 60 sn bekler). Giriş yoksa ya da bittiyse durum olduğu gibi döner. Kadronun kalanı
    /// girişi izleyen ilk dönüşte kapıya gelir; senaryonun kapı adımı onları alır.
    /// </summary>
    private async Task<GameView> PassIntroAsync(GameView view)
    {
        for (var guard = 0; guard < 8; guard++)
        {
            var step = view.Body["intro"]?["step"]?.GetValue<string>();
            switch (step)
            {
                case null or "done":
                    return view;
                case "death":
                    view = await IntroAsync("witness_death");
                    break;
                case "name":
                    view = await IntroAsync("accept_name");
                    break;
                case "first_hero":
                    var door = view.Door.FirstOrDefault(d => GameView.Str(d, "kind") == "intro") ?? throw new ScenarioFailed("girişin kapısında kimse yok.");
                    view = await MustAsync("/door/accept", new JsonObject { ["door_hero_id"] = GameView.Id(door) }, "kapı");
                    break;
                case "tutorial_expedition":
                    var tutorial = view.Body["intro"]!["tutorial"]!;
                    if (tutorial["started_at"] == null)
                    {
                        view = await IntroAsync("start_tutorial");
                        tutorial = view.Body["intro"]!["tutorial"]!;
                    }

                    var ends = tutorial["ends_at"]!.GetValue<DateTimeOffset>();
                    if (ends > view.ServerTime)
                    {
                        await _s.Host.Wait.WaitAsync(ends - view.ServerTime + TimeSpan.FromSeconds(1), _s.Ct);
                    }

                    view = await IntroAsync("collect_tutorial");
                    break;
                case "first_melt":
                    var item = view.Body["inventory"]!.AsArray().FirstOrDefault(i => i!["equipped_hero"] == null)
                        ?? throw new ScenarioFailed("girişte eritilecek eşya yok.");
                    view = await MustAsync("/inventory/melt", new JsonObject { ["item_id"] = GameView.Id(item) }, "erit");
                    break;
                default:
                    throw new ScenarioFailed($"girişin bilinmeyen adımı: {step}");
            }
        }

        throw new ScenarioFailed("giriş bitmedi.");
    }

    /// <summary>Girişi izleyen ilk dönüş: temel kadronun kalanı kapıya gelir, hepsi alınır; hikâye anı sürer.</summary>
    private async Task<GameView> FirstReturnAsync(GameView view, Guid hero)
    {
        view = await MustAsync("/expeditions/ordinary/start", new JsonObject
        {
            ["queue_index"] = 0, ["hero_ids"] = Session.Ids(new[] { hero }), ["layer"] = Layer.Id.Value, ["duration_minutes"] = 30,
        }, "sefer başlat");
        Step($"Girişten sonraki ilk sefer: {_s.Print.LayerName(Layer.Id.Value)} · 30 dk");
        view = await WaitForQueueAsync(view, 0);
        view = await MustAsync("/expeditions/collect", new JsonObject { ["kind"] = "ordinary", ["queue_index"] = 0 }, "dönüş topla");
        var floor = view.Door.Where(d => GameView.Str(d, "kind") == "floor").ToList();
        var baseRoster = view.Body["lodge"]!["base_roster"]!.GetValue<int>();
        Step($"İlk Ata Yurdu dönüşü: kapıda {floor.Count} alt sınır kahramanı (temel sayı {baseRoster}) · hikâye anı {StoryMoment(view)}");
        foreach (var d in floor)
        {
            view = await MustAsync("/door/accept", new JsonObject { ["door_hero_id"] = GameView.Id(d) }, "kapı");
        }

        var roster = view.Body["lodge"]!["roster"]!.GetValue<int>();
        if (roster != baseRoster || !StoryMoment(view))
        {
            throw new ScenarioFailed($"ilk dönüşte kadro temel sayıya dolmadı ya da hikâye anı kalktı (kadro {roster}, temel {baseRoster}).");
        }

        Step($"Kadro temel sayıya doldu: {roster}.");
        return view;
    }

    /// <summary>Crow'un satırı: istemcide olduğu gibi replik motorundan (hitap ve bark_seed sunucudan); kanonla aynı olmalı.</summary>
    private string Crow(GameView view, string trigger)
    {
        var address = Enum.Parse<CrowAddress>(GameView.Str(view.Body, "crow_address").Replace("_", ""), ignoreCase: true);
        var seed = new BarkSeed(ulong.Parse(GameView.Str(view.Body, "bark_seed"), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        var line = BarkEngine.SelectCrow(_s.Pack, trigger, new BarkContext(address, null, view.ServerTime.ToUnixTimeSeconds()), BarkHistory.Empty, seed)
            .Line?.Text ?? throw new ScenarioFailed($"Crow'un {trigger} satırı yok ({address}).");
        if (line != CanonCrow[trigger])
        {
            throw new ScenarioFailed($"Crow'un {trigger} satırı kanondan farklı: «{line}»");
        }

        return line.Replace("\n", " ", StringComparison.Ordinal);
    }

    private Task<GameView> IntroAsync(string intent) => MustAsync("/intro/advance", new JsonObject { ["intent"] = intent }, intent);

    private async Task RefuseAsync(string intent, string error, string what)
    {
        var r = await _s.ActAsync("/intro/advance", new JsonObject { ["intent"] = intent });
        if (r.Status != 409 || r.Error != error)
        {
            throw new ScenarioFailed($"{what}: 409 {error} beklendi, {r.Status} {r.Error} geldi.");
        }

        Step($"Reddedildi ({what}): 409 {error}");
    }

    private static bool StoryMoment(GameView view) => view.Body["intro"]!["story_moment"]!.GetValue<bool>();

    private static void Expect(GameView view, string step)
    {
        var actual = GameView.Str(view.Body["intro"], "step");
        if (actual != step)
        {
            throw new ScenarioFailed($"adım {step} beklendi, {actual} geldi.");
        }
    }
}
