using System.Security.Cryptography;
using System.Text;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Tests;

public class BossBattleTests
{
    private static readonly Lazy<ContentPack> Pack = new(() => ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath)));

    private static ContentPack P => Pack.Value;

    private static readonly KolSeed Kol = new(20261222);

    private static BossSeed Seed(ulong session) => Kol.Gen(0).Descent(0).Boss(1, session);

    private static readonly BossDefinition Goldblack = BattleBalance.For(P.Bosses[0]);

    private static ExpeditionMember Member(int hero, HeroClass c, bool injured = false, params ItemInstance[] items) =>
        ExpeditionTests.Member(hero, c, injured, items);

    private static ExpeditionMember[] FullTeam(bool injured = false) => new[]
    {
        Member(1, HeroClass.Vanguard, injured), Member(2, HeroClass.Hunter, injured),
        Member(3, HeroClass.Shaman, injured), Member(4, HeroClass.Wolf, injured),
    };

    private static BattleState Initial(params ExpeditionMember[] team) => BattleState.Create(Goldblack, team, Fixed.One);

    /// <summary>Her sırada saldıran oyuncu (vektörde "attack").</summary>
    private static IReadOnlyList<TurnInput> AttackOnly(BossSeed seed, BattleState initial)
    {
        var rng = seed.CreateRandom();
        var state = BattleRules.Begin(initial, rng).State;
        var log = new List<TurnInput>();
        while (!state.IsOver)
        {
            var input = TurnInput.Attack(state.CurrentHero!.Id);
            log.Add(input);
            state = BattleRules.Resolve(state, input, rng).State;
        }

        return log;
    }

    private static BattleResult Replay(BossSeed seed, BattleState initial, IReadOnlyList<TurnInput> log)
    {
        var replay = BattleReplay.Run(seed, initial, log);
        Assert.True(replay.IsValid, $"{replay.Error} @{replay.ErrorIndex}: {replay.Message}");
        return replay.Result!;
    }

    /// <summary>tools/reference/boss_ref.py'nin satır biçimi.</summary>
    private static string Line(BattleResult r, int inputs) =>
        $"{r.Outcome}|{r.Rounds}|{r.Final.Boss.Hp}|{string.Join(",", r.Final.Heroes.Select(h => h.Hp))}|{inputs}|{r.Events.Count}|{r.Hash[..16]}";

    // ---- Python referansı (tools/reference/boss_ref.py), F1-11 için ----

    [Fact]
    public void ReferenceVector_TenBattles()
    {
        var blade = ExpeditionTests.Drop(0, 10);
        var mail = ExpeditionTests.Drop(0, 2336);
        var ring = ExpeditionTests.Drop(1, 31);
        var epicMail = ExpeditionTests.Drop(2, 0);
        ExpeditionMember[] Geared() => new[]
        {
            Member(1, HeroClass.Vanguard, false, mail), Member(2, HeroClass.Hunter, false, blade),
            Member(3, HeroClass.Shaman, false, epicMail), Member(4, HeroClass.Wolf, false, ring),
        };

        var battles = new (ulong Session, Fixed Difficulty, bool Auto, ExpeditionMember[] Team)[]
        {
            (0, Fixed.One, true, FullTeam()),
            (1, Fixed.One, true, Geared()),
            (2, Fixed.One, false, FullTeam()),
            (3, Fixed.One, true, FullTeam(injured: true)),
            (4, Fixed.One, true, new[] { Member(1, HeroClass.Hunter) }),
            (5, Fixed.One, true, new[] { Member(3, HeroClass.Shaman), Member(1, HeroClass.Vanguard) }),
            (6, Fixed.FromPercent(150), true, Geared()),
            (7, Fixed.One, false, new[] { Member(2, HeroClass.Wolf), Member(1, HeroClass.Hunter, true) }),
            (8, Fixed.One, true, new[] { Member(1, HeroClass.Vanguard), Member(2, HeroClass.Vanguard), Member(3, HeroClass.Shaman) }),
            (9, Fixed.One, true, new[] { Member(4, HeroClass.Wolf, false, ring), Member(3, HeroClass.Hunter), Member(2, HeroClass.Shaman, true) }),
        };

        var expected = new[]
        {
            "Victory|21|0|101,7,32,14|82|238|6947201b6372e393",
            "Victory|19|0|93,33,21,32|74|220|966bb8023ddef207",
            "Defeat|25|84|0,0,0,0|61|220|e8164f1ff2bf72ac",
            "Defeat|30|16|30,0,0,5|107|318|66decfba19cd2a42",
            "Defeat|8|374|0|8|42|882923c3ee8e93f1",
            "Defeat|26|251|0,0|44|174|43c67fa49d4e8e94",
            "Defeat|25|228|0,0,0,0|92|271|c2b92b9188570267",
            "Defeat|8|360|0,0|15|59|87032af211819515",
            "Defeat|30|103|51,72,58|90|274|783c77fab4577b64",
            "Defeat|18|147|0,0,0|49|160|6fc60405033db3b7",
        };

        var lines = battles.Select(b =>
        {
            var initial = BattleState.Create(Goldblack, b.Team, b.Difficulty);
            var seed = Seed(b.Session);
            var log = b.Auto ? AutoPlayer.Play(seed, initial) : AttackOnly(seed, initial);
            return Line(Replay(seed, initial, log), log.Count);
        }).ToArray();
        Assert.Equal(expected, lines);
    }

    // ---- Determinizm ve yeniden oynatma ----

    private static (BossSeed Seed, BattleState Initial) Varied(int i)
    {
        var size = 1 + i % 4;
        var team = Enumerable.Range(1, size).Select(h => Member(h, (HeroClass)((h + i) % 4), (i + h) % 5 == 0)).ToArray();
        var difficulty = i % 7 == 0 ? Fixed.FromPercent(120) : Fixed.One;
        return (Seed((ulong)(100 + i)), BattleState.Create(Goldblack, team, difficulty));
    }

    [Fact]
    public void SameSeedAndLog_GiveTheSameHash_ThousandBattles()
    {
        string RunAll(out int victories)
        {
            victories = 0;
            var sb = new StringBuilder();
            for (var i = 0; i < 1000; i++)
            {
                var (seed, initial) = Varied(i);
                var log = AutoPlayer.Play(seed, initial);
                var first = Replay(seed, initial, log);
                var second = Replay(seed, initial, BattleLog.Decode(BattleLog.Encode(log))); // ağdan gidip gelmiş gibi
                Assert.Equal(first.Hash, second.Hash);
                victories += first.Won ? 1 : 0;
                sb.Append(first.Hash).Append('\n');
            }

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
        }

        Assert.Equal(RunAll(out var wins), RunAll(out _));
        Assert.InRange(wins, 1, 999); // yer tutucu dengede hem zafer hem yenilgi var
    }

    [Fact]
    public void AutoPlayerLog_ReplaysToTheSameResultAsThePlayedBattle()
    {
        for (var i = 0; i < 50; i++)
        {
            var (seed, initial) = Varied(i);
            var rng = seed.CreateRandom();
            var begun = BattleRules.Begin(initial, rng);
            var state = begun.State;
            var events = new List<BattleEvent>(begun.Events);
            var log = new List<TurnInput>();
            while (!state.IsOver)
            {
                var input = AutoPlayer.Choose(state);
                log.Add(input);
                var step = BattleRules.Resolve(state, input, rng);
                events.AddRange(step.Events);
                state = step.State;
            }

            var replayed = Replay(seed, initial, log);
            Assert.Equal(log, AutoPlayer.Play(seed, initial));
            Assert.Equal(BattleResult.ComputeHash(state, events), replayed.Hash);
            Assert.Equal(BattleResult.Summary(state), BattleResult.Summary(replayed.Final));
        }
    }

    [Fact]
    public void ChangingASingleInput_ChangesTheHash()
    {
        var seed = Seed(0);
        var initial = Initial(FullTeam());
        var log = AutoPlayer.Play(seed, initial);
        var baseline = Replay(seed, initial, log).Hash;

        // İlk saldırıyı savunmaya çevir: kayıt geçerli kalır, sonuç değişir.
        var index = log.ToList().FindIndex(x => x.Action == BattleAction.Attack);
        var changed = log.ToList();
        changed[index] = TurnInput.Defend(log[index].Actor);
        var prefix = changed.Take(index + 1).ToList();
        var replay = BattleReplay.Run(seed, initial, Complete(seed, initial, prefix));
        Assert.True(replay.IsValid);
        Assert.NotEqual(baseline, replay.Result!.Hash);
        Assert.Equal(baseline, Replay(seed, initial, log).Hash); // değiştirilmemiş kayıt aynı hash
    }

    /// <summary>Kaydın önekini oynatıp kalanını otomatik oyuncuyla tamamlar.</summary>
    private static IReadOnlyList<TurnInput> Complete(BossSeed seed, BattleState initial, List<TurnInput> prefix)
    {
        var rng = seed.CreateRandom();
        var state = BattleRules.Begin(initial, rng).State;
        foreach (var input in prefix)
        {
            state = BattleRules.Resolve(state, input, rng).State;
        }

        var log = new List<TurnInput>(prefix);
        while (!state.IsOver)
        {
            var input = AutoPlayer.Choose(state);
            log.Add(input);
            state = BattleRules.Resolve(state, input, rng).State;
        }

        return log;
    }

    // ---- Geçersiz girdi ----

    [Fact]
    public void OutOfTurnUnknownAndBadTargets_AreRejected()
    {
        var seed = Seed(0);
        var initial = Initial(FullTeam());
        var log = AutoPlayer.Play(seed, initial);
        var first = log[0].Actor;
        var other = FullTeam().Select(m => m.Hero).First(h => h != first);

        void Expect(BattleInputError error, int index, IReadOnlyList<TurnInput> bad)
        {
            var replay = BattleReplay.Run(seed, initial, bad);
            Assert.False(replay.IsValid);
            Assert.Null(replay.Result);
            Assert.Equal(error, replay.Error);
            Assert.Equal(index, replay.ErrorIndex);
        }

        Expect(BattleInputError.NotYourTurn, 0, new[] { TurnInput.Attack(other) });
        Expect(BattleInputError.UnknownHero, 0, new[] { TurnInput.Attack(new HeroId("hero_0099")) });
        Expect(BattleInputError.InvalidTarget, 0, new[] { new TurnInput(first, BattleAction.Attack, BattleTarget.OnHero(other)) });
        Expect(BattleInputError.InvalidTarget, 0, new[] { new TurnInput(first, BattleAction.Defend, BattleTarget.Boss) });
        Expect(BattleInputError.InvalidAction, 0, new[] { new TurnInput(first, (BattleAction)9, BattleTarget.Boss) });
        Expect(BattleInputError.IncompleteLog, log.Count - 1, log.Take(log.Count - 1).ToList());
        Expect(BattleInputError.BattleNotRunning, log.Count, log.Append(log[^1]).ToList());
        Expect(BattleInputError.IncompleteLog, 0, Array.Empty<TurnInput>());
    }

    [Fact]
    public void MalformedTextLog_IsRejected()
    {
        foreach (var text in new[] { "hero_0001 Attack", "hero_0001 Punch boss", "nobody Attack boss", "hero_0001 Attack boss extra", "hero_0001 2 boss" })
        {
            var replay = BattleReplay.Run(Seed(0), Initial(FullTeam()), text);
            Assert.Equal(BattleInputError.MalformedInput, replay.Error);
        }
    }

    [Fact]
    public void DownedHero_CannotAct_AndSkillCooldownIsEnforced()
    {
        // Kam + Alp ikilisi (vektördeki 6. savaş) bir süre sonra birini kaybeder; savaş sürerken yerdeki kahraman eylem yapamaz.
        var seed = Seed(5);
        var initial = Initial(Member(3, HeroClass.Shaman), Member(1, HeroClass.Vanguard));
        var rng = seed.CreateRandom();
        var state = BattleRules.Begin(initial, rng).State;
        var log = new List<TurnInput>();
        while (!state.Heroes.Any(h => h.IsDown))
        {
            var input = AutoPlayer.Choose(state);
            log.Add(input);
            state = BattleRules.Resolve(state, input, rng).State;
        }

        Assert.False(state.IsOver);
        var down = state.Heroes.Single(h => h.IsDown);
        var before = rng.State;
        var error = Assert.Throws<BattleInputException>(() => BattleRules.Resolve(state, TurnInput.Attack(down.Id), rng));
        Assert.Equal(BattleInputError.HeroDown, error.Error);
        Assert.Equal(before, rng.State); // reddedilen girdi akıştan çekmez

        var replay = BattleReplay.Run(seed, initial, log.Append(TurnInput.Attack(down.Id)).ToList());
        Assert.Equal(BattleInputError.HeroDown, replay.Error);
        Assert.Equal(log.Count, replay.ErrorIndex);

        // Beceri: kullanıldıktan sonraki kendi sırasında hazır değil.
        var hunterSeed = Seed(4);
        var solo = Initial(Member(1, HeroClass.Hunter));
        var aimed = new TurnInput(new HeroId("hero_0001"), BattleAction.Skill, BattleTarget.Boss);
        var cooldown = BattleReplay.Run(hunterSeed, solo, new[] { aimed, aimed });
        Assert.Equal(BattleInputError.SkillOnCooldown, cooldown.Error);
        Assert.Equal(1, cooldown.ErrorIndex);
    }

    [Fact]
    public void HealMustTargetAStandingTeammate()
    {
        var seed = Seed(0);
        var initial = Initial(FullTeam());
        var rng = seed.CreateRandom();
        var state = BattleRules.Begin(initial, rng).State;
        while (state.CurrentHero!.Class != HeroClass.Shaman)
        {
            state = BattleRules.Resolve(state, TurnInput.Attack(state.CurrentHero.Id), rng).State;
        }

        var shaman = state.CurrentHero.Id;
        Assert.Equal(BattleInputError.InvalidTarget,
            Assert.Throws<BattleInputException>(() => BattleRules.Validate(state, new TurnInput(shaman, BattleAction.Skill, BattleTarget.Boss))).Error);
        Assert.Equal(BattleInputError.InvalidTarget,
            Assert.Throws<BattleInputException>(() => BattleRules.Validate(state,
                new TurnInput(shaman, BattleAction.Skill, BattleTarget.OnHero(new HeroId("hero_0099"))))).Error);
        BattleRules.Validate(state, new TurnInput(shaman, BattleAction.Skill, BattleTarget.OnHero(shaman))); // kendine de olur
    }

    // ---- Kurallar ----

    [Fact]
    public void InjuredHero_FightsTwentyPercentWeaker()
    {
        var healthy = Initial(FullTeam()).Heroes;
        var injured = Initial(FullTeam(injured: true)).Heroes;
        for (var i = 0; i < healthy.Count; i++)
        {
            Assert.Equal(healthy[i].Damage * ExpeditionBalance.InjuredMultiplier, injured[i].Damage);
            Assert.Equal(healthy[i].Toughness * ExpeditionBalance.InjuredMultiplier, injured[i].Toughness);
            Assert.Equal(healthy[i].Speed * ExpeditionBalance.InjuredMultiplier, injured[i].Speed);
            Assert.Equal((injured[i].Toughness * BattleBalance.HpPerToughness).RoundToLong(), injured[i].MaxHp);
            Assert.True(injured[i].MaxHp < healthy[i].MaxHp);
        }

        // Aynı 200 seed'le yaralı takım belirgin biçimde daha az kazanır.
        int Wins(bool hurt) => Enumerable.Range(0, 200).Count(i =>
        {
            var initial = Initial(FullTeam(hurt));
            return Replay(Seed((ulong)(500 + i)), initial, AutoPlayer.Play(Seed((ulong)(500 + i)), initial)).Won;
        });
        var (fit, injuredWins) = (Wins(false), Wins(true));
        Assert.True(fit > injuredWins + 20, $"sağlıklı {fit}, yaralı {injuredWins}");
    }

    [Fact]
    public void Incense_IsClosedInBossBattles()
    {
        Assert.Equal(IncenseClosedReason.BossBattle, RoadIncense.ClosedReasonFor(ExpeditionKind.BossBattle));
        Assert.Equal(IncenseClosedReason.BossBattle, Initial(FullTeam()).IncenseClosedReason);
        Assert.Equal(IncenseClosedReason.DeepExpedition, RoadIncense.ClosedReasonFor(ExpeditionKind.Deep));
        Assert.Equal(IncenseClosedReason.None, RoadIncense.ClosedReasonFor(ExpeditionKind.Ordinary));
    }

    [Fact]
    public void NobodyDies_DefeatedTeamReturnsInjured()
    {
        var defeats = 0;
        for (var i = 0; i < 300; i++)
        {
            var (seed, initial) = Varied(i);
            var result = Replay(seed, initial, AutoPlayer.Play(seed, initial));
            Assert.Equal(initial.Heroes.Select(h => h.Id), result.ReturningTeam.Select(m => m.Hero));
            Assert.Equal(result.Final.Heroes.Where(h => !h.IsDown).Select(h => h.Id), result.Survivors);
            if (result.Won)
            {
                Assert.All(result.ReturningTeam.Zip(result.Final.Heroes), p => Assert.Equal(p.Second.IsDown, p.First.IsInjured));
            }
            else
            {
                defeats++;
                Assert.All(result.ReturningTeam, m => Assert.True(m.IsInjured));
            }
        }

        Assert.True(defeats > 0);
    }

    [Fact]
    public void DifficultyModifier_ScalesTheBoss_AndDefaultsToOne()
    {
        var normal = Initial(FullTeam()).Boss;
        var harder = BattleState.Create(Goldblack, FullTeam(), Fixed.FromPercent(150)).Boss;
        Assert.Equal(450, normal.MaxHp);
        Assert.Equal(Fixed.FromInt(16), normal.Damage);
        Assert.Equal(675, harder.MaxHp);
        Assert.Equal(Fixed.FromInt(24), harder.Damage);
        Assert.Equal(Fixed.FromPercent(2250), harder.Toughness);
        Assert.Throws<ArgumentOutOfRangeException>(() => BattleState.Create(Goldblack, FullTeam(), Fixed.Zero));
    }

    [Fact]
    public void Goldblack_IsDefinedForTheFirstLayerBossOnly()
    {
        Assert.Equal(P.Bosses[0].Name, Goldblack.Name);
        Assert.Equal(new[] { "golden_claw", "molten_wave", "ember_hunger" }, Goldblack.Moves.Select(m => m.Id));
        Assert.Throws<NotSupportedException>(() => BattleBalance.For(P.Bosses[1]));
    }

    [Fact]
    public void TurnOrder_IsBySpeed_HeroesBeforeBossOnTies()
    {
        var state = BattleRules.Begin(Initial(FullTeam()), Seed(0).CreateRandom()).State;
        var speeds = state.Order.Select(i => i == BattleState.BossSlot ? state.Boss.Speed : state.Heroes[i].Speed).ToList();
        Assert.Equal(speeds.OrderByDescending(s => s), speeds);
        Assert.Equal(1, state.Round);
        Assert.Throws<BattleInputException>(() => BattleRules.Begin(state, Seed(0).CreateRandom()));
        Assert.Throws<ArgumentException>(() => Initial(Member(1, HeroClass.Hunter), Member(1, HeroClass.Wolf)));
    }

    [Fact]
    public void TurnLimit_EndsTheBattleInDefeat()
    {
        var seed = Seed(3);
        var hurt = Initial(FullTeam(injured: true));
        var result = Replay(seed, hurt, AutoPlayer.Play(seed, hurt)); // vektörün 4. savaşı: 30 turda boss ayakta
        Assert.Equal(BattleOutcome.Defeat, result.Outcome);
        Assert.Equal(BattleBalance.TurnLimit, result.Rounds);
        Assert.Equal("defeat_turn_limit", result.Events[^1].Detail);
        Assert.NotEmpty(result.Survivors);
    }

    [Fact]
    public void Log_EncodesAndDecodes()
    {
        var log = new[]
        {
            TurnInput.Attack(new HeroId("hero_0001")),
            TurnInput.Defend(new HeroId("hero_0002")),
            new TurnInput(new HeroId("hero_0003"), BattleAction.Skill, BattleTarget.OnHero(new HeroId("hero_0001"))),
            new TurnInput(new HeroId("hero_0004"), BattleAction.Skill, BattleTarget.None),
        };
        var text = BattleLog.Encode(log);
        Assert.Equal("hero_0001 Attack boss\nhero_0002 Defend -\nhero_0003 Skill hero_0001\nhero_0004 Skill -", text);
        Assert.Equal(log, BattleLog.Decode(text));
        Assert.Empty(BattleLog.Decode(""));
    }
}
