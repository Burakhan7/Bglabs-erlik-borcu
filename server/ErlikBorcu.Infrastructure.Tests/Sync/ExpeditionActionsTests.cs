using System.Text.Json;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Domain.Accounts;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;
using ErlikBorcu.Domain.Game.Rules;
using ErlikBorcu.Domain.Seeds;

namespace ErlikBorcu.Infrastructure.Tests.Sync;

/// <summary>
/// Sefer eylemleri (veritabanısız, sahte saat): derin sefer yuvası, gerçek/yalan, dönüş, ölüm kararı, kor çarpanı.
/// Uç noktalar, yinelenen istek ve eşzamanlılık Api.Tests › ExpeditionApiTests'te.
/// </summary>
public class ExpeditionActionsTests
{
    private static readonly DateTimeOffset T0 = SyncScenario.DayStart.AddMinutes(10);

    private static string Layer => SyncScenario.FirstLayer;

    private static GameState NewGame(ulong kol = 77)
    {
        var state = new GameState(new Account(Guid.NewGuid(), T0, RootSeeds.KolFromStored(kol)), new GameRecords());
        state.Sync(SyncScenario.Pack, T0, SyncScenario.Heir);
        return state;
    }

    private static Hero HeroAt(GameState s, int i) => s.Heroes[i];

    /// <summary>Derin seferi kahramanı öldüren ilk kol_seed (tek zar %6): toplanmış ve kararı bekleyen hal.</summary>
    private static (GameState State, Hero Fallen) Death()
    {
        for (ulong kol = 1; kol < 2000; kol++)
        {
            var s = NewGame(kol);
            Assert.True(s.StartDeep(SyncScenario.Pack, HeroAt(s, 0).Id, Layer, DeepTelling.Truth, T0).Accepted);
            var collected = s.Collect(SyncScenario.Pack, CollectKind.Deep, null, T0.AddMinutes(DeepRules.DurationMinutes));
            Assert.True(collected.Accepted);
            if (collected.Fallen is { } id)
            {
                return (s, s.Heroes.Single(h => h.Id == id));
            }
        }

        throw new InvalidOperationException("Ölen derin sefer bulunamadı.");
    }

    [Fact]
    public void FirstGeneration_OpensWithBaseRoster()
    {
        var s = NewGame();
        Assert.Equal(SyncScenario.Pack.Heroes.Count, s.Heroes.Count);
        Assert.All(s.Heroes, h => Assert.Equal(HeroStatus.Alive, h.Status));
    }

    [Fact]
    public void Ordinary_StartsAndRejectsSecondInSameQueue()
    {
        var s = NewGame();
        Assert.True(s.StartOrdinary(SyncScenario.Pack, 0, new[] { HeroAt(s, 0).Id }, Layer, 120, T0).Accepted);
        Assert.Equal(GameActionError.QueueBusy, s.StartOrdinary(SyncScenario.Pack, 0, new[] { HeroAt(s, 1).Id }, Layer, 120, T0).Error);
    }

    [Theory]
    [InlineData(29, GameActionError.InvalidDuration)]
    [InlineData(1441, GameActionError.InvalidDuration)]
    public void Ordinary_RejectsDurationOutsideTheBounds(int minutes, GameActionError error)
    {
        var s = NewGame();
        Assert.Equal(error, s.StartOrdinary(SyncScenario.Pack, 0, new[] { HeroAt(s, 0).Id }, Layer, minutes, T0).Error);
    }

    [Fact]
    public void Ordinary_RejectsBadTeamAndUnknownLayer()
    {
        var s = NewGame();
        var id = HeroAt(s, 0).Id;
        Assert.Equal(GameActionError.InvalidTeam, s.StartOrdinary(SyncScenario.Pack, 0, Array.Empty<Guid>(), Layer, 120, T0).Error);
        Assert.Equal(GameActionError.InvalidTeam, s.StartOrdinary(SyncScenario.Pack, 0, new[] { id, id }, Layer, 120, T0).Error);
        Assert.Equal(GameActionError.UnknownHero, s.StartOrdinary(SyncScenario.Pack, 0, new[] { Guid.NewGuid() }, Layer, 120, T0).Error);
        Assert.Equal(GameActionError.UnknownLayer, s.StartOrdinary(SyncScenario.Pack, 0, new[] { id }, "kat_0999", 120, T0).Error);
        Assert.Equal(GameActionError.UnknownLayer, s.StartOrdinary(SyncScenario.Pack, 0, new[] { id }, "not a layer", 120, T0).Error);
        Assert.Equal(GameActionError.UnknownQueue, s.StartOrdinary(SyncScenario.Pack, 5, new[] { id }, Layer, 120, T0).Error);
    }

