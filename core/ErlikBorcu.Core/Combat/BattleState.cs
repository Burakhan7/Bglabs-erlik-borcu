using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Stats;

namespace ErlikBorcu.Core.Combat
{
    /// <summary>Kahramanın sırasında seçebileceği eylem. Sayısal değerler kayıtlarda kullanılmaz; adlar kullanılır.</summary>
    public enum BattleAction
    {
        /// <summary>Boss'a saldır.</summary>
        Attack = 0,

        /// <summary>Kendi bir sonraki sırasına kadar gelen hasarı yarıya indir.</summary>
        Defend = 1,

        /// <summary>
        /// Sınıf becerisi: Alp Siper (savunur ve boss'un tek hedefli vuruşlarını üstüne çeker), Avcı Nişan (iki kat
        /// saldırı), Kam Şifa (ayaktaki bir kahramanı iyileştirir), Kurt Tuzak (boss'un sonraki vuruşu yarım).
        /// </summary>
        Skill = 2,
    }

    public enum BattleTargetKind
    {
        None = 0,
        Boss = 1,
        Hero = 2,
    }

    /// <summary>Eylemin hedefi: yok, boss ya da bir kahraman.</summary>
    public readonly struct BattleTarget : IEquatable<BattleTarget>
    {
        private BattleTarget(BattleTargetKind kind, HeroId hero)
        {
            Kind = kind;
            Hero = hero;
        }

        public static BattleTarget None => default;

        public static BattleTarget Boss => new BattleTarget(BattleTargetKind.Boss, default);

        public static BattleTarget OnHero(HeroId hero) => new BattleTarget(BattleTargetKind.Hero, hero);

        public BattleTargetKind Kind { get; }

        /// <summary>Yalnızca <see cref="BattleTargetKind.Hero"/> için anlamlı.</summary>
        public HeroId Hero { get; }

        public bool Equals(BattleTarget other) => Kind == other.Kind && (Kind != BattleTargetKind.Hero || Hero == other.Hero);

        public override bool Equals(object? obj) => obj is BattleTarget other && Equals(other);

        public override int GetHashCode() => Kind == BattleTargetKind.Hero ? Hero.GetHashCode() : (int)Kind;

        /// <summary>Kayıt biçimi: <c>-</c>, <c>boss</c> ya da kahraman kimliği.</summary>
        public override string ToString() => Kind switch
        {
            BattleTargetKind.Boss => "boss",
            BattleTargetKind.Hero => Hero.Value,
            _ => "-",
        };
    }

    /// <summary>
    /// Bir sıranın girdisi: hangi kahraman, hangi eylem, hangi hedef. Tiplidir ve metne serileştirilir
    /// (<see cref="BattleLog"/>); F2-06 ağdan bu biçimde gönderir.
    /// </summary>
    public readonly struct TurnInput : IEquatable<TurnInput>
    {
        public TurnInput(HeroId actor, BattleAction action, BattleTarget target)
        {
            Actor = actor;
            Action = action;
            Target = target;
        }

        public static TurnInput Attack(HeroId actor) => new TurnInput(actor, BattleAction.Attack, BattleTarget.Boss);

        public static TurnInput Defend(HeroId actor) => new TurnInput(actor, BattleAction.Defend, BattleTarget.None);

        public HeroId Actor { get; }

        public BattleAction Action { get; }

        public BattleTarget Target { get; }

        public bool Equals(TurnInput other) => Actor == other.Actor && Action == other.Action && Target.Equals(other.Target);

        public override bool Equals(object? obj) => obj is TurnInput other && Equals(other);

        public override int GetHashCode() => (Actor.GetHashCode() * 31 + (int)Action) * 31 + Target.GetHashCode();

        /// <summary>Kayıt satırı: <c>hero_0001 Attack boss</c>.</summary>
        public override string ToString() => $"{Actor.Value} {Action} {Target}";
    }

    /// <summary>Savaştaki bir kahraman. Statlar savaş başında bir kez, F1-02 sırasıyla hesaplanır (yaralı %20 zayıf).</summary>
    public sealed class CombatHero
    {
        internal CombatHero(ExpeditionMember member, Fixed damage, Fixed toughness, Fixed speed, long maxHp, long hp,
            bool defending, bool guarding, int cooldown)
        {
            Member = member;
            Damage = damage;
            Toughness = toughness;
            Speed = speed;
            MaxHp = maxHp;
            Hp = hp;
            Defending = defending;
            Guarding = guarding;
            Cooldown = cooldown;
        }

