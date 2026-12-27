using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Combat
{
    public enum BattleEventKind
    {
        /// <summary>Yeni tur başladı.</summary>
        RoundStarted = 0,

        /// <summary>Bir eylem ya da boss hamlesi yapıldı; ad <see cref="BattleEvent.Detail"/>'de.</summary>
        Action = 1,

        /// <summary>Hasar; kritikse <see cref="BattleEvent.Critical"/>.</summary>
        Hit = 2,

        /// <summary>İyileştirme (gerçekten dolan can).</summary>
        Healed = 3,

        /// <summary>Boss güçlendi; miktar yeni yığın sayısı.</summary>
        Empowered = 4,

        /// <summary>Kahraman yere serildi (ölmez).</summary>
        Downed = 5,

        /// <summary>Savaş bitti; sonuç ve sebep <see cref="BattleEvent.Detail"/>'de.</summary>
        Ended = 6,
    }

    /// <summary>Savaş olayı. Satır biçimi sonuç hash'ine girer; Python referansıyla aynıdır.</summary>
    public sealed class BattleEvent
    {
        internal BattleEvent(int round, BattleEventKind kind, string actor, string target, string detail, long amount, bool critical)
        {
            Round = round;
            Kind = kind;
            Actor = actor;
            Target = target;
            Detail = detail;
            Amount = amount;
            Critical = critical;
        }

        public int Round { get; }

        public BattleEventKind Kind { get; }

        /// <summary>Kahraman kimliği, <c>boss</c> ya da <c>-</c>.</summary>
        public string Actor { get; }

        public string Target { get; }

        public string Detail { get; }

        public long Amount { get; }

        public bool Critical { get; }

        public override string ToString() => $"{Round}|{Kind}|{Actor}|{Target}|{Detail}|{Amount}|{(Critical ? 1 : 0)}";
    }

    /// <summary>Geçersiz girdinin sebebi.</summary>
    public enum BattleInputError
    {
        None = 0,

        /// <summary>Savaş bitti ya da henüz başlamadı.</summary>
        BattleNotRunning = 1,

        /// <summary>Kahraman bu savaşta değil.</summary>
        UnknownHero = 2,

        /// <summary>Kahraman yere serilmiş; eylem yapamaz.</summary>
        HeroDown = 3,

        /// <summary>Sıra bu kahramanda değil.</summary>
        NotYourTurn = 4,

        /// <summary>Eylem tanımsız.</summary>
        InvalidAction = 5,

        /// <summary>Hedef bu eyleme uymuyor (ör. saldırının hedefi boss değil, Şifa'nın hedefi yerde).</summary>
        InvalidTarget = 6,

        /// <summary>Beceri henüz hazır değil.</summary>
        SkillOnCooldown = 7,

        /// <summary>Kayıt savaş bitmeden sona erdi.</summary>
        IncompleteLog = 8,

        /// <summary>Kayıt satırı okunamadı.</summary>
        MalformedInput = 9,
    }

    /// <summary>Kurala uymayan girdi. Durum değişmez.</summary>
    public sealed class BattleInputException : Exception
    {
        public BattleInputException(BattleInputError error, string message)
            : base(message)
        {
            Error = error;
        }

        public BattleInputError Error { get; }
    }

    /// <summary>Bir adımın sonucu: yeni durum ve bu adımın olayları.</summary>
    public sealed class TurnResult
    {
        internal TurnResult(BattleState state, IReadOnlyList<BattleEvent> events)
        {
            State = state;
            Events = events;
        }

        public BattleState State { get; }

        public IReadOnlyList<BattleEvent> Events { get; }
    }

    /// <summary>
    /// Boss savaşının kuralları. PC'de elle, mobilde otomatik oynanan savaş aynı iki fonksiyondan geçer:
    /// <see cref="Begin"/> ve <see cref="Resolve"/>. Durum değişmezdir; bütün rastgelelik boss_seed'den kurulan tek
    /// akıştan gelir (<see cref="BossSeed.CreateRandom"/>) ve çekiş sırası sabittir:
    /// <list type="bullet">
    /// <item>her vuruş: önce sapma <c>NextInt(90, 111)</c>, sonra kritik <c>Chance(100, 1000)</c>;</item>
    /// <item>boss hamlesi: <c>NextInt(toplam ağırlık)</c>; tek hedefli vuruşta, siperde Alp yoksa hedef
    /// <c>NextInt(ayaktakiler)</c> (kimliğe göre sıralı), sonra vuruşun çekişleri; dalgada her hedef kimlik sırasıyla.</item>
    /// </list>
    /// </summary>
    public static class BattleRules
    {
        public const string BossActor = "boss";

        /// <summary>Savaşı başlatır: 1. turun sırasını kurar, sıra bir kahramana gelene kadar boss'u oynatır.</summary>
        public static TurnResult Begin(BattleState state, XorShift128Plus rng)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            if (state.IsStarted)
            {
                throw new BattleInputException(BattleInputError.BattleNotRunning, "Savaş zaten başladı.");
            }

            var events = new List<BattleEvent>();
            var s = NewRound(state.With(round: 0), events);
            s = AdvanceToHero(s, rng, events, startAtCurrent: true);
            return new TurnResult(s, events.AsReadOnly());
        }

        /// <summary>
        /// Tek bir sırayı çözer: (durum, girdi, rng) → yeni durum + olaylar. Girdi sırası gelen kahramana aittir;
        /// sonra sıra bir kahramana gelene ya da savaş bitene kadar boss oynar. Geçersiz girdi
        /// <see cref="BattleInputException"/> fırlatır; o durumda rng'den çekiş yapılmamıştır.
        /// </summary>
        public static TurnResult Resolve(BattleState state, TurnInput input, XorShift128Plus rng)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            Validate(state, input);
            var events = new List<BattleEvent>();
            var s = ApplyHeroAction(state, input, rng, events);
            if (!s.IsOver)
            {
                s = AdvanceToHero(s, rng, events, startAtCurrent: false);
            }

            return new TurnResult(s, events.AsReadOnly());
        }

        /// <summary>Girdiyi çözmeden denetler; geçersizse sebebiyle fırlatır.</summary>
        public static void Validate(BattleState state, TurnInput input)
        {
            if (!state.IsStarted || state.IsOver)
            {
                throw new BattleInputException(BattleInputError.BattleNotRunning, "Savaş sürmüyor.");
            }

            var hero = state.Find(input.Actor)
                ?? throw new BattleInputException(BattleInputError.UnknownHero, $"{input.Actor.Value} bu savaşta değil.");
            if (hero.IsDown)
            {
                throw new BattleInputException(BattleInputError.HeroDown, $"{hero.Id.Value} yere serildi; eylem yapamaz.");
            }

            if (state.CurrentHero!.Id != hero.Id)
            {
                throw new BattleInputException(BattleInputError.NotYourTurn,
                    $"Sıra {state.CurrentHero.Id.Value}'da, {hero.Id.Value}'da değil.");
            }

            switch (input.Action)
            {
                case BattleAction.Attack:
                    RequireTarget(input, BattleTargetKind.Boss);
                    break;
                case BattleAction.Defend:
                    RequireTarget(input, BattleTargetKind.None);
                    break;
                case BattleAction.Skill:
                    if (!hero.SkillReady)
                    {
                        throw new BattleInputException(BattleInputError.SkillOnCooldown, $"{hero.Id.Value} becerisi {hero.Cooldown} sıra sonra hazır.");
                    }

                    switch (hero.Class)
                    {
                        case HeroClass.Hunter:
                            RequireTarget(input, BattleTargetKind.Boss);
                            break;
                        case HeroClass.Shaman:
                            RequireTarget(input, BattleTargetKind.Hero);
                            var target = state.Find(input.Target.Hero);
                            if (target == null || target.IsDown)
                            {
                                throw new BattleInputException(BattleInputError.InvalidTarget, "Şifa'nın hedefi ayakta bir takım üyesi olmalı.");
                            }

                            break;
                        default:
                            RequireTarget(input, BattleTargetKind.None);
                            break;
                    }

                    break;
                default:
                    throw new BattleInputException(BattleInputError.InvalidAction, $"Tanımsız eylem: {(int)input.Action}.");
            }
        }

        private static void RequireTarget(TurnInput input, BattleTargetKind kind)
        {
            if (input.Target.Kind != kind)
            {
                throw new BattleInputException(BattleInputError.InvalidTarget, $"{input.Action} için hedef {kind} olmalı, {input.Target.Kind} geldi.");
            }
        }

        private static BattleState ApplyHeroAction(BattleState s, TurnInput input, XorShift128Plus rng, List<BattleEvent> events)
        {
            var index = IndexOf(s, input.Actor);
            var hero = s.Heroes[index];
            var actor = hero.Id.Value;
            switch (input.Action)
            {
                case BattleAction.Attack:
                    events.Add(new BattleEvent(s.Round, BattleEventKind.Action, actor, BossActor, "attack", 0, false));
                    return HitBoss(s, hero, BattleBalance.AttackPower, rng, events);
                case BattleAction.Defend:
                    events.Add(new BattleEvent(s.Round, BattleEventKind.Action, actor, "-", "defend", 0, false));
                    return s.With(heroes: Replace(s.Heroes, index, hero.With(defending: true)));
            }

            var used = hero.With(cooldown: BattleBalance.SkillCooldownTurns);
            switch (hero.Class)
            {
                case HeroClass.Vanguard:
                    events.Add(new BattleEvent(s.Round, BattleEventKind.Action, actor, "-", "guard", 0, false));
                    return s.With(heroes: Replace(s.Heroes, index, used.With(defending: true, guarding: true)));
                case HeroClass.Hunter:
                    events.Add(new BattleEvent(s.Round, BattleEventKind.Action, actor, BossActor, "aimed_shot", 0, false));
                    return HitBoss(s.With(heroes: Replace(s.Heroes, index, used)), hero, BattleBalance.AimedShotPower, rng, events);
                case HeroClass.Shaman:
                {
                    var heroes = Replace(s.Heroes, index, used);
                    var targetIndex = IndexOf(s, input.Target.Hero);
                    var target = heroes[targetIndex];
                    var amount = Math.Min(target.MaxHp - target.Hp, (hero.Damage * BattleBalance.HealPower).RoundToLong());
                    events.Add(new BattleEvent(s.Round, BattleEventKind.Action, actor, target.Id.Value, "heal", 0, false));
                    events.Add(new BattleEvent(s.Round, BattleEventKind.Healed, actor, target.Id.Value, "heal", amount, false));
                    return s.With(heroes: Replace(heroes, targetIndex, target.With(hp: target.Hp + amount)));
                }

                default: // Wolf
                    events.Add(new BattleEvent(s.Round, BattleEventKind.Action, actor, BossActor, "trap", 0, false));
                    return s.With(heroes: Replace(s.Heroes, index, used), boss: s.Boss.With(trapped: true));
            }
        }

        private static BattleState HitBoss(BattleState s, CombatHero hero, Fixed power, XorShift128Plus rng, List<BattleEvent> events)
        {
            var (amount, critical) = Roll(hero.Damage, power, s.Boss.Toughness, false, false, rng);
            var hp = Math.Max(0, s.Boss.Hp - amount);
            events.Add(new BattleEvent(s.Round, BattleEventKind.Hit, hero.Id.Value, BossActor, "", s.Boss.Hp - hp, critical));
            s = s.With(boss: s.Boss.With(hp: hp));
            if (hp == 0)
            {
                events.Add(new BattleEvent(s.Round, BattleEventKind.Ended, "-", "-", "victory", 0, false));
                s = s.With(outcome: BattleOutcome.Victory);
            }

            return s;
        }

        /// <summary>
        /// Tek vuruşun hasarı (Fixed, F1-02 yuvarlaması). Sıra: hasar × güç × sapma% × (kritikse 1,5) × K / (K +
        /// dayanıklılık) × (savunuyorsa 0,5) × (tuzaktaysa 0,5); en az 1.
        /// </summary>
        internal static (long Amount, bool Critical) Roll(Fixed damage, Fixed power, Fixed toughness, bool defending, bool trapped,
            XorShift128Plus rng)
        {
            var variance = rng.NextInt(BattleBalance.VarianceMinPercent, BattleBalance.VarianceMaxPercent + 1);
            var critical = rng.Chance(BattleBalance.CritChancePermille, 1000);
            var d = damage * power;
            d *= Fixed.FromPercent(variance);
            if (critical)
            {
                d *= BattleBalance.CritMultiplier;
            }

            d = d * BattleBalance.ArmorConstant / (BattleBalance.ArmorConstant + toughness);
            if (defending)
            {
                d *= BattleBalance.DefendMultiplier;
            }

            if (trapped)
            {
                d *= BattleBalance.TrapMultiplier;
            }

            return (Math.Max(1, d.RoundToLong()), critical);
        }

        /// <summary>
        /// Sıradaki kahramana kadar ilerler. Yerdeki kahramanın sırası atlanır; boss sırası kuralla oynanır; tur
        /// bitince yeni tur kurulur. Tur sınırı aşılırsa yenilgi.
        /// </summary>
        private static BattleState AdvanceToHero(BattleState s, XorShift128Plus rng, List<BattleEvent> events, bool startAtCurrent)
        {
            var index = startAtCurrent ? s.TurnIndex : s.TurnIndex + 1;
            while (!s.IsOver)
            {
                if (index >= s.Order.Count)
                {
                    if (s.Round >= BattleBalance.TurnLimit)
                    {
                        events.Add(new BattleEvent(s.Round, BattleEventKind.Ended, "-", "-", "defeat_turn_limit", 0, false));
                        return s.With(outcome: BattleOutcome.Defeat);
                    }

                    s = NewRound(s, events);
                    index = 0;
                }

                s = s.With(turnIndex: index);
                var slot = s.Order[index];
                if (slot == BattleState.BossSlot)
                {
                    s = BossAct(s, rng, events);
                    index++;
                    continue;
                }

                var hero = s.Heroes[slot];
                if (hero.IsDown)
                {
                    index++;
                    continue;
                }

                // Kahramanın sırası başlar: savunma ve siper biter, beceri bir sıra yaklaşır.
                return s.With(heroes: Replace(s.Heroes, slot, hero.With(defending: false, guarding: false, cooldown: Math.Max(0, hero.Cooldown - 1))));
            }

            return s;
        }

        private static BattleState NewRound(BattleState s, List<BattleEvent> events)
        {
            var order = new List<int>();
            for (var i = 0; i < s.Heroes.Count; i++)
            {
                if (!s.Heroes[i].IsDown)
                {
                    order.Add(i);
                }
            }

            order.Add(BattleState.BossSlot);
            order.Sort((a, b) =>
            {
                var speedA = a == BattleState.BossSlot ? s.Boss.Speed : s.Heroes[a].Speed;
                var speedB = b == BattleState.BossSlot ? s.Boss.Speed : s.Heroes[b].Speed;
                var bySpeed = speedB.CompareTo(speedA);
                if (bySpeed != 0)
                {
                    return bySpeed;
                }

                if (a == BattleState.BossSlot || b == BattleState.BossSlot)
                {
                    return a == BattleState.BossSlot ? 1 : -1;
                }

                return s.Heroes[a].Id.CompareTo(s.Heroes[b].Id);
            });

            var round = s.Round + 1;
            events.Add(new BattleEvent(round, BattleEventKind.RoundStarted, "-", "-", "", round, false));
            return s.With(round: round, order: order.AsReadOnly(), turnIndex: 0);
        }

        private static BattleState BossAct(BattleState s, XorShift128Plus rng, List<BattleEvent> events)
        {
            var moves = s.Boss.Definition.Moves;
            var total = 0;
            foreach (var m in moves)
            {
                total = checked(total + m.Weight);
            }

            var pick = rng.NextInt(total);
            var move = moves[moves.Count - 1];
            foreach (var m in moves)
            {
                if (pick < m.Weight)
                {
                    move = m;
                    break;
                }

                pick -= m.Weight;
            }

            var standing = Standing(s);
            switch (move.Kind)
            {
                case BossMoveKind.Empower:
                {
                    var stacks = s.Boss.Stacks + 1;
                    events.Add(new BattleEvent(s.Round, BattleEventKind.Action, BossActor, BossActor, move.Id, 0, false));
                    events.Add(new BattleEvent(s.Round, BattleEventKind.Empowered, BossActor, BossActor, move.Id, stacks, false));
                    return s.With(boss: s.Boss.With(stacks: stacks));
                }

                case BossMoveKind.Strike:
                {
                    var target = -1;
                    foreach (var i in standing)
                    {
                        if (s.Heroes[i].Guarding)
                        {
                            target = i;
                            break;
                        }
                    }

                    if (target < 0)
                    {
                        target = standing[rng.NextInt(standing.Count)];
                    }

                    events.Add(new BattleEvent(s.Round, BattleEventKind.Action, BossActor, s.Heroes[target].Id.Value, move.Id, 0, false));
                    s = HitHero(s, target, move.Power, s.Boss.Trapped, rng, events);
                    return EndBossAttack(s, events);
                }

                default: // Wave
                {
                    events.Add(new BattleEvent(s.Round, BattleEventKind.Action, BossActor, "-", move.Id, 0, false));
                    var trapped = s.Boss.Trapped;
                    foreach (var i in standing)
                    {
                        s = HitHero(s, i, move.Power, trapped, rng, events);
                    }

                    return EndBossAttack(s, events);
                }
            }
        }

        private static BattleState HitHero(BattleState s, int index, Fixed power, bool trapped, XorShift128Plus rng, List<BattleEvent> events)
        {
            var hero = s.Heroes[index];
            var (amount, critical) = Roll(s.Boss.Damage, power, hero.Toughness, hero.Defending, trapped, rng);
            var hp = Math.Max(0, hero.Hp - amount);
            events.Add(new BattleEvent(s.Round, BattleEventKind.Hit, BossActor, hero.Id.Value, "", hero.Hp - hp, critical));
            if (hp == 0)
            {
                events.Add(new BattleEvent(s.Round, BattleEventKind.Downed, BossActor, hero.Id.Value, "", 0, false));
            }

            return s.With(heroes: Replace(s.Heroes, index, hero.With(hp: hp)));
        }

        /// <summary>Vuruş hamlesinden sonra tuzak harcanır; herkes yerdeyse yenilgi.</summary>
        private static BattleState EndBossAttack(BattleState s, List<BattleEvent> events)
        {
            s = s.With(boss: s.Boss.With(trapped: false));
            if (Standing(s).Count == 0)
            {
                events.Add(new BattleEvent(s.Round, BattleEventKind.Ended, "-", "-", "defeat_all_down", 0, false));
                s = s.With(outcome: BattleOutcome.Defeat);
            }

            return s;
        }

        /// <summary>Ayaktaki kahramanların indeksleri, kimliğe göre (ordinal) sıralı.</summary>
        internal static List<int> Standing(BattleState s)
        {
            var list = new List<int>();
            for (var i = 0; i < s.Heroes.Count; i++)
            {
                if (!s.Heroes[i].IsDown)
                {
                    list.Add(i);
                }
            }

            list.Sort((a, b) => s.Heroes[a].Id.CompareTo(s.Heroes[b].Id));
            return list;
        }

        private static int IndexOf(BattleState s, HeroId id)
        {
            for (var i = 0; i < s.Heroes.Count; i++)
            {
                if (s.Heroes[i].Id == id)
                {
                    return i;
                }
            }

            throw new BattleInputException(BattleInputError.UnknownHero, $"{id.Value} bu savaşta değil.");
        }

        private static IReadOnlyList<CombatHero> Replace(IReadOnlyList<CombatHero> heroes, int index, CombatHero hero)
        {
            var list = new List<CombatHero>(heroes);
            list[index] = hero;
            return list.AsReadOnly();
        }
    }
}