    [Fact]
    public void Deep_SecondDeepAtOnce_IsRejected()
    {
        var s = NewGame();
        Assert.True(s.StartDeep(SyncScenario.Pack, HeroAt(s, 0).Id, Layer, DeepTelling.Truth, T0).Accepted);

        var second = s.StartDeep(SyncScenario.Pack, HeroAt(s, 1).Id, Layer, DeepTelling.Truth, T0.AddMinutes(5));
        Assert.Equal(GameActionError.DeepSlotOccupied, second.Error);

        // Bitmiş ama toplanmamış sefer de yuvayı tutar.
        Assert.Equal(GameActionError.DeepSlotOccupied,
            s.StartDeep(SyncScenario.Pack, HeroAt(s, 1).Id, Layer, DeepTelling.Truth, T0.AddMinutes(500)).Error);
    }

    [Fact]
    public void Deep_HeroAlreadyOnOrdinary_IsRejected()
    {
        var s = NewGame();
        var hero = HeroAt(s, 0);
        Assert.True(s.StartOrdinary(SyncScenario.Pack, 0, new[] { hero.Id }, Layer, 600, T0).Accepted);

        var deep = s.StartDeep(SyncScenario.Pack, hero.Id, Layer, DeepTelling.Lie, T0);
        Assert.Equal(GameActionError.HeroOnOrdinaryExpedition, deep.Error);
        Assert.Equal(hero.Id, deep.ConflictingHero);
        // Reddedilen derin seferde yalan da güven de yazılmaz.
        Assert.Equal((20, 0, 0), (s.Karalik!.Value, hero.Trust, s.Stats!.Lies));
    }

    [Fact]
    public void Deep_LieAddsTwoBlackening_TruthNone()
    {
        var truth = NewGame();
        var lie = NewGame();
        Assert.True(truth.StartDeep(SyncScenario.Pack, HeroAt(truth, 0).Id, Layer, DeepTelling.Truth, T0).Accepted);
        Assert.True(lie.StartDeep(SyncScenario.Pack, HeroAt(lie, 0).Id, Layer, DeepTelling.Lie, T0).Accepted);

        Assert.Equal(20, truth.Karalik!.Value);
        Assert.Equal(22, lie.Karalik!.Value);
        Assert.Equal((0, 1), (truth.Stats!.Lies, lie.Stats!.Lies));
        // Güven: gerçek +1, yalan −1 (0'ın altına inmez). Plan söylenenden sonraki güvenle kuruldu.
        Assert.Equal((1, 0), (HeroAt(truth, 0).Trust, HeroAt(lie, 0).Trust));
        Assert.Equal(1, truth.Deep!.Team.Single().Trust);
        var entry = Assert.Single(lie.Added.OfType<KaralikLogEntry>());
        Assert.Equal(ErlikBorcu.Core.Lineage.BlackeningEvent.LieToHero, entry.Event);
    }

    [Fact]
    public void Collect_BeforeTheEnd_IsRejected()
    {
        var s = NewGame();
        Assert.True(s.StartDeep(SyncScenario.Pack, HeroAt(s, 0).Id, Layer, DeepTelling.Truth, T0).Accepted);
        Assert.Equal(GameActionError.NotFinished, s.Collect(SyncScenario.Pack, CollectKind.Deep, null, T0.AddMinutes(119)).Error);
        Assert.Equal(GameActionError.NothingToCollect, s.Collect(SyncScenario.Pack, CollectKind.Ordinary, 0, T0).Error);
    }

    [Fact]
    public void Collect_Ordinary_GivesItemsWithOpaqueIdsAndEmbers()
    {
        var s = NewGame();
        Assert.True(s.StartOrdinary(SyncScenario.Pack, 0, s.Heroes.Select(h => h.Id).ToArray(), Layer, 600, T0).Accepted);
        s.Sync(SyncScenario.Pack, T0.AddMinutes(600));
        var preview = s.ExpeditionIn(0)!;

        var collected = s.Collect(SyncScenario.Pack, CollectKind.Ordinary, 0, T0.AddMinutes(600));

        Assert.True(collected.Accepted);
        Assert.Equal(preview.Loot.Count, collected.Items.Count);
        Assert.NotEmpty(collected.Items);
        Assert.Equal(preview.Embers, s.Generation!.Embers);
        Assert.Equal(preview.Loot.Select(l => l.InstanceId), collected.Items.Select(i => i.InstanceId));
        // Opak kimlik RNG'den bağımsız: rastgele UUID, instance_id'den türemez.
        Assert.All(collected.Items, i => Assert.Equal('4', i.Id.ToString()[14]));
        Assert.Equal(collected.Items.Count, collected.Items.Select(i => i.Id).Distinct().Count());
        Assert.Null(s.ExpeditionIn(0));
        Assert.Contains(preview, s.Removed);
        Assert.All(collected.Returned, r => Assert.Equal(HeroStatus.Alive, r.Status));
    }

