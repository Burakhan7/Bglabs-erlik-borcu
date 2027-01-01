using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using ErlikBorcu.Core.Anvil;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;

namespace ErlikCli;

/// <summary>
/// Faz 2 kapısının iki senaryosu. İkisi de yeni bir misafir hesapla başlar (kendi profilinde: kullanıcının
/// <c>default</c> hesabına dokunmaz) ve yalnızca HTTP uçlarını kullanır. Bekleme <see cref="CliHost.Wait"/>'tir: gerçek
/// sunucuda gerçek zaman, testte süreç içi sunucunun sahte saati.
/// <list type="bullet">
/// <item><c>play-floor1</c>: sefer → dönüş → kapı → kuşanma → (gerekirse eritme/reroll) → derinlik %100 → boss → Goldblack zaferi.</item>
/// <item><c>forge-boss</c>: boss kapısı açıkken üç sahte deneme; üçü de <c>rejected</c> olmalı, kor, envanter ve kat ilerlemesi değişmemeli.</item>
/// </list>
/// </summary>
public sealed partial class Scenarios
{
    public const string PlayFloor1 = "play-floor1";
    public const string ForgeBoss = "forge-boss";

    /// <summary>Kapı açılmazsa en fazla bu kadar sefer denenir.</summary>
    public const int MaxExpeditions = 6;

    private static readonly string[] Slots = { "weapon", "armor", "ring" };

    private readonly Session _s;
    private int _step;
    private bool _rerolled;

    public Scenarios(Session session)
    {
        _s = session;
    }

    private Layer Layer => _s.FirstLayer;

    public static JsonObject SubmitBody(JsonObject session, IEnumerable<string> log, string outcome, string hash) => new()
    {
        ["session_id"] = GameView.Id(session),
        ["log"] = new JsonArray(log.Select(l => (JsonNode)JsonValue.Create(l)!).ToArray()),
        ["outcome"] = outcome,
        ["hash"] = hash,
    };

    // ---- play-floor1 ----

    public async Task<int> PlayFloor1Async(string heir, int firstMinutes)
    {
        try
        {
            var view = await NewGuestAsync(heir);
            view = await ReachBossGateAsync(view, firstMinutes, outfit: true);

            var team = Session.Team(view, null);
            view = await MustAsync("/boss/start", new JsonObject { ["hero_ids"] = Session.Ids(team), ["layer"] = Layer.Id.Value }, "boss start");
            var session = view.BossSession!;
            var worn = session["team"]!.AsArray().Sum(m => m!["equipment"]!.AsArray().Count);
            Step($"Boss oturumu açıldı: {GameView.Str(session, "boss_name")} · takım {Names(view, team)} (dondurulan kuşam: {worn} eşya) · boss_seed {GameView.Str(session, "boss_seed")}");
            var play = BossPlayer.Play(_s.Pack, session);
            Step($"Savaş yerelde oynandı (Core, otomatik oyuncu): {play.Log.Length} girdi, {play.Result.Rounds} tur, {play.Outcome}, hash {play.Result.Hash[..16]}…");

            view = await MustAsync("/boss/submit", SubmitBody(session, play.Log, play.Outcome, play.Result.Hash), "boss submit");
            var result = (JsonObject)view.Body["boss_result"]!;
            Step($"Sunucu yeniden oynattı: {GameView.Str(result, "status")} · kor +{result["embers"]} · eşya {result["items"]!.AsArray().Count} · kat temizlendi: {(result["floor_cleared"]!.GetValue<bool>() ? "evet" : "hayır")}");

            var floor = view.Floor(Layer.Id.Value);
            var defeated = floor?["boss_defeated"]?.GetValue<bool>() ?? false;
            _s.Print.Line();
            _s.Print.Line("Kat ilerlemesi:");
            foreach (var f in view.Floors)
            {
                _s.Print.Line($"  {_s.Print.LayerName(GameView.Str(f, "layer"))}: derinlik {Printer.Depth(f["depth"]!.GetValue<int>())} · {(f["boss_defeated"]!.GetValue<bool>() ? "boss yenildi" : "boss yenilmedi")}");
            }

            _s.Print.Line($"Kuşak {view.Body["generation"]!["number"]} · kor {view.Embers} · envanter {view.Inventory.Count} · kadro {view.Heroes.Count}");
            if (GameView.Str(result, "status") != "won" || !defeated)
            {
                throw new ScenarioFailed($"{GameView.Str(session, "boss_name")} yenilmedi ({GameView.Str(result, "status")}).");
            }

            _s.Print.Line($"✓ play-floor1: {GameView.Str(session, "boss_name")} yenildi, Kat {Layer.Order} temizlendi.");
            return 0;
        }
        catch (ScenarioFailed e)
        {
            _s.Print.Line($"✗ play-floor1 tutmadı: {e.Message}");
            return 1;
        }
    }

