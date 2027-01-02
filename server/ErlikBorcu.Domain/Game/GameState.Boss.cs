using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Trust;
using ErlikBorcu.Domain.Game.Expeditions;
using ErlikBorcu.Domain.Game.Rules;

namespace ErlikBorcu.Domain.Game;

/// <summary>
/// Kapanan boss oturumunun sonucu: durum, (reddedildiyse) sebep ve kaydın bozulduğu adım, yeniden oynatmanın hash'i,
/// ödül (yalnızca zaferde: kor, yeni eşyalar, kat ilerlemesi) ve dönen kahramanların durumu.
/// </summary>
public sealed record BossResult(Guid SessionId, BossSessionStatus Status, string? Error, int? ErrorIndex, string? Hash, long Embers,
    IReadOnlyList<InventoryItem> Items, IReadOnlyList<HeroReturn> Returned, bool FloorCleared);

/// <summary>Boss eyleminin sonucu; reddedildiyse sebep ve (varsa) çakışan kahraman.</summary>
public sealed record BossOutcome(GameActionError Error, Guid? ConflictingHero = null, BossResult? Result = null)
{
    public bool Accepted => Error == GameActionError.None;
}

public sealed partial class GameState
{
    /// <summary>Hesabın açık boss oturumu (en fazla bir).</summary>
    public BossSession? Boss { get; private set; }

    /// <summary>Açık kuşağın bu inişteki kat ilerlemeleri.</summary>
    public List<FloorProgress> Floors { get; } = new();

    /// <summary>En son kapanan oturum (süresi dolana gönderim ve bırakma bunu ayrı bir hatayla öğrenir).</summary>
    private BossSession? _lastClosed;

    public FloorProgress? FloorOf(string layerId) =>
        Floors.SingleOrDefault(f => f.LayerId == layerId && f.DescentNumber == Generation!.DescentNumber);

    /// <summary>Açık oturumun boss_seed yaprağı: H(descent, BOSS, kat_no, oturum_no). İstemciye giden tek seed.</summary>
    public BossSeed SeedOf(BossSession session) =>
        CoreState.Descent(Account.Kol, Generation!.Number, session.DescentNumber).Boss((ulong)session.Floor, (ulong)session.Number);

    /// <summary>Oturumun savaşının başlangıç durumu: dondurulan takım ve zorluk (Core: <see cref="BattleState.Create"/>).</summary>
    public BattleState BattleOf(ContentPack pack, BossSession session) =>
        BattleState.Create(BattleBalance.For(CoreState.Layer(pack, session.LayerId).Boss), session.Team.Select(m => CoreState.Member(pack, m)),
            Fixed.FromRaw(session.DifficultyRaw));

    /// <summary>
    /// Boss oturumunu açar (POST /boss/start). Kapı kanondaki gibi derinlik %100 olunca açıktır; enerji yoktur.
    /// Reddedilir: oturum zaten açık, bekleyen ölüm kararı var, kat ilerlemesi yetmiyor (derinlik, önceki katın boss'u),
    /// katın boss'u zaten yenildi ya da savaş tanımı yok, kahraman seferde ya da karar bekliyor. Takım (stat, yaralılık,
    /// kuşam, güven) şimdi dondurulur ve oturum_no bir artar: başlatılan her oturum sayılır, yenisi yeni seed alır.
    /// </summary>
    public BossOutcome StartBoss(ContentPack pack, IReadOnlyList<Guid> heroIds, string layerId, DateTimeOffset now)
    {
        if (!IsStarted)
        {
            return new BossOutcome(GameActionError.NotStarted);
        }

        if (IntroBlocks() is { } intro)
        {
            return new BossOutcome(intro);
        }

        Sync(pack, now);
        var generation = Generation!;
        if (!LayerExists(pack, layerId))
        {
            return new BossOutcome(GameActionError.UnknownLayer);
        }

        var team = Team(heroIds, out var teamError);
        if (team == null)
        {
            return new BossOutcome(teamError);
        }

        if (Boss != null)
        {
            return new BossOutcome(GameActionError.BossSessionOpen);
        }

        if (HasPendingDeathDecision)
        {
            return new BossOutcome(GameActionError.PendingDeathDecision);
        }

        foreach (var hero in team)
        {
            if (Busy(hero.Id) is { } busy)
            {
                return new BossOutcome(busy, hero.Id);
            }
        }

        var layer = CoreState.Layer(pack, layerId);
        // Önceki kat: paketteki daha küçük sıralı katların en büyüğü; onun boss'u yenilmeden bu katın kapısı açılmaz.
        if (pack.Layers.Where(l => l.Order < layer.Order).OrderByDescending(l => l.Order).FirstOrDefault() is { } previous &&
            FloorOf(previous.Id.Value)?.BossDefeated != true)
        {
            return new BossOutcome(GameActionError.FloorLocked);
        }

        var floor = FloorOf(layerId);
        if (floor == null || !Depth.FromBasisPoints(floor.Depth).IsFull)
        {
            return new BossOutcome(GameActionError.DepthNotFull);
        }

        if (floor.BossDefeated)
        {
            return new BossOutcome(GameActionError.BossAlreadyDefeated);
        }

        if (!BattleBalance.HasDefinition(layer.Boss))
        {
            return new BossOutcome(GameActionError.BossNotAvailable);
        }

        var floor3Refused = StoryChoices.Any(c => c.Choice == StoryChoiceId.Floor3 && c.Outcome == StoryOutcomes.Floor3Refusal);
        var session = new BossSession(Guid.NewGuid(), Account.Id, generation.Id, generation.DescentNumber, layerId, layer.Order,
            layer.Boss.Id.Value, floor.NextBossSession(), BattleBalance.Difficulty(layer.Order, floor3Refused).Raw,
            team.Select(h => Snapshot(h, h.Trust)).ToArray(), now);
        Boss = session;
        _added.Add(session);
        OpenConfrontation(pack, layer.Boss, session, now);
        return new BossOutcome(GameActionError.None);
    }

