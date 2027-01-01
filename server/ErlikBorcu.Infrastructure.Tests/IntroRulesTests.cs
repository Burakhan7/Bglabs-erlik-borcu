using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Rules;

namespace ErlikBorcu.Infrastructure.Tests;

/// <summary>Girişin adım makinesi (F3-04): sıra tek yönlüdür; adım atlanmaz, geri alınmaz, tekrar edilmez.</summary>
public class IntroRulesTests
{
    private static Generation First()
    {
        var generation = LineageRules.StartFirst(Guid.NewGuid(), "Er", TestWorld.Now).Generation;
        IntroRules.Begin(generation, IntroVariant.FirstGeneration);
        return generation;
    }

    [Fact]
    public void Steps_AreTheCanonOrder()
    {
        Assert.Equal(new[] { IntroStep.Death, IntroStep.Name, IntroStep.FirstHero, IntroStep.TutorialExpedition, IntroStep.FirstMelt, IntroStep.Done },
            IntroRules.Steps);
        Assert.Equal(IntroStep.Name, IntroRules.Next(IntroStep.Death));
        Assert.Throws<InvalidOperationException>(() => IntroRules.Next(IntroStep.Done));
    }

    [Fact]
    public void AFullIntro_WritesEachStepOnce()
    {
        var g = First();
        var hero = Guid.NewGuid();
        Assert.Equal(IntroStep.Death, g.IntroStep);
        IntroRules.Advance(g, IntroStep.Death);
        IntroRules.Advance(g, IntroStep.Name);
        IntroRules.AdmitHero(g, hero);
        IntroRules.StartTutorial(g, TestWorld.Now);
        IntroRules.CollectTutorial(g);
        IntroRules.Complete(g, 0, TestWorld.Now.AddMinutes(1));

        Assert.Equal((IntroStep.Done, hero, TestWorld.Now, TestWorld.Now.AddMinutes(1), 0L),
            (g.IntroStep, g.IntroHeroId!.Value, g.TutorialStartedAt!.Value, g.IntroCompletedAt!.Value, g.IntroReturnsAtDone!.Value));
    }

    [Fact]
    public void WrongStep_Throws_AndWritesNothing()
    {
        var g = First();
        Assert.Throws<InvalidOperationException>(() => IntroRules.Advance(g, IntroStep.Name)); // atlama
        Assert.Throws<InvalidOperationException>(() => IntroRules.AdmitHero(g, Guid.NewGuid()));
        Assert.Throws<InvalidOperationException>(() => IntroRules.Complete(g, 0, TestWorld.Now));
        IntroRules.Advance(g, IntroStep.Death);
        Assert.Throws<InvalidOperationException>(() => IntroRules.Advance(g, IntroStep.Death)); // tekrar / geri alma
        Assert.Equal(IntroStep.Name, g.IntroStep);
        Assert.Null(g.IntroHeroId);
    }

    [Fact]
    public void TheTutorial_StartsOnce_AndIsCollectedOnlyAfterItStarted()
    {
        var g = First();
        IntroRules.Advance(g, IntroStep.Death);
        IntroRules.Advance(g, IntroStep.Name);
        IntroRules.AdmitHero(g, Guid.NewGuid());
        Assert.Throws<InvalidOperationException>(() => IntroRules.CollectTutorial(g));
        IntroRules.StartTutorial(g, TestWorld.Now);
        Assert.Throws<InvalidOperationException>(() => IntroRules.StartTutorial(g, TestWorld.Now.AddSeconds(5)));
        Assert.Equal(TestWorld.Now, g.TutorialStartedAt);
    }

    [Fact]
    public void OnlyTheFirstGenerationVariant_IsOpen()
    {
        // Sonraki kuşakların kısa girişi F6'da: o zamana kadar Kuşak Değişimi yeni kuşağı girişsiz açar.
        var g = First();
        var start = LineageRules.StartFirst(Guid.NewGuid(), "Er", TestWorld.Now);
        var next = LineageRules.Succeed(start.Generation, Core.Lineage.Blackening.FirstGeneration(), Ending.Crown, Core.Lineage.HeirLetter.PayTheDebt, "Er",
            null, TestWorld.Now);
        Assert.Equal(IntroStep.Done, next.Next.Generation.IntroStep);
        Assert.Throws<NotSupportedException>(() => IntroRules.Begin(next.Next.Generation, IntroVariant.FirstGeneration));
        Assert.Equal(IntroStep.Death, g.IntroStep);
    }

    [Fact]
    public void Skip_IsDone_WithoutAStoryMoment()
    {
        var g = LineageRules.StartFirst(Guid.NewGuid(), "Er", TestWorld.Now).Generation;
        IntroRules.Skip(g);
        Assert.Equal(IntroStep.Done, g.IntroStep);
        Assert.Null(g.IntroCompletedAt);
        Assert.Null(g.IntroReturnsAtDone);
    }
}
