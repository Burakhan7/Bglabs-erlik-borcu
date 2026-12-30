using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Trust;
using ErlikBorcu.Domain.Accounts;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Rules;
using ErlikBorcu.Domain.Seeds;
using Hero = ErlikBorcu.Domain.Game.Hero;

namespace ErlikBorcu.Infrastructure.Tests.Sync;

/// <summary>
/// Boss oturumu ve kat ilerlemesi (veritabanısız, sahte saat): derinliğin seferden gelmesi, kapı, başlatma retleri,
/// yeniden oynatmayla doğrulama, ödül, bırakma ve süre dolumu, oturumdaki kahramanın kilidi. Uç noktalar
/// Api.Tests › BossApiTests'te.
/// </summary>
public class BossActionsTests
{
    private static readonly DateTimeOffset T0 = SyncScenario.DayStart.AddMinutes(10);

    private static ContentPack Pack => SyncScenario.Pack;

    private static string Layer => SyncScenario.FirstLayer;

    /// <summary>Sıraca ikinci kat (test paketinde katlar 1, 5, 9).</summary>
    private static string SecondLayer => Pack.Layers.OrderBy(l => l.Order).ElementAt(1).Id.Value;

    /// <summary>Test paketinin iki kahramanına (Kam, Alp) bir Avcı eklenir: üç kişilik kuşamsız takım bazen kazanır.</summary>
    private static GameState NewGame(ulong kol)
    {
        var s = new GameState(new Account(Guid.NewGuid(), T0, RootSeeds.KolFromStored(kol)), new GameRecords());
        s.Sync(Pack, T0, SyncScenario.Heir);
        s.Heroes.Add(new Hero(Guid.NewGuid(), s.Account.Id, s.Generation!.Id, "hero_0003", "hero_0003", HeroClass.Hunter, isStory: false, T0));
        return s;
    }

    private static Guid[] Team(GameState s) => s.Heroes.Select(h => h.Id).ToArray();

    /// <summary>Katın derinliğini yolla doldurur: kapıyı açacak kadar uzun bir sıradan sefer ve dönüşün toplanması.</summary>
    private static DateTimeOffset Reach(GameState s, string layer, DateTimeOffset at)
    {
        var order = Pack.Layers.Single(l => l.Id.Value == layer).Order;
        var minutes = (ExpeditionBalance.FullDepth + ExpeditionBalance.DepthPerMinute(order) - 1) / ExpeditionBalance.DepthPerMinute(order);
        var started = s.StartOrdinary(Pack, 0, Team(s), layer, Math.Max(GameState.MinOrdinaryMinutes, minutes), at);
        Assert.True(started.Accepted, started.Error.ToString());
        var back = at.AddMinutes(minutes);
        for (var t = at.AddHours(2); t < back; t = t.AddHours(2))
        {
            s.Sync(Pack, t); // çevrimdışı sınıra takılmasın diye arada bakılır
        }

        Assert.True(s.Collect(Pack, CollectKind.Ordinary, 0, back).Accepted);
        Assert.Equal(ExpeditionBalance.FullDepth, s.FloorOf(layer)!.Depth);
        return back;
    }

    /// <summary>Katın derinliğini kat ilerlemesi kuralıyla doldurur (testin kurulumu).</summary>
    private static void Fill(GameState s, string layer)
    {
        var floor = new FloorProgress(s.Account.Id, s.Generation!.Id, s.Generation.DescentNumber, layer);
        s.Floors.Add(floor);
        FloorRules.Advance(floor, ExpeditionBalance.FullDepth);
    }

    /// <summary>Oturumun otomatik oyuncuyla oynanmış girdi kaydı ve yeniden oynatmanın sonucu (istemcinin yaptığı).</summary>
    private static (string[] Log, BattleResult Result) AutoPlay(GameState s)
    {
        var session = s.Boss!;
        var seed = s.SeedOf(session);
        var initial = s.BattleOf(Pack, session);
        var log = AutoPlayer.Play(seed, initial);
        return (log.Select(i => i.ToString()).ToArray(), BattleReplay.Run(seed, initial, log).Result!);
    }

    private static readonly Lazy<ulong> WinningKol = new(() => FindKol(won: true));

    private static readonly Lazy<ulong> LosingKol = new(() => FindKol(won: false));

