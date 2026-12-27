using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Stats;
using ErlikBorcu.Core.Trust;

namespace ErlikBorcu.Core.Expeditions
{
    /// <summary>
    /// Seferdeki bir kahraman: kimliği, sınıfı, kuşamı (yuva başına en fazla bir eşya), yaralı mı ve güveni. Yaralı
    /// kahraman bu seferde %20 zayıf savaşır (her stata Multiplier 0.8) ve sefer sonunda iyileşir; yenilirse yeniden
    /// yaralanır. Güven her stata kendi çarpanını ekler (F1-10; güven 0'da çarpan yok).
    /// </summary>
    public sealed class ExpeditionMember
    {
        private static readonly StatType[] AllStats = { StatType.Damage, StatType.Toughness, StatType.Speed };

        public ExpeditionMember(HeroId hero, HeroClass heroClass, IEnumerable<ItemInstance> equipment, bool isInjured)
            : this(hero, heroClass, equipment, isInjured, HeroTrust.None)
        {
        }

        public ExpeditionMember(HeroId hero, HeroClass heroClass, IEnumerable<ItemInstance> equipment, bool isInjured, HeroTrust trust)
        {
            if (equipment == null)
            {
                throw new ArgumentNullException(nameof(equipment));
            }

            var items = new List<ItemInstance>();
            var slots = new HashSet<ItemSlot>();
            foreach (var item in equipment)
            {
                if (item == null)
                {
                    throw new ArgumentException("Kuşamda boş eşya var.", nameof(equipment));
                }

                if (!slots.Add(item.Slot))
                {
                    throw new ArgumentException($"{hero}: {item.Slot} yuvasında birden fazla eşya var.", nameof(equipment));
                }

                items.Add(item);
            }

            Hero = hero;
            Class = heroClass;
            Equipment = items.AsReadOnly();
            IsInjured = isInjured;
            Trust = trust;
        }

        public HeroId Hero { get; }

        public HeroClass Class { get; }

        public IReadOnlyList<ItemInstance> Equipment { get; }

        public bool IsInjured { get; }

        /// <summary>Kahramanın güveni (0-5).</summary>
        public HeroTrust Trust { get; }

        /// <summary>
        /// Bu seferdeki stat değiştiricileri: kuşamın affix'leri, yaralıysa her stata 0.8 çarpan, güven 0'dan büyükse
        /// her stata güven çarpanı. Çarpanlar F1-02 kuralıyla küçükten büyüğe uygulanır.
        /// </summary>
        public IReadOnlyList<StatModifier> Modifiers()
        {
            var modifiers = new List<StatModifier>();
            foreach (var item in Equipment)
            {
                modifiers.AddRange(item.ToModifiers());
            }

            if (IsInjured)
            {
                foreach (var stat in AllStats)
                {
                    modifiers.Add(StatModifier.Multiplier(stat, ExpeditionBalance.InjuredMultiplier));
                }
            }

            if (Trust.Value > 0)
            {
                foreach (var stat in AllStats)
                {
                    modifiers.Add(StatModifier.Multiplier(stat, Trust.StatMultiplier));
                }
            }

            return modifiers.AsReadOnly();
        }

        public Fixed StatValue(StatType stat) => StatCalculator.Compute(stat, ExpeditionBalance.BaseStat(Class, stat), Modifiers());

        /// <summary>Kahramanın gücü: üç statın toplamı (yer tutucu formül, F1-12).</summary>
        public Fixed Power()
        {
            var power = Fixed.Zero;
            foreach (var stat in AllStats)
            {
                power += StatValue(stat);
            }

            return power;
        }

        /// <summary>Seferden dönüş: kuşamındaki izsiz eşyalara kahramanın izi yazılır (izli eşya değişmez); yenildiyse yaralı, değilse iyileşmiş.</summary>
        internal ExpeditionMember Returned(bool defeated)
        {
            var items = new List<ItemInstance>(Equipment.Count);
            foreach (var item in Equipment)
            {
                items.Add(item.WithHeroTrace(Hero));
            }

            return new ExpeditionMember(Hero, Class, items, defeated, Trust);
        }
    }

