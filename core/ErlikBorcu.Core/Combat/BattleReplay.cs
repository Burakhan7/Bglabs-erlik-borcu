using System;
using System.Collections.Generic;
using System.Text;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Hashing;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Combat
{
    /// <summary>
    /// Girdi kaydının metin biçimi: her satır bir girdi, <c>kahraman eylem hedef</c> (ör. <c>hero_0001 Skill hero_0002</c>).
    /// Eylem adları <see cref="BattleAction"/>'ın adlarıdır; hedef <c>-</c>, <c>boss</c> ya da kahraman kimliği.
    /// </summary>
    public static class BattleLog
    {
        public static string Encode(IEnumerable<TurnInput> inputs)
        {
            var sb = new StringBuilder();
            foreach (var input in inputs ?? throw new ArgumentNullException(nameof(inputs)))
            {
                if (sb.Length > 0)
                {
                    sb.Append('\n');
                }

                sb.Append(input.ToString());
            }

            return sb.ToString();
        }

        /// <summary>Kaydı okur. Okunamayan satır <see cref="BattleInputError.MalformedInput"/> ile reddedilir.</summary>
        public static IReadOnlyList<TurnInput> Decode(string text)
        {
            var list = new List<TurnInput>();
            if (string.IsNullOrEmpty(text))
            {
                return list.AsReadOnly();
            }

            var lines = text.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                list.Add(ParseLine(lines[i], i));
            }

            return list.AsReadOnly();
        }

        public static TurnInput ParseLine(string line, int index = 0)
        {
            var parts = (line ?? string.Empty).Split(' ');
            if (parts.Length != 3)
            {
                throw Malformed(index, "üç alan bekleniyor");
            }

            HeroId actor;
            try
            {
                actor = new HeroId(parts[0]);
            }
            catch (ArgumentException)
            {
                throw Malformed(index, "kahraman kimliği geçersiz");
            }

            BattleAction action;
            switch (parts[1])
            {
                case nameof(BattleAction.Attack):
                    action = BattleAction.Attack;
                    break;
                case nameof(BattleAction.Defend):
                    action = BattleAction.Defend;
                    break;
                case nameof(BattleAction.Skill):
                    action = BattleAction.Skill;
                    break;
                default:
                    throw Malformed(index, "eylem tanımsız");
            }

            BattleTarget target;
            switch (parts[2])
            {
                case "-":
                    target = BattleTarget.None;
                    break;
                case "boss":
                    target = BattleTarget.Boss;
                    break;
                default:
                    try
                    {
                        target = BattleTarget.OnHero(new HeroId(parts[2]));
                    }
                    catch (ArgumentException)
                    {
                        throw Malformed(index, "hedef geçersiz");
                    }

                    break;
            }

            return new TurnInput(actor, action, target);
        }

        private static BattleInputException Malformed(int index, string why) =>
            new BattleInputException(BattleInputError.MalformedInput, $"Kayıt satırı {index}: {why}.");
    }

    /// <summary>Biten savaşın sonucu.</summary>
    public sealed class BattleResult
    {
        internal BattleResult(BattleState final, IReadOnlyList<BattleEvent> events, string hash)
        {
            Final = final;
            Events = events;
            Hash = hash;
            var survivors = new List<HeroId>();
            var team = new List<ExpeditionMember>();
            foreach (var hero in final.Heroes)
            {
                if (!hero.IsDown)
                {
                    survivors.Add(hero.Id);
                }

                // Kimse ölmez. Yenilgide herkes yaralı döner; zaferde yalnızca yere serilenler yaralıdır.
                var injured = final.Outcome == BattleOutcome.Defeat || hero.IsDown;
                team.Add(new ExpeditionMember(hero.Id, hero.Class, hero.Member.Equipment, injured, hero.Member.Trust));
            }

            Survivors = survivors.AsReadOnly();
            ReturningTeam = team.AsReadOnly();
        }

        public BattleState Final { get; }

        public BattleOutcome Outcome => Final.Outcome;

        public bool Won => Outcome == BattleOutcome.Victory;

        public int Rounds => Final.Round;

        /// <summary>Savaş sonunda ayakta olanlar.</summary>
        public IReadOnlyList<HeroId> Survivors { get; }

        /// <summary>Takımın tamamı döner (boss savaşında kimse ölmez).</summary>
        public IReadOnlyList<ExpeditionMember> ReturningTeam { get; }

        public IReadOnlyList<BattleEvent> Events { get; }

        /// <summary>Sonuç hash'i: olay satırları ve son durum satırı, SHA-256, küçük harf onaltılık.</summary>
        public string Hash { get; }

        /// <summary>Son durum satırı: sonuç|tur|boss canı|kahraman canları (giriş sırasıyla, virgülle).</summary>
        public static string Summary(BattleState s)
        {
            var hps = new string[s.Heroes.Count];
            for (var i = 0; i < hps.Length; i++)
            {
                hps[i] = s.Heroes[i].Hp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return $"{s.Outcome}|{s.Round}|{s.Boss.Hp}|{string.Join(",", hps)}";
        }

        internal static string ComputeHash(BattleState final, IReadOnlyList<BattleEvent> events)
        {
            var sb = new StringBuilder();
            foreach (var e in events)
            {
                sb.Append(e.ToString()).Append('\n');
            }

            sb.Append(Summary(final));
            return Sha256.HexOf(sb.ToString());
        }
    }

    /// <summary>Yeniden oynatmanın sonucu: geçerliyse savaş sonucu, değilse hata ve girdinin sırası.</summary>
    public sealed class ReplayResult
    {
        internal ReplayResult(BattleResult? result, BattleInputError error, int errorIndex, string? message)
        {
            Result = result;
            Error = error;
            ErrorIndex = errorIndex;
            Message = message;
        }

        public bool IsValid => Error == BattleInputError.None;

        /// <summary>Geçersiz kayıtta null: ödül verilmez.</summary>
        public BattleResult? Result { get; }

        public BattleInputError Error { get; }

        /// <summary>Hatalı girdinin kayıttaki sırası (kayıt eksikse kayıt uzunluğu); geçerliyse -1.</summary>
        public int ErrorIndex { get; }

        public string? Message { get; }
    }

    /// <summary>
    /// Yeniden oynatıcı: (boss_seed, başlangıç durumu, girdi kaydı) → sonuç + hash. Elle ve otomatik oynanan savaş
    /// aynı yoldan geçer; F2-06'da sunucu istemcinin kaydını bununla doğrular. Kayıt savaşı tam olarak bitirmelidir:
    /// eksik kayıt da, bitişten sonra kalan girdi de reddedilir.
    /// </summary>
    public static class BattleReplay
    {
        public static ReplayResult Run(BossSeed seed, BattleState initial, IReadOnlyList<TurnInput> log)
        {
            if (initial == null)
            {
                throw new ArgumentNullException(nameof(initial));
            }

            if (log == null)
            {
                throw new ArgumentNullException(nameof(log));
            }

            var rng = seed.CreateRandom();
            var events = new List<BattleEvent>();
            BattleState state;
            try
            {
                var begun = BattleRules.Begin(initial, rng);
                events.AddRange(begun.Events);
                state = begun.State;
            }
            catch (BattleInputException e)
            {
                return new ReplayResult(null, e.Error, 0, e.Message);
            }

            for (var i = 0; i < log.Count; i++)
            {
                try
                {
                    var step = BattleRules.Resolve(state, log[i], rng);
                    events.AddRange(step.Events);
                    state = step.State;
                }
                catch (BattleInputException e)
                {
                    return new ReplayResult(null, e.Error, i, e.Message);
                }
            }

            if (!state.IsOver)
            {
                return new ReplayResult(null, BattleInputError.IncompleteLog, log.Count, "Kayıt savaş bitmeden sona erdi.");
            }

            var frozen = events.AsReadOnly();
            return new ReplayResult(new BattleResult(state, frozen, BattleResult.ComputeHash(state, frozen)), BattleInputError.None, -1, null);
        }

        /// <summary>Metin kaydıyla; okunamayan satır <see cref="BattleInputError.MalformedInput"/> verir.</summary>
        public static ReplayResult Run(BossSeed seed, BattleState initial, string encodedLog)
        {
            IReadOnlyList<TurnInput> log;
            try
            {
                log = BattleLog.Decode(encodedLog);
            }
            catch (BattleInputException e)
            {
                return new ReplayResult(null, e.Error, -1, e.Message);
            }

            return Run(seed, initial, log);
        }
    }

    /// <summary>
    /// Mobilin otomatik oyuncusu. Savaşı kendisi çözmez: yalnızca sırası gelen kahraman için girdi seçer; savaş yine
    /// <see cref="BattleRules"/>'tan geçer ve bir girdi kaydı üretir. Kararları yalnızca duruma bakar, RNG kullanmaz.
    /// <list type="bullet">
    /// <item>Kam: beceri hazırsa ve canı yarının altında biri varsa, can oranı en düşük olanı iyileştirir.</item>
    /// <item>Alp: beceri hazırsa ve kendisi dışında canı yarının altında biri varsa Siper.</item>
    /// <item>Avcı: beceri hazırsa Nişan. Kurt: beceri hazırsa Tuzak.</item>
    /// <item>Aksi hâlde saldırı. Otomatik oyuncu Defend kullanmaz.</item>
    /// </list>
    /// </summary>
    public static class AutoPlayer
    {
        public static TurnInput Choose(BattleState state)
        {
            var hero = (state ?? throw new ArgumentNullException(nameof(state))).CurrentHero
                ?? throw new BattleInputException(BattleInputError.BattleNotRunning, "Sırası gelen kahraman yok.");
            if (hero.SkillReady)
            {
                switch (hero.Class)
                {
                    case HeroClass.Shaman:
                        var weakest = Weakest(state, null);
                        if (weakest != null)
                        {
                            return new TurnInput(hero.Id, BattleAction.Skill, BattleTarget.OnHero(weakest.Id));
                        }

                        break;
                    case HeroClass.Vanguard:
                        if (Weakest(state, hero.Id) != null)
                        {
                            return new TurnInput(hero.Id, BattleAction.Skill, BattleTarget.None);
                        }

                        break;
                    case HeroClass.Hunter:
                        return new TurnInput(hero.Id, BattleAction.Skill, BattleTarget.Boss);
                    default:
                        return new TurnInput(hero.Id, BattleAction.Skill, BattleTarget.None);
                }
            }

            return TurnInput.Attack(hero.Id);
        }

        /// <summary>Otomatik savaşın girdi kaydını üretir (savaşı aynı kurallarla adım adım ilerletir).</summary>
        public static IReadOnlyList<TurnInput> Play(BossSeed seed, BattleState initial)
        {
            var rng = seed.CreateRandom();
            var state = BattleRules.Begin(initial, rng).State;
            var log = new List<TurnInput>();
            while (!state.IsOver)
            {
                var input = Choose(state);
                log.Add(input);
                state = BattleRules.Resolve(state, input, rng).State;
            }

            return log.AsReadOnly();
        }

        /// <summary>Canı yarının altındaki ayaktakilerden can oranı en düşük olan (eşitlikte kimlik); yoksa null.</summary>
        private static CombatHero? Weakest(BattleState state, HeroId? except)
        {
            CombatHero? best = null;
            foreach (var i in BattleRules.Standing(state))
            {
                var h = state.Heroes[i];
                if ((except.HasValue && h.Id == except.Value) || h.Hp * 2 >= h.MaxHp)
                {
                    continue;
                }

                if (best == null || h.Hp * best.MaxHp < best.Hp * h.MaxHp)
                {
                    best = h;
                }
            }

            return best;
        }
    }
}
