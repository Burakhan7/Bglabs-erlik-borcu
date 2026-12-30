using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Trust;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Rules;
using Hero = ErlikBorcu.Domain.Game.Hero;

namespace ErlikBorcu.Infrastructure.Tests;

/// <summary>Korunan alanların tek yazma yolu (Domain.Game.Rules); veritabanı yok.</summary>
public class GameRulesTests
{
    private static readonly DateTimeOffset Now = TestWorld.Now;

    private static GenerationStart Start() => LineageRules.StartFirst(Guid.NewGuid(), "Er", Now);

    private static Hero NewHero(GenerationStart s) =>
        new(Guid.NewGuid(), s.Generation.AccountId, s.Generation.Id, "hero_0001", "Ağlayan Bey", HeroClass.Vanguard, true, Now);

    [Fact]
    public void FirstGeneration_StartsAt20Blackening()
    {
        var s = Start();

        Assert.Equal((1, 20, 20, 0), (s.Generation.Number, s.Generation.StartingBlackening, s.Karalik.Value, s.Karalik.RecordedChanges));
        Assert.Equal(BlackeningTier.Er, s.Karalik.Tier);
        Assert.Equal(s.Generation.Id, s.Stats.GenerationId);
    }

    [Fact]
    public void Karalik_RecordsCoreLogOnce()
    {
        var s = Start();
        var state = Blackening.FirstGeneration()
            .Apply(BlackeningOccurrence.Floor6Bargain, out _)
            .Apply(BlackeningOccurrence.LieToHero(new HeroId("hero_0001")), out _);

        var first = KaralikRules.Record(s.Karalik, s.Generation, state, Now);
        var again = KaralikRules.Record(s.Karalik, s.Generation, state, Now);
        var more = KaralikRules.Record(s.Karalik, s.Generation, state.Apply(BlackeningOccurrence.Floor3Sacrifice, out _), Now);

        Assert.Equal(new[] { (0, BlackeningEvent.Floor6Bargain, 15, 20, 35), (1, BlackeningEvent.LieToHero, 2, 35, 37) },
            first.Select(e => (e.Sequence, e.Event, e.Delta, e.Before, e.After)));
        Assert.Empty(again);
        Assert.Equal(new[] { (2, 37, 47) }, more.Select(e => (e.Sequence, e.Before, e.After)));
        Assert.Equal((47, 3, BlackeningTier.Erlik), (s.Karalik.Value, s.Karalik.RecordedChanges, s.Karalik.Tier));
    }

    [Fact]
    public void Karalik_RejectsAnotherGenerationsState()
    {
        var s = Start();
        var next = Blackening.FirstGeneration().NextGeneration(HeirLetter.TellTheTruth);

        Assert.Throws<ArgumentException>(() => KaralikRules.Record(s.Karalik, s.Generation, next, Now));
    }

    [Fact]
    public void Embers_GainAndSpend_NeverBelowZero()
    {
        var g = Start().Generation;

        ResourceRules.GainEmbers(g, 100, EmberSource.Melt);
        ResourceRules.SpendEmbers(g, 60, EmberSink.Reroll);

        Assert.Equal(40, g.Embers);
        Assert.Throws<InvalidOperationException>(() => ResourceRules.SpendEmbers(g, 41, EmberSink.Upgrade));
        Assert.Throws<ArgumentOutOfRangeException>(() => ResourceRules.GainEmbers(g, 0, EmberSource.Expedition));
        Assert.Throws<ArgumentOutOfRangeException>(() => ResourceRules.GainEmbers(g, -5, EmberSource.Expedition));
        Assert.Throws<ArgumentOutOfRangeException>(() => ResourceRules.GainEmbers(g, 5, (EmberSource)99));
        Assert.Equal(40, g.Embers);
    }

    [Fact]
    public void Resources_ClosedGenerationCannotChange()
    {
        var s = Start();
        LineageRules.Succeed(s.Generation, Blackening.FirstGeneration(), Ending.Crown, HeirLetter.PayTheDebt, "Ay", null, Now);

        Assert.Throws<InvalidOperationException>(() => ResourceRules.GainEmbers(s.Generation, 1, EmberSource.Expedition));
        Assert.Throws<InvalidOperationException>(() => ResourceRules.GainSoulEssence(s.Generation, 1, SoulEssenceSource.Floor3Sacrifice));
        Assert.Throws<InvalidOperationException>(() =>
            StoryRules.Choose(s.Generation, Array.Empty<StoryChoice>(), StoryChoiceId.Final, "taç", Now));
    }

    [Fact]
    public void Ysolde_RecordsCoreState()
    {
        var g = Start().Generation;
        var state = YsoldeTrust.NotYetArrived.Arrive()
            .Apply(YsoldeTrustEvent.ListenToYsoldeAtFloor7, out _)
            .Apply(YsoldeTrustEvent.AnswerQuestion, out _);

        ResourceRules.RecordYsoldeTrust(g, state);

        Assert.Equal((true, 3, 1, true, 0), (g.YsoldeArrived, g.YsoldeTrust, g.YsoldeAnswers, g.YsoldeFloor7Decided, g.YsoldeBurialsSinceArrival));
    }

    [Fact]
    public void Hero_TrustComesFromCore()
    {
        var s = Start();
        var hero = NewHero(s);

        HeroRules.RecordTrust(hero, new HeroTrust(5));

        Assert.Equal(5, hero.Trust);
    }

