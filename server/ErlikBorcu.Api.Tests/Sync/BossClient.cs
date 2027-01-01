using System.Globalization;
using System.Text.Json.Nodes;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Trust;
using ErlikBorcu.Domain.Seeds;

namespace ErlikBorcu.Api.Tests.Sync;

/// <summary>
/// Testlerde istemcinin boss tarafı: yanıttaki boss_seed ve dondurulan takımla savaşı Core'da kurar, otomatik oyuncuyla
/// oynar. Ayrıca istenen oturumun istenen sonuçla bittiği kol_seed'i arar (arama sabit: her koşuda aynı değer).
/// </summary>
internal static class BossClient
{
    /// <summary>Arama büyük değerlerden başlar: kol_seed'in ondalık ve onaltılık yazımı yanıtta rastlantıyla geçmesin.</summary>
    public const ulong SearchFrom = 0x5EED_B055_0000_0000UL;

    /// <summary>
    /// İstemcinin yaptığı: yanıttaki boss_seed ve takımla savaşı kurar, otomatik oyuncuyla oynar. Takımın statları
    /// yanıttakilerle aynı olmalı (istemci aynı başlangıcı görür).
    /// </summary>
    public static (string[] Log, BattleResult Result) Play(ContentPack pack, JsonNode session)
    {
        var seed = new BossSeed(ulong.Parse(session["boss_seed"]!.GetValue<string>(), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        var members = session["team"]!.AsArray().Select(m => new ExpeditionMember(new HeroId(m!["combat_id"]!.GetValue<string>()),
            Enum.Parse<HeroClass>(m["class"]!.GetValue<string>(), ignoreCase: true), Array.Empty<ItemInstance>(), m["injured"]!.GetValue<bool>(),
            new HeroTrust(m["trust"]!.GetValue<int>()))).ToArray();
        var boss = pack.GetBoss(new BossId(session["boss"]!.GetValue<string>()));
        var initial = BattleState.Create(BattleBalance.For(boss), members, Fixed.FromRaw(session["difficulty"]!.GetValue<long>()));
        Assert.Equal(initial.Boss.MaxHp, session["boss_max_hp"]!.GetValue<long>());
        foreach (var (hero, view) in initial.Heroes.Zip(session["team"]!.AsArray()))
        {
            Assert.Equal((hero.MaxHp, hero.Damage.Raw, hero.Toughness.Raw, hero.Speed.Raw),
                (view!["max_hp"]!.GetValue<long>(), view["damage"]!.GetValue<long>(), view["toughness"]!.GetValue<long>(), view["speed"]!.GetValue<long>()));
        }

        var log = AutoPlayer.Play(seed, initial);
        return (log.Select(i => i.ToString()).ToArray(), BattleReplay.Run(seed, initial, log).Result!);
    }

    /// <summary>
    /// Paketin bütün kadrosu (kimlik sırasıyla, kuşamsız, güvensiz) ilk katta <paramref name="session"/> numaralı oturumda
    /// <paramref name="injured"/> yaralılığıyla savaşınca sonucu <paramref name="win"/> olan ilk kol_seed.
    /// </summary>
    public static ulong FindKol(ContentPack pack, Func<int, bool> injured, ulong session, bool win, int tries = 500)
    {
        var layer = pack.Layers.OrderBy(l => l.Order).First();
        var team = pack.Heroes.OrderBy(h => h.Id.Value, StringComparer.Ordinal)
            .Select((h, i) => new ExpeditionMember(h.Id, h.Class, Array.Empty<ItemInstance>(), injured(i), HeroTrust.None)).ToArray();
        var initial = BattleState.Create(BattleBalance.For(layer.Boss), team, Fixed.One);
        for (var kol = SearchFrom; kol < SearchFrom + (ulong)tries; kol++)
        {
            var seed = RootSeeds.KolFromStored(kol).Gen(1).Descent(0).Boss((ulong)layer.Order, session);
            if (BattleReplay.Run(seed, initial, AutoPlayer.Play(seed, initial)).Result!.Won == win)
            {
                return kol;
            }
        }

        throw new InvalidOperationException("Uygun kol_seed bulunamadı.");
    }

    public static string Hex(BossSeed seed) => seed.Value.ToString("x16", CultureInfo.InvariantCulture);
}
