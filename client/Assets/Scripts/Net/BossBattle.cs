using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Client.Net
{
    /// <summary>
    /// Boss savaşını kim oynar (F3-08). Kanon: PC'de sıra tabanlı ve elle, mobilde aynı kurallar otomatik (F1-09 otomatik oyuncusu).
    /// Ayrım platforma göredir (Windows elle, Android otomatik), ekran yönüne göre değil. İki yol da aynı girdi kaydını gönderir
    /// ve aynı doğrulamadan geçer.
    /// </summary>
    public enum BossControl
    {
        Manual = 0,
        Auto = 1,
    }

    /// <summary>
    /// Adım adım oynanan boss savaşı (F3-08): <c>/boss/start</c> yanıtının boss_seed'i ve dondurulan takımıyla Core'da kurulur
    /// (<see cref="BossRunner.Initial"/>); her sıra Core'un kuralıyla çözülür (<see cref="BattleRules.Resolve"/>). Elle oynanırken
    /// girdiyi oyuncu seçer, otomatikte Core'un otomatik oyuncusu (<see cref="AutoPlayer.Choose"/>). İstemci kural kopyalamaz ve
    /// sonucu yazmaz: savaş bitince girdi kaydı Core'un yeniden oynatıcısıyla sınanır ve gönderilir, kararı sunucu verir.
    /// </summary>
    public sealed class BossBattle
    {
        private readonly BossSeed _seed;
        private readonly BattleState _initial;
        private readonly XorShift128Plus _rng;
        private readonly List<TurnInput> _log = new List<TurnInput>();
        private readonly List<BattleEvent> _events = new List<BattleEvent>();

        private BossBattle(BossSessionView session, BossSeed seed, BattleState initial, BossControl control)
        {
            Session = session;
            Control = control;
            _seed = seed;
            _initial = initial;
            _rng = seed.CreateRandom();
            var begun = BattleRules.Begin(initial, _rng);
            State = begun.State;
            _events.AddRange(begun.Events);
            Last = begun.Events;
        }

        public BossSessionView Session { get; }

        public BossControl Control { get; }

        public BattleState State { get; private set; }

        public bool IsOver => State.IsOver;

        /// <summary>Savaşın başından beri bütün olaylar (Core'un olay satırları).</summary>
        public IReadOnlyList<BattleEvent> Events => _events;

        /// <summary>Son çözülen sıranın olayları.</summary>
        public IReadOnlyList<BattleEvent> Last { get; private set; }

        /// <summary>Şimdiye kadarki girdi kaydı.</summary>
        public IReadOnlyList<TurnInput> Log => _log;

        /// <summary>Savaşı kurar; kurulamazsa (içerik farkı, stat uyuşmazlığı) <see cref="BossSetupException"/>.</summary>
        public static BossBattle Begin(ContentPack pack, BossSessionView session, BossControl control)
        {
            if (pack == null)
            {
                throw new ArgumentNullException(nameof(pack));
            }

            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            if (!ulong.TryParse(session.BossSeed, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var raw))
            {
                throw new BossSetupException("boss_seed okunamadı: " + session.BossSeed);
            }

            return new BossBattle(session, new BossSeed(raw), BossRunner.Initial(pack, session), control);
        }

        /// <summary>
        /// Sırası gelen kahramanın girdisi (elle). Geçersizse savaş değişmez ve nedeni döner (Core: girdi reddedilince RNG'den çekiş
        /// yapılmaz); geçerliyse <see cref="BattleInputError.None"/>.
        /// </summary>
        public BattleInputError Act(TurnInput input)
        {
            if (State.IsOver)
            {
                return BattleInputError.BattleNotRunning;
            }

            TurnResult step;
            try
            {
                step = BattleRules.Resolve(State, input, _rng);
            }
            catch (BattleInputException e)
            {
                return e.Error;
            }

            _log.Add(input);
            _events.AddRange(step.Events);
            Last = step.Events;
            State = step.State;
            return BattleInputError.None;
        }

        /// <summary>Otomatik oyuncunun bir sırası: girdiyi Core seçer, aynı kuralla çözülür.</summary>
        public TurnInput Auto()
        {
            var input = AutoPlayer.Choose(State);
            var error = Act(input);
            if (error != BattleInputError.None)
            {
                throw new BossSetupException("Otomatik oyuncunun girdisi geçmedi (" + error + ").");
            }

            return input;
        }

        /// <summary>Kalanı otomatik oynar (testler ve mobilin beklemesiz yolu).</summary>
        public void AutoToEnd()
        {
            while (!State.IsOver)
            {
                Auto();
            }
        }

        /// <summary>
        /// Biten savaşın gönderilecek hali: kayıt Core'un yeniden oynatıcısıyla baştan sınanır (sunucunun yapacağı gibi), sonuç ve
        /// hash oradan. Savaş bitmediyse ya da kayıt geçmediyse <see cref="BossSetupException"/>; o durumda hiçbir şey gönderilmez.
        /// </summary>
        public BossPlay Finish()
        {
            if (!State.IsOver)
            {
                throw new BossSetupException("Savaş bitmedi: kayıt gönderilmez.");
            }

            var replay = BattleReplay.Run(_seed, _initial, _log);
            if (!replay.IsValid)
            {
                throw new BossSetupException("Kayıt Core'da geçmedi (" + replay.Error + ", adım " + replay.ErrorIndex + ").");
            }

            var result = replay.Result;
            return new BossPlay(_log.Select(i => i.ToString()).ToList(), result.Won ? Values.Victory : Values.Defeat, result.Hash, result.Rounds);
        }
    }
}
