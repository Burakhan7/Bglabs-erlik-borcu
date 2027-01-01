using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Trust;

namespace ErlikCli;

/// <summary>Yerelde oynanan boss savaşı: gönderilecek girdi kaydı ve Core'un sonucu.</summary>
public sealed record BossPlay(string[] Log, BattleResult Result)
{
    public string Outcome => Result.Won ? "victory" : "defeat";
}

/// <summary>
/// Unity istemcisinin boss tarafı, komut satırında: <c>/boss/start</c> yanıtındaki <c>boss_seed</c> ve dondurulan takımla
/// (stat, yaralılık, güven, kuşam) savaşı Core'da kurar, Core'un otomatik oyuncusuyla oynar, girdi kaydını üretir. Kol_seed
/// ya da başka bir seed istemciye gelmez; savaşın yaprağı yalnızca boss_seed'dir.
/// </summary>
public static class BossPlayer
{
    public static BossPlay Play(ContentPack pack, JsonNode session)
    {
        var initial = Initial(pack, session);
        var seed = new BossSeed(ulong.Parse(GameView.Str(session, "boss_seed"), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        var log = AutoPlayer.Play(seed, initial);
        var replay = BattleReplay.Run(seed, initial, log);
        if (!replay.IsValid)
        {
            throw new CliException($"Otomatik oyuncunun kaydı Core'da geçmedi ({replay.Error}, adım {replay.ErrorIndex}).");
        }

        return new BossPlay(log.Select(i => i.ToString()).ToArray(), replay.Result!);
    }

    /// <summary>
    /// Savaşın başlangıç durumu. Takımın Core'da hesaplanan statları yanıttakilerle (<c>max_hp</c>, <c>damage</c>,
    /// <c>toughness</c>, <c>speed</c>) birebir aynı olmalı; değilse istemci başka bir savaş oynar ve kayıt reddedilir, bu
    /// yüzden göndermeden durur.
    /// </summary>
    public static BattleState Initial(ContentPack pack, JsonNode session)
    {
        var layer = new LayerId(GameView.Str(session, "layer"));
        var team = session["team"]!.AsArray();
        var members = team.Select(m => new ExpeditionMember(new HeroId(GameView.Str(m, "combat_id")),
            Enum.Parse<HeroClass>(GameView.Str(m, "class"), ignoreCase: true),
            m!["equipment"]!.AsArray().Select((item, i) => Item(pack, layer, item!, i)).ToArray(),
            m["injured"]!.GetValue<bool>(), new HeroTrust(m["trust"]!.GetValue<int>()))).ToArray();
        var boss = pack.GetBoss(new BossId(GameView.Str(session, "boss")));
        var initial = BattleState.Create(BattleBalance.For(boss), members, Fixed.FromRaw(session["difficulty"]!.GetValue<long>()));

        var mismatches = new List<string>();
        if (initial.Boss.MaxHp != session["boss_max_hp"]!.GetValue<long>())
        {
            mismatches.Add($"boss canı {initial.Boss.MaxHp} ≠ {session["boss_max_hp"]}");
        }

        foreach (var (hero, view) in initial.Heroes.Zip(team))
        {
            var local = (hero.MaxHp, hero.Damage.Raw, hero.Toughness.Raw, hero.Speed.Raw);
            var server = (view!["max_hp"]!.GetValue<long>(), view["damage"]!.GetValue<long>(), view["toughness"]!.GetValue<long>(),
                view["speed"]!.GetValue<long>());
            if (local != server)
            {
                mismatches.Add($"{hero.Id.Value}: yerel {local} ≠ sunucu {server}");
            }
        }

        return mismatches.Count == 0
            ? initial
            : throw new CliException("Yerel savaş sunucunun dondurduğu takımla aynı başlamıyor (içerik paketi farklı olabilir): " +
                string.Join("; ", mismatches));
    }

    /// <summary>
    /// Dondurulan kuşamdaki eşya. Statı yalnızca affix'ler belirler; eşyanın Core kimliği (instance_id) istemciye gelmez ve
    /// savaşı etkilemez, sıra numarası verilir.
    /// </summary>
    private static ItemInstance Item(ContentPack pack, LayerId layer, JsonNode item, int index)
    {
        Item? baseItem = null;
        if (GameView.Str(item, "item") is { Length: > 0 } id && !pack.TryGetItem(new ItemId(id), out baseItem))
        {
            throw new CliException($"{id} içerik paketinde yok.");
        }

        var affixes = item["affixes"]!.AsArray().Select(a => pack.TryGetAffix(new AffixId(GameView.Str(a, "affix")), out var affix)
            ? Affix(affix, Fixed.FromRaw(a!["value"]!.GetValue<long>()))
            : throw new CliException($"{GameView.Str(a, "affix")} içerik paketinde yok.")).ToList();
        var set = GameView.Str(item, "set") is { Length: > 0 } s ? new SetId(s) : (SetId?)null;
        return ItemInstance.Restore(new ItemInstanceId((ulong)index + 1), layer, baseItem,
            Enum.Parse<ItemSlot>(GameView.Str(item, "slot"), ignoreCase: true), Enum.Parse<Rarity>(GameView.Str(item, "rarity"), ignoreCase: true),
            affixes, null, set, false, 0);
    }

    // Core'da RolledAffix'in kurucusu internal (yalnızca Core ve sunucu affix üretir/geri kurar) ve F2-09 Core'a dokunmaz.
    // İstemci sunucunun gönderdiği (affix, değer) çiftini bu kurucuyla geri kurar; değerler sunucununkidir, istemci affix
    // üretmez. Statlar yukarıda sunucununkilerle karşılaştırılır. Kalıcı çözüm Core'a public bir geri kurucu eklemektir
    // (Unity istemcisi de buna ihtiyaç duyacak).
    private static readonly ConstructorInfo AffixConstructor =
        typeof(RolledAffix).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, new[] { typeof(Affix), typeof(Fixed) })
        ?? throw new InvalidOperationException("Core'da RolledAffix(Affix, Fixed) kurucusu bulunamadı.");

    private static RolledAffix Affix(Affix affix, Fixed value) => (RolledAffix)AffixConstructor.Invoke(new object[] { affix, value });
}