        internal static CombatHero From(ExpeditionMember member)
        {
            var toughness = member.StatValue(StatType.Toughness);
            var maxHp = Math.Max(1, (toughness * BattleBalance.HpPerToughness).RoundToLong());
            return new CombatHero(member, member.StatValue(StatType.Damage), toughness, member.StatValue(StatType.Speed), maxHp, maxHp,
                false, false, 0);
        }

        public ExpeditionMember Member { get; }

        public HeroId Id => Member.Hero;

        public HeroClass Class => Member.Class;

        public Fixed Damage { get; }

        public Fixed Toughness { get; }

        public Fixed Speed { get; }

        public long MaxHp { get; }

        public long Hp { get; }

        /// <summary>Canı 0: yere serildi. Boss savaşında kimse ölmez; yere serilen savaşın sonuna kadar eylem yapamaz.</summary>
        public bool IsDown => Hp == 0;

        public bool Defending { get; }

        /// <summary>Alp'in Siper'i: boss'un tek hedefli vuruşları ona gider.</summary>
        public bool Guarding { get; }

        /// <summary>Becerinin hazır olmasına kalan kendi sırası; 0 ise hazır.</summary>
        public int Cooldown { get; }

        public bool SkillReady => Cooldown == 0;

        internal CombatHero With(long? hp = null, bool? defending = null, bool? guarding = null, int? cooldown = null) =>
            new CombatHero(Member, Damage, Toughness, Speed, MaxHp, hp ?? Hp, defending ?? Defending, guarding ?? Guarding, cooldown ?? Cooldown);
    }

    /// <summary>Savaştaki boss.</summary>
    public sealed class CombatBoss
    {
        internal CombatBoss(BossDefinition definition, Fixed difficulty, long maxHp, long hp, int stacks, bool trapped)
        {
            Definition = definition;
            Difficulty = difficulty;
            MaxHp = maxHp;
            Hp = hp;
            Stacks = stacks;
            Trapped = trapped;
        }

        internal static CombatBoss From(BossDefinition definition, Fixed difficulty)
        {
            var maxHp = Math.Max(1, (Fixed.FromInt(definition.MaxHp) * difficulty).RoundToLong());
            return new CombatBoss(definition, difficulty, maxHp, maxHp, 0, false);
        }

        public BossDefinition Definition { get; }

        /// <summary>Zorluk değiştiricisi (Kat 3'ü reddeden için "kurbansız ve daha zor"); şimdilik 1.0.</summary>
        public Fixed Difficulty { get; }

        public long MaxHp { get; }

        public long Hp { get; }

        /// <summary>Empower yığını.</summary>
        public int Stacks { get; }

        /// <summary>Kurt'un tuzağı: bir sonraki vuruş hamlesi yarım hasar verir.</summary>
        public bool Trapped { get; }

        public bool IsDown => Hp == 0;

        /// <summary>Hasar: taban + yığın başına yüzde (toplanıp bir kez), sonra zorluk çarpanı (F1-02 sırası).</summary>
        public Fixed Damage
        {
            get
            {
                var modifiers = new List<StatModifier> { StatModifier.Multiplier(StatType.Damage, Difficulty) };
                foreach (var move in Definition.Moves)
                {
                    if (move.Kind == BossMoveKind.Empower)
                    {
                        for (var i = 0; i < Stacks; i++)
                        {
                            modifiers.Add(StatModifier.Percent(StatType.Damage, move.Power));
                        }

                        break;
                    }
                }

                return StatCalculator.Compute(StatType.Damage, Definition.Damage, modifiers);
            }
        }

        public Fixed Toughness => StatCalculator.Compute(StatType.Toughness, Definition.Toughness,
            new[] { StatModifier.Multiplier(StatType.Toughness, Difficulty) });

        public Fixed Speed => Definition.Speed;

        internal CombatBoss With(long? hp = null, int? stacks = null, bool? trapped = null) =>
            new CombatBoss(Definition, Difficulty, MaxHp, hp ?? Hp, stacks ?? Stacks, trapped ?? Trapped);
    }

    public enum BattleOutcome
    {
        Ongoing = 0,
        Victory = 1,
        Defeat = 2,
    }