    // ---- forge-boss ----

    public async Task<int> ForgeBossAsync(string heir)
    {
        try
        {
            var view = await NewGuestAsync(heir);
            view = await ReachBossGateAsync(view, 0, outfit: false);
            var before = Snapshot(view);
            Step($"Hazır: {before}");
            var failures = new List<string>();

            // (a) Girdi kaydı değiştirilmiş: tek girdinin sahibi başka kahraman; sonuç "victory", hash gerçek kaydınki.
            var (s1, _) = await OpenSessionAsync(view);
            var play1 = BossPlayer.Play(_s.Pack, s1);
            var (index, forged) = ChangeOneInput(s1, play1.Log);
            Step($"(a) Değiştirilmiş kayıt: oturum 1, adım {index} '{play1.Log[index]}' → '{forged[index]}'; sonuç victory, hash gerçek kaydınki ({play1.Result.Hash[..16]}…)");
            view = await MustAsync("/boss/submit", SubmitBody(s1, forged, "victory", play1.Result.Hash), "boss submit (a)");
            Verdict(view, before, failures, "a");

            // (b) Uydurma "kazandım": gerçek kayıt, sonuç victory, hash uydurma.
            var (s2, _) = await OpenSessionAsync(view);
            var play2 = BossPlayer.Play(_s.Pack, s2);
            var fake = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("kazandım"))).ToLowerInvariant();
            Step($"(b) Uydurma sonuç: oturum 2, gerçek kayıt ({play2.Log.Length} girdi, yerelde {play2.Outcome}); sonuç victory, hash uydurma ({fake[..16]}…)");
            view = await MustAsync("/boss/submit", SubmitBody(s2, play2.Log, "victory", fake), "boss submit (b)");
            Verdict(view, before, failures, "b");

            // (c) Başka oturumun kaydı: oturum 1'in gerçek kaydı, sonucu ve hash'i oturum 3'e.
            var (s3, _) = await OpenSessionAsync(view);
            Step($"(c) Başka oturumun kaydı: oturum 1'in gerçek kaydı ({play1.Log.Length} girdi, {play1.Outcome}, hash {play1.Result.Hash[..16]}…) oturum 3'e (boss_seed {GameView.Str(s3, "boss_seed")})");
            view = await MustAsync("/boss/submit", SubmitBody(s3, play1.Log, play1.Outcome, play1.Result.Hash), "boss submit (c)");
            Verdict(view, before, failures, "c");

            var after = Snapshot(view);
            _s.Print.Line();
            _s.Print.Line($"Önce:  {before}");
            _s.Print.Line($"Sonra: {after}");
            if (failures.Count > 0)
            {
                throw new ScenarioFailed(string.Join("; ", failures));
            }