    /// <summary>İlk oturumunu otomatik oyuncunun kazandığı (ya da kaybettiği) ilk kol_seed (sabit arama: her koşuda aynı).</summary>
    private static ulong FindKol(bool won)
    {
        for (ulong kol = 1; kol < 500; kol++)
        {
            var s = NewGame(kol);
            var at = Reach(s, Layer, T0);
            Assert.True(s.StartBoss(Pack, Team(s), Layer, at).Accepted);
            if (AutoPlay(s).Result.Won == won)
            {
                return kol;
            }
        }

        throw new InvalidOperationException("Uygun kol_seed bulunamadı.");
    }

    /// <summary>Kapısı açık, oturumu açılmış oyun.</summary>
    private static (GameState State, DateTimeOffset At) Opened(ulong kol)
    {
        var s = NewGame(kol);
        var at = Reach(s, Layer, T0);
        var started = s.StartBoss(Pack, Team(s), Layer, at);
        Assert.True(started.Accepted, started.Error.ToString());
        return (s, at);
    }

    // ---- Kat ilerlemesi ----

    [Fact]
    public void Depth_ComesFromCollectedExpeditions_AndNextExpeditionStartsThere()
    {
        var s = NewGame(1);
        Assert.Null(s.FloorOf(Layer));
        Assert.True(s.StartOrdinary(Pack, 0, Team(s), Layer, 60, T0).Accepted);
        Assert.Null(s.FloorOf(Layer)); // süren sefer kata yazmaz; derinlik dönüşle gelir

        Assert.True(s.Collect(Pack, CollectKind.Ordinary, 0, T0.AddMinutes(60)).Accepted);
        var afterOne = 60 * ExpeditionBalance.DepthPerMinute(1);
        Assert.Equal(afterOne, s.FloorOf(Layer)!.Depth);

        // Sonraki sefer katın derinliğinden başlar, dönüşte yalnızca kazandığı eklenir; %100'de durur.
        Assert.True(s.StartOrdinary(Pack, 0, Team(s), Layer, 120, T0.AddMinutes(60)).Accepted);
        Assert.Equal(afterOne, s.ExpeditionIn(0)!.StartDepth);
        Assert.True(s.Collect(Pack, CollectKind.Ordinary, 0, T0.AddMinutes(180)).Accepted);
        Assert.Equal(ExpeditionBalance.FullDepth, s.FloorOf(Layer)!.Depth);
        Assert.Null(s.FloorOf(SecondLayer)); // başka katın ilerlemesi ayrı
    }

    // ---- Başlatma ----

    [Fact]
    public void Start_NeedsFullDepth()
    {
        var s = NewGame(1);
        Assert.Equal(GameActionError.DepthNotFull, s.StartBoss(Pack, Team(s), Layer, T0).Error);

        Assert.True(s.StartOrdinary(Pack, 0, Team(s), Layer, 60, T0).Accepted);
        Assert.True(s.Collect(Pack, CollectKind.Ordinary, 0, T0.AddMinutes(60)).Accepted);
        Assert.Equal(GameActionError.DepthNotFull, s.StartBoss(Pack, Team(s), Layer, T0.AddMinutes(60)).Error);
        Assert.Null(s.Boss);
    }

    [Fact]
    public void Start_FreezesTheTeam_AndCountsTheSession()
    {
        var (s, at) = Opened(1);
        var session = s.Boss!;
        var hero = s.Heroes[0];

        Assert.Equal(0, session.Number);
        Assert.Equal(1, s.FloorOf(Layer)!.BossSessionsStarted);
        Assert.Equal(at + BossSession.Lifetime, session.ExpiresAt);
        Assert.Equal(Team(s), session.Team.Select(m => m.HeroId));
        // boss_seed = H(descent, BOSS, kat_no, oturum_no) (F1-01).
        var descent = RootSeeds.KolFromStored(1).Gen(1).Descent(0);
        Assert.Equal(descent.Boss(1, 0), s.SeedOf(session));
        Assert.Equal(SeedHash.H(descent.Value, SeedTag.Boss, 1, 0), s.SeedOf(session).Value);

        // Oturum sonrası değişiklikler dondurulan takımı değiştirmez; zaten oturumdaki kahraman kilitli.
        HeroRules.RecordTrust(hero, new HeroTrust(5));
        Assert.Equal(0, session.Team[0].Trust);
        Assert.Equal(Fixed.One.Raw, session.DifficultyRaw);
        Assert.Equal(GameActionError.BossSessionOpen, s.StartBoss(Pack, Team(s), Layer, at).Error);
    }

