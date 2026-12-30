using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Numerics;

namespace ErlikBorcu.Core.Combat
{
    /// <summary>Boss hamlesinin türü.</summary>
    public enum BossMoveKind
    {
        /// <summary>Tek hedefe vuruş; siperdeki Alp varsa ona gider.</summary>
        Strike = 0,

        /// <summary>Ayaktaki bütün kahramanlara vuruş.</summary>
        Wave = 1,

        /// <summary>Boss kendini güçlendirir: her yığın hasarına yüzde ekler.</summary>
        Empower = 2,
    }

    /// <summary>Boss'un bir hamlesi.</summary>
    public sealed class BossMove
    {
        public BossMove(string id, string name, BossMoveKind kind, int weight, Fixed power)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Kind = kind;
            Weight = weight > 0 ? weight : throw new ArgumentOutOfRangeException(nameof(weight));
            Power = power;
        }

        /// <summary>Olay kaydındaki ad (değişmez, hash'e girer).</summary>
        public string Id { get; }

        public string Name { get; }

        public BossMoveKind Kind { get; }

        /// <summary>Seçilme ağırlığı.</summary>
        public int Weight { get; }

        /// <summary>Vuruşta hasar çarpanı; Empower'da yığın başına hasar yüzdesi (kesir).</summary>
        public Fixed Power { get; }
    }

    /// <summary>Bir boss'un savaş tanımı (statlar ve hamle listesi).</summary>
    public sealed class BossDefinition
    {
        public BossDefinition(BossId id, string name, Fixed damage, Fixed toughness, Fixed speed, long maxHp, IEnumerable<BossMove> moves)
        {
            Id = id;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Damage = damage;
            Toughness = toughness;
            Speed = speed;
            MaxHp = maxHp > 0 ? maxHp : throw new ArgumentOutOfRangeException(nameof(maxHp));
            var list = new List<BossMove>(moves ?? throw new ArgumentNullException(nameof(moves)));
            if (list.Count == 0)
            {
                throw new ArgumentException("Boss'un en az bir hamlesi olmalı.", nameof(moves));
            }

            Moves = list.AsReadOnly();
        }

        public BossId Id { get; }

        public string Name { get; }

        public Fixed Damage { get; }

        public Fixed Toughness { get; }

        public Fixed Speed { get; }

        public long MaxHp { get; }

        /// <summary>Hamleler; seçim bu sırayla birikimli ağırlıktan yapılır.</summary>
        public IReadOnlyList<BossMove> Moves { get; }
    }

    /// <summary>
    /// Boss savaşının bütün denge değerleri. Hepsi yer tutucudur (denge değeri, F1-12'de ayarlanacak). Kanondan
    /// gelen tek değer yaralılığın %20'sidir; o F1-06'daki <c>ExpeditionBalance.InjuredMultiplier</c>'dan gelir.
    /// </summary>
    public static class BattleBalance
    {
        /// <summary>Kahramanın canı = dayanıklılık × bu değer (yuvarlanır).</summary>
        public const int HpPerToughness = 10;

        /// <summary>Hasar formülündeki zırh sabiti: hasar × K / (K + dayanıklılık).</summary>
        public static readonly Fixed ArmorConstant = Fixed.FromInt(20);

        /// <summary>Her vuruşun sapması: [90, 110] yüzde, tamsayı.</summary>
        public const int VarianceMinPercent = 90;

        public const int VarianceMaxPercent = 110;

        /// <summary>Kritik vuruş şansı (binde) ve çarpanı.</summary>
        public const int CritChancePermille = 100;

        public static readonly Fixed CritMultiplier = Fixed.FromPercent(150);

        /// <summary>Savunan (Defend ya da Siper) kahramana gelen hasar çarpanı.</summary>
        public static readonly Fixed DefendMultiplier = Fixed.FromPercent(50);

        /// <summary>Tuzaktaki boss'un bir sonraki vuruş hamlesinin hasar çarpanı.</summary>
        public static readonly Fixed TrapMultiplier = Fixed.FromPercent(50);

        /// <summary>Saldırı ve Nişan'ın hasar çarpanları.</summary>
        public static readonly Fixed AttackPower = Fixed.One;

        public static readonly Fixed AimedShotPower = Fixed.FromInt(2);

        /// <summary>Şifa = Kam'ın hasarı × bu değer (yuvarlanır), en fazla eksik can kadar.</summary>
        public static readonly Fixed HealPower = Fixed.FromInt(3);

        /// <summary>Beceri kullanıldıktan sonra kaç kendi sırası bekler (3: her üçüncü sırada bir).</summary>
        public const int SkillCooldownTurns = 3;

        /// <summary>Tur sınırı: bu tur bittiğinde boss ayaktaysa savaş yenilgiyle biter.</summary>
        public const int TurnLimit = 30;

        /// <summary>Zafer koru: kat sırası × bu değer, sonra kor çarpanı (yer tutucu, F2-06).</summary>
        public const long VictoryEmbersPerLayer = 100;

        /// <summary>Zafer ganimeti: katın eşya üreticisinden bu kadar eşya (yer tutucu, F2-06).</summary>
        public const int VictoryLootItems = 1;

        /// <summary>Kat 1'in boss'u (boss_0001, Goldblack). İçerik notu: koru çalar, çaldıkça büyür.</summary>
        public static readonly BossId GoldblackId = new BossId("boss_0001");

        /// <summary>
        /// İçerikteki boss'un savaş tanımı. Şimdilik yalnızca Goldblack (boss_0001) var; diğer boss'lar kat
        /// görevlerinde (F3-08 sonrası) eklenecek. Ad içerikten gelir.
        /// </summary>
        public static BossDefinition For(Boss boss)
        {
            if (boss == null)
            {
                throw new ArgumentNullException(nameof(boss));
            }

            if (boss.Id != GoldblackId)
            {
                throw new NotSupportedException($"{boss.Id.Value} için savaş tanımı henüz yok; yalnızca {GoldblackId.Value}.");
            }

            return Goldblack(boss.Name);
        }

        /// <summary>
        /// Boss savaşının zorluk değiştiricisi (<see cref="BattleState.Create"/>). Kanon: Kat 3'te kurbanı reddeden için
        /// "boss savaşı kurbansız ve daha zor oynanır". Girdi burada durur, değeri Kat 3 görevi verecek; şimdilik 1.0.
        /// </summary>
        /// <param name="layerOrder">Savaşılan katın sırası (1-9).</param>
        /// <param name="floor3Refused">Kat 3'te kurban reddedildi.</param>
        public static Fixed Difficulty(int layerOrder, bool floor3Refused)
        {
            if (layerOrder < 1 || layerOrder > 9)
            {
                throw new ArgumentOutOfRangeException(nameof(layerOrder), "Kat sırası 1-9 olmalı.");
            }

            return Fixed.One;
        }

        /// <summary>Bu boss'un savaş tanımı var mı (<see cref="For"/> ancak o zaman çalışır).</summary>
        public static bool HasDefinition(Boss boss) => (boss ?? throw new ArgumentNullException(nameof(boss))).Id == GoldblackId;

        /// <summary>Goldblack: tek hedefe pençe, herkese eriyik dalga, kendini büyüten kor açlığı.</summary>
        public static BossDefinition Goldblack(string name) =>
            new BossDefinition(GoldblackId, name, Fixed.FromInt(16), Fixed.FromInt(15), Fixed.FromInt(7), 450, new[]
            {
                new BossMove("golden_claw", "Golden Claw", BossMoveKind.Strike, 50, Fixed.FromPercent(120)),
                new BossMove("molten_wave", "Molten Wave", BossMoveKind.Wave, 30, Fixed.FromPercent(60)),
                new BossMove("ember_hunger", "Ember Hunger", BossMoveKind.Empower, 20, Fixed.FromPercent(15)),
            });
    }
}