    /// <summary>
    /// Savaşın değişmez durumu: takım, boss, tur sayacı ve sıra. Tur başında ayaktaki herkes hıza göre sıralanır
    /// (büyük önce; eşitlikte kahraman boss'tan önce, kahramanlar kimliğe göre). Sıra bir kahramandaysa girdi beklenir;
    /// boss'un sıraları kuralla çözülür.
    /// </summary>
    public sealed class BattleState
    {
        /// <summary>Boss sırası için <see cref="Order"/>'daki değer.</summary>
        public const int BossSlot = -1;

        internal BattleState(IReadOnlyList<CombatHero> heroes, CombatBoss boss, int round, IReadOnlyList<int> order, int turnIndex,
            BattleOutcome outcome)
        {
            Heroes = heroes;
            Boss = boss;
            Round = round;
            Order = order;
            TurnIndex = turnIndex;
            Outcome = outcome;
        }

        /// <summary>Takım, savaşa giriş sırasıyla.</summary>
        public IReadOnlyList<CombatHero> Heroes { get; }

        public CombatBoss Boss { get; }

        /// <summary>Tur sayacı; savaş başlamadan 0.</summary>
        public int Round { get; }

        /// <summary>Bu turun sırası: <see cref="Heroes"/> indeksleri, boss için <see cref="BossSlot"/>.</summary>
        public IReadOnlyList<int> Order { get; }

        public int TurnIndex { get; }

        public BattleOutcome Outcome { get; }

        public bool IsStarted => Round > 0;

        public bool IsOver => Outcome != BattleOutcome.Ongoing;

        /// <summary>Yol Tütsüsü boss savaşında kapalıdır (F1-07'deki tek kural).</summary>
        public IncenseClosedReason IncenseClosedReason => RoadIncense.ClosedReasonFor(ExpeditionKind.BossBattle);

        /// <summary>Sırası gelen kahraman; savaş başlamadıysa ya da bittiyse null.</summary>
        public CombatHero? CurrentHero =>
            IsStarted && !IsOver && Order[TurnIndex] != BossSlot ? Heroes[Order[TurnIndex]] : null;

        public CombatHero? Find(HeroId id)
        {
            foreach (var hero in Heroes)
            {
                if (hero.Id == id)
                {
                    return hero;
                }
            }

            return null;
        }

        /// <summary>
        /// Savaşın başlangıç durumu (henüz başlamamış; <see cref="BattleRules.Begin"/> ilk sırayı kurar).
        /// </summary>
        /// <param name="difficulty">
        /// Zorluk değiştiricisi: boss'un canı, hasarı ve dayanıklılığı bununla çarpılır. Kat 3'ü reddeden oyuncu için
        /// "kurbansız ve daha zor"; şimdilik 1.0, değeri Kat 3 görevi verecek.
        /// </param>
        public static BattleState Create(BossDefinition boss, IEnumerable<ExpeditionMember> team, Fixed difficulty)
        {
            if (boss == null)
            {
                throw new ArgumentNullException(nameof(boss));
            }

            if (difficulty <= Fixed.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(difficulty), "Zorluk değiştiricisi pozitif olmalı.");
            }

            var heroes = new List<CombatHero>();
            var seen = new HashSet<HeroId>();
            foreach (var member in team ?? throw new ArgumentNullException(nameof(team)))
            {
                if (member == null)
                {
                    throw new ArgumentException("Boş takım üyesi.", nameof(team));
                }

                if (!seen.Add(member.Hero))
                {
                    throw new ArgumentException($"Kahraman takımda iki kez: {member.Hero.Value}.", nameof(team));
                }

                heroes.Add(CombatHero.From(member));
            }

            if (heroes.Count == 0)
            {
                throw new ArgumentException("Takım boş olamaz.", nameof(team));
            }

            return new BattleState(heroes.AsReadOnly(), CombatBoss.From(boss, difficulty), 0, Array.AsReadOnly(Array.Empty<int>()), 0,
                BattleOutcome.Ongoing);
        }

        internal BattleState With(IReadOnlyList<CombatHero>? heroes = null, CombatBoss? boss = null, int? round = null,
            IReadOnlyList<int>? order = null, int? turnIndex = null, BattleOutcome? outcome = null) =>
            new BattleState(heroes ?? Heroes, boss ?? Boss, round ?? Round, order ?? Order, turnIndex ?? TurnIndex, outcome ?? Outcome);
    }
}