    [Fact]
    public void Start_Rejections()
    {
        var s = NewGame(1);
        var at = Reach(s, Layer, T0);
        var team = Team(s);

        Assert.Equal(GameActionError.UnknownLayer, s.StartBoss(Pack, team, "kat_9999", at).Error);
        Assert.Equal(GameActionError.InvalidTeam, s.StartBoss(Pack, Array.Empty<Guid>(), Layer, at).Error);
        Assert.Equal(GameActionError.UnknownHero, s.StartBoss(Pack, new[] { Guid.NewGuid() }, Layer, at).Error);

        // Seferdeki kahraman: sonucu başlarken sabitlenen takıma bağlı.
        Assert.True(s.StartOrdinary(Pack, 0, new[] { team[2] }, Layer, 60, at).Accepted);
        var busy = s.StartBoss(Pack, team, Layer, at);
        Assert.Equal((GameActionError.HeroOnOrdinaryExpedition, team[2]), (busy.Error, busy.ConflictingHero));
        Assert.True(s.Collect(Pack, CollectKind.Ordinary, 0, at.AddMinutes(60)).Accepted);

        // Bekleyen ölüm kararı.
        HeroRules.Fall(s.Heroes[2], Layer);
        Assert.Equal(GameActionError.PendingDeathDecision, s.StartBoss(Pack, team.Take(2).ToArray(), Layer, at.AddMinutes(60)).Error);
        Assert.Null(s.Boss);
        Assert.Equal(0, s.FloorOf(Layer)!.BossSessionsStarted); // reddedilen başlatma sayılmaz
    }

    [Fact]
    public void Start_NeedsThePreviousFloorsBoss_AndABattleDefinition()
    {
        var (s, at) = Opened(WinningKol.Value);
        // Kat 2'nin derinliği dolu ama Kat 1'in boss'u henüz yenilmedi.
        var (log, result) = AutoPlay(s);
        Assert.True(s.AbandonBoss(Pack, s.Boss!.Id, at).Accepted);
        Fill(s, SecondLayer); // kuşamsız takım derin katta yenilir; derinlik kuralla doldurulur
        Assert.Equal(GameActionError.FloorLocked, s.StartBoss(Pack, Team(s), SecondLayer, at).Error);

        // Kat 1 yenilir (yeni oturum, yeni seed: kazanan kayıt artık başka); kazanılan bir oturum bul.
        for (var i = 0; i < 50 && s.FloorOf(Layer)!.BossDefeated == false; i++)
        {
            foreach (var hero in s.Heroes.Where(h => h.Status == HeroStatus.Wounded))
            {
                HeroRules.Recover(hero);
            }

            Assert.True(s.StartBoss(Pack, Team(s), Layer, at).Accepted);
            (log, result) = AutoPlay(s);
            Assert.True(s.SubmitBoss(Pack, s.Boss!.Id, log, result.Won, result.Hash, at).Accepted);
        }

        Assert.True(s.FloorOf(Layer)!.BossDefeated);
        Assert.Equal(GameActionError.BossAlreadyDefeated, s.StartBoss(Pack, Team(s), Layer, at).Error);
        // Kat 2'nin boss'unun savaş tanımı henüz yok (yalnızca Goldblack).
        Assert.Equal(GameActionError.BossNotAvailable, s.StartBoss(Pack, Team(s), SecondLayer, at).Error);
    }

    // ---- Doğrulama ve ödül ----

    [Fact]
    public void Submit_ReplayedVictory_WritesTheReward()
    {
        var (s, at) = Opened(WinningKol.Value);
        var session = s.Boss!;
        var embers = s.Generation!.Embers;
        var items = s.Items.Count;
        var (log, result) = AutoPlay(s);

        var outcome = s.SubmitBoss(Pack, session.Id, log, true, result.Hash, at.AddMinutes(5));

        Assert.True(outcome.Accepted);
        var r = outcome.Result!;
        Assert.Equal(BossSessionStatus.Won, r.Status);
        Assert.Equal(BossSessionStatus.Won, session.Status);
        Assert.Equal(result.Hash, session.ResultHash);
        Assert.Null(s.Boss);
        Assert.True(r.FloorCleared);
        Assert.True(s.FloorOf(Layer)!.BossDefeated);

        // Ödül Core'dan: kor = kat × taban × çarpan, ganimet sunucunun ganimet yaprağından.
        var expected = BossReward.Victory(Pack, Pack.Layers.Single(l => l.Id.Value == Layer),
            RootSeeds.KolFromStored(WinningKol.Value).Gen(1).Descent(0).BossLoot(1, 0), s.EmberMultiplier);
        Assert.Equal(expected.Embers, r.Embers);
        Assert.Equal(embers + expected.Embers, s.Generation.Embers);
        Assert.Equal(items + BattleBalance.VictoryLootItems, s.Items.Count);
        Assert.Equal(expected.Loot.Select(i => i.Id.Value), r.Items.Select(i => i.InstanceId));

        // Zafer güveni (Core: BossVictory) ve dönenlerin durumu Core'un kuralıyla: yalnızca yere serilenler yaralı.
        Assert.All(s.Heroes, h => Assert.Equal(1, h.Trust));
        foreach (var member in result.ReturningTeam)
        {
            var hero = s.Heroes.Single(h => h.ContentId == member.Hero.Value);
            Assert.Equal(member.IsInjured ? HeroStatus.Wounded : HeroStatus.Alive, hero.Status);
        }
    }