    /// <summary>
    /// Girdi kaydını doğrular (POST /boss/submit). Sunucu kaydı sabitlenen takım ve oturumun boss_seed'iyle Core'un
    /// <see cref="BattleReplay"/>'iyle yeniden oynatır; istemcinin bildirdiği sonuç ve hash, yeniden oynatmanınkiyle
    /// aynı olmalıdır. Kayıt geçersizse ya da sonuç/hash tutmazsa ödül yoktur: oturum yenilgi olarak kapanır, sebep ve
    /// kaydın bozulduğu adım döner. Zaferde kor, ganimet (sunucunun ganimet yaprağından) ve kat ilerlemesi yazılır,
    /// takım Core'un zafer güveni olayını alır. Dönenler Core'un kuralıyla yaralı ya da sağlamdır; kimse ölmez.
    /// </summary>
    /// <param name="log">Girdi kaydı, satır satır (Core: <see cref="BattleLog"/>; ör. <c>hero_0001 Skill hero_0002</c>).</param>
    public BossOutcome SubmitBoss(ContentPack pack, Guid sessionId, IReadOnlyList<string> log, bool claimedVictory, string claimedHash,
        DateTimeOffset now)
    {
        if (!IsStarted)
        {
            return new BossOutcome(GameActionError.NotStarted);
        }

        if (IntroBlocks() is { } intro)
        {
            return new BossOutcome(intro);
        }

        Sync(pack, now);
        if (OpenSession(sessionId) is { } error)
        {
            return new BossOutcome(error);
        }

        var session = Boss!;
        var inputs = new List<TurnInput>();
        for (var i = 0; i < log.Count; i++)
        {
            try
            {
                inputs.Add(BattleLog.ParseLine(log[i], i));
            }
            catch (BattleInputException e)
            {
                return Reject(session, e.Error, i, null, now);
            }
        }

        var replay = BattleReplay.Run(SeedOf(session), BattleOf(pack, session), inputs);
        if (!replay.IsValid)
        {
            return Reject(session, replay.Error, replay.ErrorIndex, null, now);
        }

        var result = replay.Result!;
        if (result.Won != claimedVictory || !string.Equals(result.Hash, claimedHash, StringComparison.Ordinal))
        {
            return Reject(session, null, null, result.Hash, now);
        }

        var returned = Return(session.Team, result.ReturningTeam);
        if (!result.Won)
        {
            session.Close(BossSessionStatus.Lost, now, result.Hash);
            Closing(session);
            return Closed(session, returned);
        }

        var generation = Generation!;
        var layer = CoreState.Layer(pack, session.LayerId);
        var reward = BossReward.Victory(pack, layer,
            CoreState.Descent(Account.Kol, generation.Number, session.DescentNumber).BossLoot((ulong)session.Floor, (ulong)session.Number),
            EmberMultiplier);
        var items = AddLoot(reward.Loot, now);
        GainEmbers(generation, reward.Embers, EmberSource.BossVictory);
        foreach (var member in session.Team)
        {
            var hero = Heroes.Single(h => h.Id == member.HeroId);
            HeroRules.RecordTrust(hero, new HeroTrust(hero.Trust).Apply(HeroTrustEvent.BossVictory));
        }

        FloorRules.DefeatBoss(FloorOf(session.LayerId)!);
        session.Close(BossSessionStatus.Won, now, result.Hash);
        Closing(session);
        return new BossOutcome(GameActionError.None,
            Result: new BossResult(session.Id, session.Status, null, null, result.Hash, reward.Embers, items, returned, true));
    }