            _s.Print.Line("✓ forge-boss: üç sahte deneme de reddedildi; kor, envanter ve kat ilerlemesi değişmedi.");
            return 0;
        }
        catch (ScenarioFailed e)
        {
            _s.Print.Line($"✗ forge-boss tutmadı: {e.Message}");
            return 1;
        }
    }

    /// <summary>
    /// Tek girdi değişir: <paramref name="log"/>'un 3. girdisinin (kayıt kısaysa sonuncunun) sahibi takımdaki başka bir
    /// kahraman olur; takım tek kişiyse eylem değişir.
    /// </summary>
    public static (int Index, string[] Log) ChangeOneInput(JsonObject session, IReadOnlyList<string> log)
    {
        var forged = log.ToArray();
        var index = Math.Min(2, forged.Length - 1);
        var parts = forged[index].Split(' ');
        var other = session["team"]!.AsArray().Select(m => GameView.Str(m, "combat_id")).FirstOrDefault(id => id != parts[0]);
        forged[index] = other != null
            ? string.Join(' ', new[] { other }.Concat(parts.Skip(1)))
            : $"{parts[0]} {(parts[1] == "Attack" ? "Defend" : "Attack")} {(parts[1] == "Attack" ? "-" : "boss")}";
        return (index, forged);
    }

    private void Verdict(GameView view, FloorSnapshot before, List<string> failures, string attempt)
    {
        var r = (JsonObject)view.Body["boss_result"]!;
        var status = GameView.Str(r, "status");
        var error = GameView.Str(r, "error");
        var at = r["error_index"] is JsonValue ix ? $" (adım {ix})" : "";
        var now = Snapshot(view);
        var noReward = r["embers"]!.GetValue<long>() == 0 && r["items"]!.AsArray().Count == 0 && !r["floor_cleared"]!.GetValue<bool>() &&
            r["hash"] == null && now.Equals(before);
        _s.Print.Line($"    sunucu: {status} · hata {error}{at} · kor +{r["embers"]} · eşya {r["items"]!.AsArray().Count} · kat temizlendi: {(r["floor_cleared"]!.GetValue<bool>() ? "evet" : "hayır")}");
        _s.Print.Line($"    ödül yazılmadı mı: {(noReward ? "evet" : "HAYIR")} ({now})");
        if (status != "rejected")
        {
            failures.Add($"({attempt}) {status} döndü, rejected bekleniyordu");
        }

        if (!noReward)
        {
            failures.Add($"({attempt}) ödül ya da ilerleme değişti: önce {before}, sonra {now}");
        }
    }

    private async Task<(JsonObject Session, GameView View)> OpenSessionAsync(GameView view)
    {
        var team = Session.Team(view, null);
        view = await MustAsync("/boss/start", new JsonObject { ["hero_ids"] = Session.Ids(team), ["layer"] = Layer.Id.Value }, "boss start");
        var session = view.BossSession!;
        _s.Print.Line($"    oturum {Refs.Short(GameView.Id(session))} açıldı · boss_seed {GameView.Str(session, "boss_seed")} · takım {Names(view, team)}");
        return (session, view);
    }

    /// <summary>Ödülün ve ilerlemenin izlenen hali: kor, envanterdeki eşya kimlikleri, katın derinliği ve boss durumu.</summary>
    private FloorSnapshot Snapshot(GameView view)
    {
        var floor = view.Floor(Layer.Id.Value);
        return new FloorSnapshot(view.Embers, string.Join(",", view.Inventory.Select(i => GameView.Id(i)).OrderBy(i => i)), view.Inventory.Count,
            floor?["depth"]?.GetValue<int>() ?? 0, floor?["boss_defeated"]?.GetValue<bool>() ?? false);
    }

    private sealed record FloorSnapshot(long Embers, string ItemIds, int Items, int Depth, bool BossDefeated)
    {
        public override string ToString() =>
            $"kor {Embers} · envanter {Items} eşya · kat derinliği {Printer.Depth(Depth)} · boss {(BossDefeated ? "yenildi" : "yenilmedi")}";
    }

    // ---- Ortak adımlar ----

    private async Task<GameView> NewGuestAsync(string heir)
    {
        var r = await _s.Client.RegisterGuestAsync(_s.Ct);
        if (!r.Ok)
        {
            throw new ScenarioFailed($"misafir hesap açılamadı: {r.Status} {r.Error}");
        }

        var view = await _s.SyncAsync(heir);
        Step($"Misafir hesap açıldı, ilk sync (mirasçı {heir}): kadro {Names(view, view.Heroes.Select(h => GameView.Id(h)))} · kor {view.Embers}");
        if (view.Body["intro"]?["step"]?.GetValue<string>() is { } step && step != "done")
        {
            // F3-04: giriş açık sunucuda yeni hesap girişle başlar; önce o oynanır (play-intro'nun denetimleri olmadan).
            view = await PassIntroAsync(view);
            Step($"Giriş kısa yoldan oynandı ({step} → done): kadro {Names(view, view.Heroes.Select(h => GameView.Id(h)))}, kalanı ilk dönüşte kapıdan gelir.");
        }

        return await DoorAsync(view);
    }

    /// <summary>Sefer → bekleme → dönüş döngüsü, ilk katın derinliği %100 olup boss kapısı açılana kadar.</summary>
    private async Task<GameView> ReachBossGateAsync(GameView view, int firstMinutes, bool outfit)
    {
        for (var n = 1; ; n++)
        {
            if (view.Floor(Layer.Id.Value) is { } f && f["boss_gate_open"]!.GetValue<bool>())
            {
                Step($"Derinlik {Printer.Depth(f["depth"]!.GetValue<int>())}: {_s.Print.LayerName(Layer.Id.Value)} boss kapısı açık.");
                return view;
            }

            if (n > MaxExpeditions)
            {
                throw new ScenarioFailed($"{MaxExpeditions} seferde boss kapısı açılmadı.");
            }

            var depth = view.Floor(Layer.Id.Value)?["depth"]?.GetValue<int>() ?? 0;
            var needed = NeededMinutes(depth);
            var minutes = Math.Clamp(n == 1 && firstMinutes > 0 ? Math.Min(firstMinutes, needed) : needed, 30, ErlikBorcu.Core.Expeditions.DailyBudget.ExpeditionQueue.DailyBudgetMinutes);
            var team = Session.Team(view, null);
            view = await MustAsync("/expeditions/ordinary/start", new JsonObject
            {
                ["queue_index"] = 0, ["hero_ids"] = Session.Ids(team), ["layer"] = Layer.Id.Value, ["duration_minutes"] = minutes,
            }, "sefer başlat");
            Step($"Sefer {n}: {_s.Print.LayerName(Layer.Id.Value)} · {minutes} dk · takım {Names(view, team)}");
            view = await WaitForQueueAsync(view, 0);

            view = await MustAsync("/expeditions/collect", new JsonObject { ["kind"] = "ordinary", ["queue_index"] = 0 }, "dönüş topla");
            var c = view.Body["collected"]!;
            var floorDepth = view.Floor(Layer.Id.Value)?["depth"]?.GetValue<int>() ?? 0;
            Step($"Dönüş: {(c["defeated"]!.GetValue<bool>() ? "yenildi" : "tamam")} · kor +{c["embers"]} (toplam {view.Embers}) · {c["items"]!.AsArray().Count} eşya · kat derinliği {Printer.Depth(floorDepth)}");
            _s.Print.NewItems(c["items"]!.AsArray());

            view = await DeathsAsync(view);
            view = await DoorAsync(view);
            if (outfit)
            {
                view = await OutfitAsync(view, Session.Team(view, null));
            }
        }
    }

    /// <summary>Kuyruğun seferi bitene kadar sunucu saatinde bekler (sunucunun bildirdiği kalan süre kadar).</summary>
    private async Task<GameView> WaitForQueueAsync(GameView view, int queue)
    {
        for (var i = 0; i < 20; i++)
        {
            var e = view.Queue(queue)?["expedition"] ?? throw new ScenarioFailed($"kuyruk {queue}'da sefer yok.");
            if (e["finished"]!.GetValue<bool>())
            {
                return view;
            }

            var remaining = Math.Max(1, e["duration_minutes"]!.GetValue<int>() - e["minutes_elapsed"]!.GetValue<int>());
            _s.Print.Line($"    ⏳ sunucu saatiyle {remaining} dk bekleniyor (şimdi {Printer.Time(view.ServerTime)})");
            await _s.Host.Wait.WaitAsync(TimeSpan.FromMinutes(remaining) + TimeSpan.FromSeconds(5), _s.Ct);
            view = await _s.SyncAsync();
        }

        throw new ScenarioFailed("sefer beklenen sürede bitmedi.");
    }

    /// <summary>Karar bekleyen ölü varsa gömülür (bu senaryolarda sıradan seferde ölüm yok; derin sefer kullanılmaz).</summary>
    private async Task<GameView> DeathsAsync(GameView view)
    {
        foreach (var dead in view.PendingDeaths)
        {
            view = await MustAsync("/expeditions/death-decision", new JsonObject { ["hero_id"] = dead, ["decision"] = "bury" }, "göm");
            Step($"Ölüm kararı: {Refs.Short(dead)} gömüldü.");
        }

        return view;
    }

    /// <summary>Kapıda bekleyen herkes konakta yer varsa kadroya alınır, yoksa geri çevrilir.</summary>
    private async Task<GameView> DoorAsync(GameView view)
    {
        while (view.Door.Count > 0)
        {
            var door = view.Door[0];
            var lodge = view.Body["lodge"]!;
            var room = lodge["roster"]!.GetValue<int>() < lodge["slots"]!.GetValue<int>();
            view = await MustAsync(room ? "/door/accept" : "/door/decline", new JsonObject { ["door_hero_id"] = GameView.Id(door) }, "kapı");
            Step($"Kapı ({GameView.Str(door, "kind")}): {GameView.Str(door, "name")} ({GameView.Str(door, "class")}, {GameView.Str(door, "profession")}) {(room ? "kadroya alındı" : "geri çevrildi (konak dolu)")} · kadro {view.Body["lodge"]!["roster"]}/{view.Body["lodge"]!["base_roster"]} temel");
        }

        return view;
    }

    /// <summary>
    /// Kuşanma: takımdaki her kahramanın her yuvasına boştaki en iyi affix'li eşya (nadirlik, sonra affix toplamı) daha iyiyse takılır.
    /// İlk seferde bir kez: kuşanılmış en zayıf (Common olmayan) eşyaya reroll; kor yetmezse önce artan eşyalar eritilir.
    /// </summary>
    private async Task<GameView> OutfitAsync(GameView view, IReadOnlyList<Guid> team)
    {
        var equipped = new List<string>();
        foreach (var hero in team)
        {
            foreach (var slot in Slots)
            {
                var current = view.Inventory.FirstOrDefault(i => Wearer(i) == hero && GameView.Str(i, "slot") == slot);
                // Affix'siz eşya stat vermez: yalnızca affix'liler takılır.
                var best = view.Inventory.Where(i => Wearer(i) == null && GameView.Str(i, "slot") == slot && i["affixes"]!.AsArray().Count > 0)
                    .OrderByDescending(Score).FirstOrDefault();
                if (best == null || (current != null && Score(best) <= Score(current)))
                {
                    continue;
                }

                view = await MustAsync("/inventory/equip", new JsonObject { ["item_id"] = GameView.Id(best), ["hero_id"] = hero, ["slot"] = slot }, "kuşan");
                equipped.Add($"{Printer.HeroName(view, hero)} ← {_s.Print.ItemText(best)}");
            }
        }

        Step(equipped.Count == 0 ? "Kuşanma: takılacak daha iyi eşya yok." : "Kuşanma:");
        foreach (var e in equipped)
        {
            _s.Print.Line($"    {e}");
        }

        if (_rerolled)
        {
            return view;
        }

        var weakest = view.Inventory.Where(i => Wearer(i) is { } w && team.Contains(w) && Rarity(i) != ErlikBorcu.Core.Content.Rarity.Common)
            .OrderBy(Score).FirstOrDefault();
        if (weakest == null)
        {
            return view;
        }

        _rerolled = true;
        var cost = AnvilBalance.RerollCost(Rarity(weakest));
        foreach (var spare in view.Inventory.Where(i => Wearer(i) == null).OrderBy(Score).ToList())
        {
            if (view.Embers >= cost)
            {
                break;
            }

            var melt = await _s.ActAsync("/inventory/melt", new JsonObject { ["item_id"] = GameView.Id(spare) });
            if (melt.Ok)
            {
                view = new GameView((JsonObject)melt.Body!);
                Step($"Eritme: {_s.Print.ItemText(spare)} → +{view.Body["anvil"]!["embers_gained"]} kor (toplam {view.Embers})");
            }
            else
            {
                Step($"Eritme reddedildi: {melt.Status} {melt.Error}");
            }
        }

        if (view.Embers < cost)
        {
            Step($"Reroll atlandı: kor yetmiyor ({view.Embers}/{cost}).");
            return view;
        }

        view = await MustAsync("/inventory/reroll", new JsonObject { ["item_id"] = GameView.Id(weakest) }, "reroll");
        var anvil = view.Body["anvil"]!;
        Step($"Reroll: {_s.Print.ItemText(weakest)} → {_s.Print.ItemText((JsonObject)anvil["result"]!)} (−{anvil["embers_spent"]} kor, kalan {view.Embers})");
        return view;
    }

    private int NeededMinutes(int depth)
    {
        var perMinute = ExpeditionBalance.DepthPerMinute(Layer.Order);
        var left = Math.Max(0, ExpeditionBalance.FullDepth - depth);
        return (left + perMinute - 1) / perMinute;
    }

    private static Guid? Wearer(JsonObject item) => item["equipped_hero"] is JsonValue v && v.TryGetValue<Guid>(out var id) ? id : null;

    private static Rarity Rarity(JsonObject item) => Enum.Parse<Rarity>(GameView.Str(item, "rarity"), ignoreCase: true);

    private static long Score(JsonObject item) =>
        (long)Rarity(item) * 1_000_000_000_000L + item["affixes"]!.AsArray().Sum(a => a!["value"]!.GetValue<long>());

    private static string Names(GameView view, IEnumerable<Guid> heroes) => string.Join(", ", heroes.Select(h => Printer.HeroName(view, h)));

    private void Step(string text) => _s.Print.Line($"[{++_step}] {text}");

    private async Task<GameView> MustAsync(string path, JsonObject body, string what)
    {
        var r = await _s.ActAsync(path, body);
        return r.Ok && r.Body is JsonObject o ? new GameView(o) : throw new ScenarioFailed($"{what} ({path}) reddedildi: {r.Status} {r.Error}");
    }

    private sealed class ScenarioFailed : Exception
    {
        public ScenarioFailed(string message)
            : base(message)
        {
        }
    }
}