    [Fact]
    public void Submit_ReplayedDefeat_HeroesReturnInjured_NobodyDies()
    {
        var (s, at) = Opened(LosingKol.Value);
        var embers = s.Generation!.Embers;
        var (log, result) = AutoPlay(s);

        var r = s.SubmitBoss(Pack, s.Boss!.Id, log, false, result.Hash, at).Result!;

        Assert.Equal(BossSessionStatus.Lost, r.Status);
        Assert.False(r.FloorCleared);
        Assert.False(s.FloorOf(Layer)!.BossDefeated);
        Assert.Equal(embers, s.Generation.Embers);
        Assert.All(s.Heroes, h => Assert.Equal(HeroStatus.Wounded, h.Status));
        Assert.All(s.Heroes, h => Assert.Equal(0, h.Trust));
    }

    [Fact]
    public void Submit_OneChangedInput_IsRejected_WithTheStep()
    {
        var (s, at) = Opened(WinningKol.Value);
        var (log, result) = AutoPlay(s);
        var embers = s.Generation!.Embers;
        // Kayıttaki 3. girdinin sahibi değişir: sıra onda değil.
        var forged = log.ToArray();
        var parts = forged[2].Split(' ');
        var other = s.Boss!.Team.Select(m => m.ContentId).First(id => id != parts[0]);
        forged[2] = $"{other} {parts[1]} {parts[2]}";

        var r = s.SubmitBoss(Pack, s.Boss.Id, forged, true, result.Hash, at).Result!;

        Assert.Equal(BossSessionStatus.Rejected, r.Status);
        Assert.Equal("not_your_turn", r.Error);
        Assert.Equal(2, r.ErrorIndex);
        Assert.Equal(embers, s.Generation.Embers);
        Assert.False(s.FloorOf(Layer)!.BossDefeated);
        Assert.All(s.Heroes, h => Assert.Equal(HeroStatus.Wounded, h.Status)); // yenilgi sayılır
        Assert.Null(s.Boss);
    }

    [Fact]
    public void Submit_FabricatedVictoryOrHash_IsRejected()
    {
        // Kaybedilen savaşı "kazandım" diye bildirmek: kayıt geçerli ama sonuç tutmuyor.
        var (s, at) = Opened(LosingKol.Value);
        var (log, result) = AutoPlay(s);
        var lie = s.SubmitBoss(Pack, s.Boss!.Id, log, true, result.Hash, at).Result!;
        Assert.Equal((BossSessionStatus.Rejected, "result_mismatch", (int?)null), (lie.Status, lie.Error, lie.ErrorIndex));
        Assert.False(s.FloorOf(Layer)!.BossDefeated);

        // Kazanılan savaşın kaydıyla uydurma hash.
        var (w, wat) = Opened(WinningKol.Value);
        var (wlog, _) = AutoPlay(w);
        var fake = w.SubmitBoss(Pack, w.Boss!.Id, wlog, true, new string('0', 64), wat).Result!;
        Assert.Equal((BossSessionStatus.Rejected, "result_mismatch"), (fake.Status, fake.Error));
        Assert.Equal(0, fake.Embers);
        Assert.False(w.FloorOf(Layer)!.BossDefeated);

        // Boş ya da bozuk kayıt.
        var (e, eat) = Opened(WinningKol.Value);
        var empty = e.SubmitBoss(Pack, e.Boss!.Id, Array.Empty<string>(), true, new string('0', 64), eat).Result!;
        Assert.Equal(("incomplete_log", (int?)0), (empty.Error, empty.ErrorIndex));
        var (m, mat) = Opened(WinningKol.Value);
        var malformed = m.SubmitBoss(Pack, m.Boss!.Id, new[] { "hero_0001 Fly boss" }, true, "x", mat).Result!;
        Assert.Equal(("malformed_input", (int?)0), (malformed.Error, malformed.ErrorIndex));
    }