    /// <summary>
    /// Sıradan seferin değişmez planı (sunucunun sakladığı anlık görüntü): içerik, kat, takım, süre, başlangıç
    /// derinliği, sefer seed'i ve kor çarpanı. Takım gücü ve yenilgi dakikası burada bir kez hesaplanır.
    /// </summary>
    public sealed class ExpeditionPlan
    {
        private readonly ItemGenerator _generator;

        /// <param name="emberMultiplier">
        /// Kor çarpanı (Örs ısısı, Kat 3 reddi cezası gibi kuralların bileşimi). Şimdilik 1.0; kuralları sonraki
        /// görevler hesaplar. Dakika başı kor, bu çarpanla çarpılıp en yakın tamsayıya yuvarlanır.
        /// </param>
        public ExpeditionPlan(ContentPack pack, Layer layer, IEnumerable<ExpeditionMember> team, int durationMinutes,
            Depth startDepth, SeferSeed seed, Fixed emberMultiplier)
            : this(pack, layer, team, durationMinutes, startDepth, seed.Value, emberMultiplier, 1)
        {
            Seed = seed;
        }

        /// <summary>
        /// Ortak kurucu. <paramref name="minuteRoot"/> dakika yapraklarının kökü: dakika RNG'si
        /// H(minuteRoot, MINUTE, dakika). Sıradan seferde sefer_seed, derin seferde deep_seed (F1-08); iki dal da
        /// aynı formülü kullanır. <paramref name="lootFactor"/> loot şansını ve koru çarpar (derin seferde 3).
        /// </summary>
        internal ExpeditionPlan(ContentPack pack, Layer layer, IEnumerable<ExpeditionMember> team, int durationMinutes,
            Depth startDepth, ulong minuteRoot, Fixed emberMultiplier, int lootFactor)
        {
            Pack = pack ?? throw new ArgumentNullException(nameof(pack));
            if (layer == null)
            {
                throw new ArgumentNullException(nameof(layer));
            }

            if (!pack.TryGetLayer(layer.Id, out var own) || !ReferenceEquals(own, layer))
            {
                throw new ArgumentException($"{layer.Id} bu içerik paketinin katı değil.", nameof(layer));
            }

            if (team == null)
            {
                throw new ArgumentNullException(nameof(team));
            }

            var members = new List<ExpeditionMember>();
            var heroes = new HashSet<HeroId>();
            var items = new HashSet<ItemInstanceId>();
            foreach (var member in team)
            {
                if (member == null)
                {
                    throw new ArgumentException("Takımda boş üye var.", nameof(team));
                }

                if (!heroes.Add(member.Hero))
                {
                    throw new ArgumentException($"{member.Hero} takımda iki kez var.", nameof(team));
                }

                foreach (var item in member.Equipment)
                {
                    if (!items.Add(item.Id))
                    {
                        throw new ArgumentException($"{item.Id} iki kahramanda birden kuşanılmış.", nameof(team));
                    }
                }

                members.Add(member);
            }

            if (members.Count == 0)
            {
                throw new ArgumentException("Takım boş olamaz.", nameof(team));
            }

            if (durationMinutes <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(durationMinutes), "Sefer süresi pozitif olmalı.");
            }

            if (emberMultiplier < Fixed.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(emberMultiplier), "Kor çarpanı negatif olamaz.");
            }

            Layer = layer;
            Team = members.AsReadOnly();
            DurationMinutes = durationMinutes;
            StartDepth = startDepth;
            MinuteRoot = minuteRoot;
            LootFactor = lootFactor;
            EmberMultiplier = emberMultiplier;
            _generator = new ItemGenerator(pack);

            var power = Fixed.Zero;
            foreach (var member in members)
            {
                power += member.Power();
            }

            TeamPower = power;
            Difficulty = ExpeditionBalance.Difficulty(layer.Order);