    [Fact]
    public void Collect_SameSeedSameInput_SameReturn()
    {
        string Run()
        {
            var s = NewGame(kol: 4242);
            Assert.True(s.StartOrdinary(SyncScenario.Pack, 0, new[] { HeroAt(s, 0).Id }, Layer, 300, T0).Accepted);
            Assert.True(s.StartDeep(SyncScenario.Pack, HeroAt(s, 1).Id, Layer, DeepTelling.Lie, T0).Accepted);
            var ordinary = s.Collect(SyncScenario.Pack, CollectKind.Ordinary, 0, T0.AddMinutes(300));
            var deep = s.Collect(SyncScenario.Pack, CollectKind.Deep, null, T0.AddMinutes(300));
            return JsonSerializer.Serialize(new[] { ordinary, deep }.Select(c => new
            {
                c.Defeated, c.Embers, Items = c.Items.Select(ItemSnapshot.From), Returned = c.Returned.Select(r => r.Status), Fallen = c.Fallen.HasValue,
            }));
        }

        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void Collect_DefeatedOrdinary_WoundsButKillsNoOne()
    {
        // En derin kat, kuşamsız tek kahraman: yenilir.
        var s = NewGame();
        var deepest = SyncScenario.Pack.Layers.OrderBy(l => l.Order).Last().Id.Value;
        var hero = HeroAt(s, 0);
        Assert.True(s.StartOrdinary(SyncScenario.Pack, 0, new[] { hero.Id }, deepest, 1440, T0).Accepted);
        Assert.True(s.ExpeditionIn(0)!.EndsInDefeat);

        var collected = s.Collect(SyncScenario.Pack, CollectKind.Ordinary, 0, T0.AddMinutes(1440));

        Assert.True(collected.Defeated);
        Assert.Null(collected.Fallen);
        Assert.Equal(HeroStatus.Wounded, hero.Status);

        // Yaralı kahraman beklemez: hemen yeniden sefere çıkar (Core %20 zayıf işler), sağlam dönerse iyileşir.
        Assert.True(s.StartOrdinary(SyncScenario.Pack, 0, new[] { hero.Id }, Layer, 60, T0.AddMinutes(1440)).Accepted);
        Assert.True(s.ExpeditionIn(0)!.Team.Single().Injured);
    }

    [Fact]
    public void Death_LocksNewDeep_ButNotOrdinary()
    {
        var (s, fallen) = Death();
        var other = s.Heroes.First(h => h.Id != fallen.Id);

        Assert.Equal(HeroStatus.Fallen, fallen.Status);
        Assert.Equal(Layer, fallen.FallenLayerId);
        Assert.Empty(s.Heroes.Where(h => h.Status == HeroStatus.Fallen && h.Id != fallen.Id));
        Assert.True(s.HasPendingDeathDecision);
        var now = T0.AddMinutes(200);
        Assert.Equal(GameActionError.PendingDeathDecision, s.StartDeep(SyncScenario.Pack, other.Id, Layer, DeepTelling.Truth, now).Error);
        Assert.Equal(GameActionError.HeroAwaitingDeathDecision, s.StartOrdinary(SyncScenario.Pack, 0, new[] { fallen.Id }, Layer, 60, now).Error);
        Assert.True(s.StartOrdinary(SyncScenario.Pack, 0, new[] { other.Id }, Layer, 60, now).Accepted);
    }

    [Fact]
    public void Bury_MinusThree_StoneAndUnlocks()
    {
        var (s, fallen) = Death();

        Assert.True(s.DecideDeath(SyncScenario.Pack, fallen.Id, DeathDecision.Bury, T0.AddMinutes(200)).Accepted);

        Assert.Equal(17, s.Karalik!.Value);
        Assert.Equal(HeroStatus.Buried, fallen.Status);
        var stone = Assert.Single(s.Added.OfType<GraveyardEntry>());
        Assert.Equal((fallen.Id, 1, ErlikBorcu.Core.Lineage.MemoryStone.BonusPermille), (stone.HeroId, stone.DeathLayer, stone.MemoryBonusPermille));
        Assert.Equal((1, 0), (s.Stats!.HeroesBuried, s.Stats.HeroesMelted));
        Assert.False(s.HasPendingDeathDecision);
        Assert.True(s.StartDeep(SyncScenario.Pack, s.Heroes.First(h => !h.IsGone).Id, Layer, DeepTelling.Truth, T0.AddMinutes(201)).Accepted);
    }

    [Fact]
    public void Melt_PlusFour_AndUnlocks()
    {
        var (s, fallen) = Death();

        Assert.True(s.DecideDeath(SyncScenario.Pack, fallen.Id, DeathDecision.Melt, T0.AddMinutes(200)).Accepted);

        Assert.Equal(24, s.Karalik!.Value);
        Assert.Equal(HeroStatus.Melted, fallen.Status);
        Assert.Empty(s.Added.OfType<GraveyardEntry>());
        Assert.Equal((0, 1), (s.Stats!.HeroesBuried, s.Stats.HeroesMelted));
        Assert.False(s.HasPendingDeathDecision);
    }

    [Fact]
    public void Decision_OnlyForTheFallen_AndOnlyOnce()
    {
        var (s, fallen) = Death();
        var alive = s.Heroes.First(h => h.Id != fallen.Id);

        Assert.Equal(GameActionError.NotFallen, s.DecideDeath(SyncScenario.Pack, alive.Id, DeathDecision.Bury, T0.AddMinutes(200)).Error);
        Assert.True(s.DecideDeath(SyncScenario.Pack, fallen.Id, DeathDecision.Bury, T0.AddMinutes(200)).Accepted);
        Assert.Equal(GameActionError.NotFallen, s.DecideDeath(SyncScenario.Pack, fallen.Id, DeathDecision.Melt, T0.AddMinutes(201)).Error);
    }

    [Fact]
    public void EmberMultiplier_Floor3RefusalUntilFloor6_FromCore()
    {
        var s = NewGame();
        Assert.Equal(EmberGain.Multiplier(0, false).Raw, s.EmberMultiplier.Raw);

        s.StoryChoices.Add(StoryRules.Choose(s.Generation!, s.StoryChoices, StoryChoiceId.Floor3, StoryOutcomes.Floor3Refusal, T0));
        Assert.True(s.Floor3RefusalActive);
        Assert.Equal(EmberGain.Multiplier(0, true).Raw, s.EmberMultiplier.Raw);
        Assert.True(s.StartOrdinary(SyncScenario.Pack, 0, new[] { HeroAt(s, 0).Id }, Layer, 600, T0).Accepted);
        Assert.Equal(850_000, s.ExpeditionIn(0)!.EmberMultiplierRaw);

        s.StoryChoices.Add(StoryRules.Choose(s.Generation!, s.StoryChoices, StoryChoiceId.Floor6, "kabul", T0));
        Assert.False(s.Floor3RefusalActive);
        Assert.Equal(1_000_000, s.EmberMultiplier.Raw);
    }

    [Fact]
    public void EmberMultiplier_ScalesTheCollectedEmbers()
    {
        long Embers(bool refused)
        {
            var s = NewGame(kol: 9);
            if (refused)
            {
                s.StoryChoices.Add(StoryRules.Choose(s.Generation!, s.StoryChoices, StoryChoiceId.Floor3, StoryOutcomes.Floor3Refusal, T0));
            }

            Assert.True(s.StartOrdinary(SyncScenario.Pack, 0, s.Heroes.Select(h => h.Id).ToArray(), Layer, 600, T0).Accepted);
            return s.Collect(SyncScenario.Pack, CollectKind.Ordinary, 0, T0.AddMinutes(600)).Embers;
        }

        var plain = Embers(false);
        var refused = Embers(true);
        Assert.True(plain > 0);
        // Kor dakika başına yuvarlanır (Core); toplam ×0,85'e yakın ama birebir değil.
        Assert.InRange(refused, plain * 80 / 100, plain * 90 / 100);
    }

    [Fact]
    public void BlackeningHistory_MismatchStopsTheAction()
    {
        var s = NewGame();
        ErlikBorcu.Domain.Game.Rules.KaralikRules.Record(s.Karalik!, s.Generation!,
            ErlikBorcu.Core.Lineage.Blackening.FirstGeneration().Apply(ErlikBorcu.Core.Lineage.BlackeningOccurrence.Floor6Bargain, out _), T0);

        // Satır 35'e çıktı ama günlük (_karalikLog) bunu bilmiyor: yeniden kurulan durum tutmaz, eylem durur.
        Assert.Throws<InvalidOperationException>(() => s.StartDeep(SyncScenario.Pack, HeroAt(s, 0).Id, Layer, DeepTelling.Lie, T0));
    }
}