    [Fact]
    public void Submit_ToAnotherOrClosedSession_IsRejected()
    {
        var (s, at) = Opened(WinningKol.Value);
        var id = s.Boss!.Id;
        var (log, result) = AutoPlay(s);

        Assert.Equal(GameActionError.BossSessionNotOpen, s.SubmitBoss(Pack, Guid.NewGuid(), log, true, result.Hash, at).Error);
        Assert.True(s.SubmitBoss(Pack, id, log, true, result.Hash, at).Accepted);
        Assert.Equal(GameActionError.BossSessionNotOpen, s.SubmitBoss(Pack, id, log, true, result.Hash, at).Error);
        Assert.Equal(GameActionError.BossSessionNotOpen, s.AbandonBoss(Pack, id, at).Error);
    }

    // ---- Bırakma, süre dolumu, kilit ----

    [Fact]
    public void AbandonAndExpiry_CountAsDefeat_AndTheNextSessionGetsANewSeed()
    {
        var (s, at) = Opened(1);
        var first = s.Boss!;
        var r = s.AbandonBoss(Pack, first.Id, at).Result!;
        Assert.Equal(BossSessionStatus.Abandoned, first.Status);
        Assert.Equal(BossSessionStatus.Abandoned, r.Status);
        Assert.All(s.Heroes, h => Assert.Equal(HeroStatus.Wounded, h.Status));

        Assert.True(s.StartBoss(Pack, Team(s), Layer, at).Accepted);
        var second = s.Boss!;
        Assert.Equal(1, second.Number);
        Assert.NotEqual(s.SeedOf(first), s.SeedOf(second));

        // 24 saat dolmadan açık; dolunca bir sonraki süre işlemede yenilgi olarak kapanır.
        s.Sync(Pack, second.ExpiresAt.AddSeconds(-1));
        Assert.Same(second, s.Boss);
        s.Sync(Pack, second.ExpiresAt);
        Assert.Null(s.Boss);
        Assert.Equal(BossSessionStatus.Expired, second.Status);
        Assert.Equal(GameActionError.BossSessionExpired, s.SubmitBoss(Pack, second.Id, Array.Empty<string>(), true, "x", second.ExpiresAt).Error);

        Assert.True(s.StartBoss(Pack, Team(s), Layer, second.ExpiresAt).Accepted);
        Assert.Equal(2, s.Boss!.Number);
        Assert.Equal(3, s.FloorOf(Layer)!.BossSessionsStarted);
    }

    [Fact]
    public void HeroInBossSession_CannotGoOnExpeditions_OrChangeGear()
    {
        var (s, at) = Opened(1);
        var hero = s.Heroes[0];
        var generator = new ItemGenerator(Pack);
        var rng = new XorShift128Plus(9);
        var weapon = Enumerable.Range(0, 1000).Select(_ => generator.Generate(Pack.Layers[0], rng)).First(i => i.Slot == ItemSlot.Weapon);
        var stored = new InventoryItem(Guid.NewGuid(), s.Account.Id, s.Generation!.Id, weapon, at);
        s.Items.Add(stored);

        var ordinary = s.StartOrdinary(Pack, 0, new[] { hero.Id }, Layer, 60, at);
        Assert.Equal((GameActionError.HeroInBossBattle, (Guid?)hero.Id), (ordinary.Error, ordinary.ConflictingHero));
        Assert.Equal(GameActionError.HeroInBossBattle, s.StartDeep(Pack, new[] { hero.Id }, Layer, Domain.Game.Expeditions.DeepTelling.Truth, at).Error);
        Assert.Equal(GameActionError.HeroInBossBattle, s.Equip(Pack, stored.Id, hero.Id, ItemSlot.Weapon, at).Error);

        Assert.True(s.AbandonBoss(Pack, s.Boss!.Id, at).Accepted);
        Assert.True(s.Equip(Pack, stored.Id, hero.Id, ItemSlot.Weapon, at).Error == GameActionError.None);
    }
}