            if (TeamPower < Difficulty)
            {
                // Aşağı yuvarlama (tamsayı bölme): ⌊10 × güç / zorluk⌋, en az 1, en fazla süre.
                var floor = checked(ExpeditionBalance.DefeatGraceMinutes * Math.Max(0, TeamPower.Raw)) / Difficulty.Raw;
                MinutesUntilDefeat = (int)Math.Min(DurationMinutes, Math.Max(1, floor));
            }
        }

        public ContentPack Pack { get; }

        public Layer Layer { get; }

        public IReadOnlyList<ExpeditionMember> Team { get; }

        public int DurationMinutes { get; }

        public Depth StartDepth { get; }

        /// <summary>Sıradan seferin seed'i; derin seferde null (dakika yaprakları deep_seed'den gelir, F1-08).</summary>
        public SeferSeed? Seed { get; }

        /// <summary>Dakika yapraklarının kökü (sefer_seed ya da deep_seed değeri).</summary>
        internal ulong MinuteRoot { get; }

        /// <summary>Loot şansı ve kor çarpanı: sıradan seferde 1, derin seferde 3.</summary>
        public int LootFactor { get; }

        public Fixed EmberMultiplier { get; }

        /// <summary>Sefer başındaki takım gücü (üyelerin güçlerinin toplamı); sefer boyunca değişmez.</summary>
        public Fixed TeamPower { get; }

        public Fixed Difficulty { get; }

        /// <summary>Güç zorluğun altındaysa yenilgiden önce savaşılan dakika sayısı; değilse null (yenilgi yok).</summary>
        public int? MinutesUntilDefeat { get; }

        /// <summary>Seferin gerçekten sürdüğü dakika: yenilgide yenilgi dakikası, yoksa tam süre.</summary>
        public int EffectiveMinutes => MinutesUntilDefeat ?? DurationMinutes;

        public bool EndsInDefeat => MinutesUntilDefeat.HasValue;

        /// <summary>Başlangıç durumu: hiçbir dakika işlenmemiş.</summary>
        public ExpeditionState Start() => ExpeditionState.Initial(this);

        /// <summary>Bütün seferi tek seferde hesaplar.</summary>
        public ExpeditionState Run() => Start().Advance(DurationMinutes);

        /// <summary>
        /// Tek bir dakikanın sonucu (0'dan sayılır). Yalnızca o dakikanın yaprağını kullanır:
        /// <c>Seed.Minute(dakika).CreateRandom()</c> (derin seferde <c>DeepSeed.Minute(dakika)</c>). Çekiş sırası (tools/reference/expedition_ref.py ile aynı):
        /// <list type="number">
        /// <item>öldürme: beklenen = 4 × min(güç, 3 × zorluk) / zorluk (Fixed, yuvarlanmış); tam kısım +
        /// Chance(kesir, 10⁶)</item>
        /// <item>her öldürme için: Chance(25, 1000); tutarsa aynı RNG ile ItemGenerator.Generate(kat, rng)</item>
        /// </list>
        /// Kor ve derinlik artışı RNG kullanmaz.
        /// </summary>
        public MinuteOutcome SimulateMinute(int minute)
        {
            if (minute < 0 || minute >= EffectiveMinutes)
            {
                throw new ArgumentOutOfRangeException(nameof(minute), $"Dakika 0 ile {EffectiveMinutes - 1} arasında olmalı.");
            }

            var rng = new XorShift128Plus(SeedHash.H(MinuteRoot, SeedTag.Minute, (ulong)minute));

            var cap = Difficulty * ExpeditionBalance.KillPowerRatioCap;
            var effective = TeamPower < cap ? TeamPower : cap;
            if (effective < Fixed.Zero)
            {
                effective = Fixed.Zero;
            }

            var expected = effective * ExpeditionBalance.KillsPerMinuteAtParity / Difficulty;
            var whole = expected.Raw / Fixed.Scale;
            var fraction = (int)(expected.Raw % Fixed.Scale);
            var kills = whole + (rng.Chance(fraction, (int)Fixed.Scale) ? 1 : 0);

            var loot = new List<ItemInstance>();
            for (var i = 0; i < kills; i++)
            {
                if (rng.Chance(ExpeditionBalance.LootChancePerKillPermille * LootFactor, 1000))
                {
                    loot.Add(_generator.Generate(Layer, rng));
                }
            }

            var embers = (Fixed.FromInt(checked(kills * ExpeditionBalance.EmbersPerKill(Layer.Order) * LootFactor)) * EmberMultiplier).RoundToLong();
            return new MinuteOutcome(minute, kills, loot.AsReadOnly(), embers, ExpeditionBalance.DepthPerMinute(Layer.Order));
        }
    }

    /// <summary>Bir dakikanın sonucu.</summary>
    public sealed class MinuteOutcome
    {
        internal MinuteOutcome(int minute, long kills, IReadOnlyList<ItemInstance> loot, long embers, int depthGain)
        {
            Minute = minute;
            Kills = kills;
            Loot = loot;
            Embers = embers;
            DepthGain = depthGain;
        }

        public int Minute { get; }

        /// <summary>Öldürülen kormos sayısı.</summary>
        public long Kills { get; }

        /// <summary>Düşen eşyalar, düşüş sırasıyla.</summary>
        public IReadOnlyList<ItemInstance> Loot { get; }

        public long Embers { get; }

        /// <summary>Derinlik artışı (onbinde bir); %100'de durdurmak duruma aittir.</summary>
        public int DepthGain { get; }
    }

    /// <summary>
    /// Seferin değişmez durumu. <see cref="Advance"/> sonraki dakikaları işler; dakika dakika ilerletmek ile
    /// tek seferde N dakika hesaplamak aynı durumu verir (F2-03 /sync).
    /// </summary>
    public sealed class ExpeditionState
    {
        private ExpeditionState(ExpeditionPlan plan, int minutesElapsed, long kills, IReadOnlyList<ItemInstance> loot, long embers, Depth depth)
        {
            Plan = plan;
            MinutesElapsed = minutesElapsed;
            Kills = kills;
            Loot = loot;
            Embers = embers;
            Depth = depth;
        }

        public ExpeditionPlan Plan { get; }

        /// <summary>İşlenmiş dakika sayısı (en fazla <see cref="ExpeditionPlan.EffectiveMinutes"/>).</summary>
        public int MinutesElapsed { get; }

        public long Kills { get; }

        /// <summary>Şimdiye kadar düşen eşyalar, düşüş sırasıyla.</summary>
        public IReadOnlyList<ItemInstance> Loot { get; }

        public long Embers { get; }

        public Depth Depth { get; }

        /// <summary>Derinlik %100: boss kapısı açık (savaş F1-09'da).</summary>
        public bool BossGateOpen => Depth.IsFull;

        /// <summary>Sefer bitti mi: süre doldu ya da takım yenildi.</summary>
        public bool IsFinished => MinutesElapsed >= Plan.EffectiveMinutes;

        /// <summary>Sefer yenilgiyle bitti mi (yalnızca bitince true).</summary>
        public bool IsDefeated => IsFinished && Plan.EndsInDefeat;

        internal static ExpeditionState Initial(ExpeditionPlan plan) =>
            new ExpeditionState(plan, 0, 0, Array.AsReadOnly(Array.Empty<ItemInstance>()), 0, plan.StartDepth);

        /// <summary>En fazla <paramref name="minutes"/> dakika işler; sefer biterse durur.</summary>
        public ExpeditionState Advance(int minutes)
        {
            if (minutes < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(minutes));
            }

            var end = (int)Math.Min((long)MinutesElapsed + minutes, Plan.EffectiveMinutes);
            if (end == MinutesElapsed)
            {
                return this;
            }

            var kills = Kills;
            var embers = Embers;
            var depth = Depth;
            var loot = new List<ItemInstance>(Loot);
            for (var m = MinutesElapsed; m < end; m++)
            {
                var outcome = Plan.SimulateMinute(m);
                kills = checked(kills + outcome.Kills);
                embers = checked(embers + outcome.Embers);
                depth = depth.Advance(outcome.DepthGain);
                loot.AddRange(outcome.Loot);
            }

            return new ExpeditionState(Plan, end, kills, loot.AsReadOnly(), embers, depth);
        }

        /// <summary>
        /// Dönen takım (yalnızca sefer bitince): kuşamdaki izsiz eşyalara kahraman izi yazılır, izli eşyanın izi
        /// ezilmez (kanon: her eşya tek bir iz taşır); yenilgide herkes yaralı döner,
        /// değilse yaralılar iyileşir. Sıradan seferde kimse ölmez: takımın bütün üyeleri döner.
        /// </summary>
        public IReadOnlyList<ExpeditionMember> ReturningTeam()
        {
            if (!IsFinished)
            {
                throw new InvalidOperationException("Sefer henüz bitmedi.");
            }

            var team = new List<ExpeditionMember>(Plan.Team.Count);
            foreach (var member in Plan.Team)
            {
                team.Add(member.Returned(IsDefeated));
            }

            return team.AsReadOnly();
        }
    }
}