    /// <summary>Oturumu bırakır (POST /boss/abandon): yenilgi sayılır, takım yaralı döner, ödül yok.</summary>
    public BossOutcome AbandonBoss(ContentPack pack, Guid sessionId, DateTimeOffset now)
    {
        if (!IsStarted)
        {
            return new BossOutcome(GameActionError.NotStarted);
        }

        if (IntroBlocks() is { } intro)
        {
            return new BossOutcome(intro);
        }

        Sync(pack, now);
        if (OpenSession(sessionId) is { } error)
        {
            return new BossOutcome(error);
        }

        var session = Boss!;
        session.Close(BossSessionStatus.Abandoned, now);
        Closing(session);
        return Closed(session, WoundTeam(session));
    }

    /// <summary>Süresi dolan açık oturumu yenilgi olarak kapatır (her eylemin süre işlemesinde).</summary>
    /// <summary>
    /// Süresi dolmuş açık oturumu kapatır (zamanlanmış temizlik, F2-08). Sonuç tembel kapanışla (<see cref="Sync"/>) aynıdır:
    /// oturum Expired, takım yaralı. Başka hiçbir şeyi işlemez (kuyruk, gün). Kapattıysa true.
    /// </summary>
    public bool CloseExpiredBossSession(DateTimeOffset now)
    {
        var open = Boss;
        ExpireBossSession(now);
        return open != null && Boss == null;
    }

    private void ExpireBossSession(DateTimeOffset now)
    {
        if (Boss is not { } session || now < session.ExpiresAt)
        {
            return;
        }

        session.Close(BossSessionStatus.Expired, now);
        WoundTeam(session);
        Closing(session);
    }

    private GameActionError? OpenSession(Guid sessionId)
    {
        if (Boss?.Id == sessionId)
        {
            return null;
        }

        return _lastClosed?.Id == sessionId && _lastClosed.Status == BossSessionStatus.Expired
            ? GameActionError.BossSessionExpired
            : GameActionError.BossSessionNotOpen;
    }

    /// <summary>Kapanan oturum açık oturum olmaktan çıkar.</summary>
    private void Closing(BossSession session)
    {
        _lastClosed = session;
        Boss = null;
    }

    /// <summary>Kayıt geçersiz (<paramref name="error"/>, adım) ya da sonuç/hash tutmadı (<paramref name="hash"/>): ödül yok, yenilgi.</summary>
    private BossOutcome Reject(BossSession session, BattleInputError? error, int? index, string? hash, DateTimeOffset now)
    {
        var code = error is { } e ? Snake(e.ToString()) : "result_mismatch";
        session.Close(BossSessionStatus.Rejected, now, hash, code, error == null ? null : index);
        Closing(session);
        return Closed(session, WoundTeam(session));
    }

    private static BossOutcome Closed(BossSession session, IReadOnlyList<HeroReturn> returned) =>
        new(GameActionError.None, Result: new BossResult(session.Id, session.Status, session.Error, session.ErrorIndex, session.ResultHash, 0,
            Array.Empty<InventoryItem>(), returned, false));

    /// <summary>Doğrulanmış savaş olmadan biten oturum (bırakma, süre dolumu, ret): Core'un yenilgi kuralı gibi herkes yaralı.</summary>
    private List<HeroReturn> WoundTeam(BossSession session)
    {
        var result = new List<HeroReturn>();
        foreach (var member in session.Team)
        {
            var hero = Heroes.Single(h => h.Id == member.HeroId);
            if (!hero.IsGone)
            {
                HeroRules.Wound(hero);
            }

            result.Add(new HeroReturn(hero.Id, hero.Status));
        }

        return result;
    }

    /// <summary>Dönen seferin kazandığı derinliği katın ilerlemesine ekler (satır yoksa açar).</summary>
    private void CreditDepth(string layerId, int startDepth, int endDepth)
    {
        var floor = FloorOf(layerId);
        if (floor == null)
        {
            var generation = Generation!;
            floor = new FloorProgress(Account.Id, generation.Id, generation.DescentNumber, layerId);
            Floors.Add(floor);
            _added.Add(floor);
        }

        FloorRules.Advance(floor, Math.Max(0, endDepth - startDepth));
    }

    /// <summary>Yeni seferin başlangıç derinliği: katın bu inişteki ilerlemesi.</summary>
    private int StartDepthOf(string layerId) => FloorOf(layerId)?.Depth ?? 0;

    private bool InBossBattle(Guid heroId) => Boss?.Team.Any(m => m.HeroId == heroId) == true;

    private static string Snake(string pascal) => string.Concat(pascal.Select((c, i) =>
        char.IsUpper(c) ? (i > 0 ? "_" : "") + char.ToLowerInvariant(c) : c.ToString()));
}