    [Fact]
    public void Bury_AddsStoneAndCountsOnce()
    {
        var s = Start();
        var hero = NewHero(s);

        var stone = GraveyardRules.Bury(hero, s.Stats, deathLayer: 6, memoryBonusPermille: 15, Now);

        Assert.Equal((HeroStatus.Buried, 1), (hero.Status, s.Stats.HeroesBuried));
        Assert.Equal((hero.Id, s.Generation.Id, 6, 15), (stone.HeroId, stone.GenerationId, stone.DeathLayer, stone.MemoryBonusPermille));
        Assert.Throws<InvalidOperationException>(() => GraveyardRules.Bury(hero, s.Stats, 6, 15, Now));
        Assert.Throws<InvalidOperationException>(() => HeroRules.Melt(hero, s.Stats));
        Assert.Throws<InvalidOperationException>(() => HeroRules.RecordTrust(hero, new HeroTrust(1)));
        Assert.Equal((1, 0), (s.Stats.HeroesBuried, s.Stats.HeroesMelted));
    }

    [Fact]
    public void Melt_CountsAndRejectsOtherGenerationsStats()
    {
        var s = Start();
        var other = Start();
        var hero = NewHero(s);

        Assert.Throws<ArgumentException>(() => HeroRules.Melt(hero, other.Stats));
        HeroRules.Melt(hero, s.Stats);

        Assert.Equal((HeroStatus.Melted, 1), (hero.Status, s.Stats.HeroesMelted));
    }

    [Fact]
    public void Dedicate_StoneMustBeFromMaidensLayerOrDeeper()
    {
        var s = Start();
        var stone = GraveyardRules.Bury(NewHero(s), s.Stats, deathLayer: 5, memoryBonusPermille: 10, Now);

        Assert.Throws<InvalidOperationException>(() => GraveyardRules.Dedicate(stone, "layer_06", 6));
        GraveyardRules.Dedicate(stone, "layer_04", 4);

        Assert.Equal("layer_04", stone.DedicatedToMaiden);
        Assert.Throws<InvalidOperationException>(() => GraveyardRules.Dedicate(stone, "layer_03", 3));
    }

    [Fact]
    public void StoryChoice_OncePerGeneration()
    {
        var g = Start().Generation;
        var kat3 = StoryRules.Choose(g, Array.Empty<StoryChoice>(), StoryChoiceId.Floor3, "kurban", Now);

        Assert.Throws<InvalidOperationException>(() => StoryRules.Choose(g, new[] { kat3 }, StoryChoiceId.Floor3, "ret", Now));
        Assert.Equal(StoryChoiceId.Floor6, StoryRules.Choose(g, new[] { kat3 }, StoryChoiceId.Floor6, "kabul", Now).Choice);
        Assert.Throws<ArgumentException>(() => StoryRules.Choose(g, Array.Empty<StoryChoice>(), StoryChoiceId.Final, " ", Now));
    }

    [Theory]
    [InlineData("kat3", StoryChoiceId.Floor3)]
    [InlineData("kat6", StoryChoiceId.Floor6)]
    [InlineData("kat8", StoryChoiceId.Floor8)]
    [InlineData("final", StoryChoiceId.Final)]
    public void StoryChoice_CanonIdsRoundTrip(string id, StoryChoiceId choice)
    {
        Assert.Equal(id, StoryChoice.CanonId(choice));
        Assert.Equal(choice, StoryChoice.FromCanonId(id));
    }

    [Theory]
    [InlineData(HeirLetter.PayTheDebt, 30)]
    [InlineData(HeirLetter.TellTheTruth, 10)]
    public void Succession_StartingBlackeningFollowsLetter(HeirLetter letter, int start)
    {
        var s = Start();

        var next = LineageRules.Succeed(s.Generation, Blackening.FirstGeneration(), Ending.Defiance, letter, "Ay", null, Now).Next;

        Assert.Equal((2, start, start, "Ay"), (next.Generation.Number, next.Generation.StartingBlackening, next.Karalik.Value, next.Generation.HeirName));
        Assert.Equal((Ending.Defiance, letter, false), (s.Generation.Ending!.Value, s.Generation.LetterLeft!.Value, s.Generation.IsOpen));
    }

    [Fact]
    public void Succession_CanonRules()
    {
        Assert.Throws<InvalidOperationException>(() =>
            LineageRules.Succeed(Start().Generation, Blackening.FirstGeneration(), Ending.Crown, HeirLetter.TellTheTruth, "Ay", null, Now));
        Assert.Throws<InvalidOperationException>(() =>
            LineageRules.Succeed(Start().Generation, Blackening.FirstGeneration(), Ending.ReturnTheEarth, HeirLetter.PayTheDebt, "Ay", null, Now));

        var s = Start();
        var notHeirloom = new InventoryItem(Guid.NewGuid(), s.Generation.AccountId, s.Generation.Id, TestWorld.NewItem(5), Now);
        Assert.Throws<ArgumentException>(() =>
            LineageRules.Succeed(s.Generation, Blackening.FirstGeneration(), Ending.Crown, HeirLetter.PayTheDebt, "Ay", notHeirloom, Now));
        Assert.True(s.Generation.IsOpen);
    }

    [Fact]
    public void StateVersion_Increments()
    {
        var account = new ErlikBorcu.Domain.Accounts.Account(Guid.NewGuid(), Now);

        account.BumpStateVersion();
        account.BumpStateVersion();

        Assert.Equal(2, account.StateVersion);
    }
}
