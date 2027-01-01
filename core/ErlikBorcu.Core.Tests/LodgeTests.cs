using System;
using System.IO;
using System.Linq;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Lodge;
using ErlikBorcu.Core.Random;
using Xunit;

namespace ErlikBorcu.Core.Tests;

public class LodgeTests
{
    // Gerçek içerik (kahramanlar.csv'deki şablon satırı); test paketinde şablon kahraman yok.
    private static readonly Lazy<ContentPack> Pack =
        new(() => ContentPack.Load(File.ReadAllText(Path.Combine(Repo.Root, ContentPackTests.UnityCopy))));

    private static readonly KolSeed Kol = new(20261222);

    private static ContentPack P => Pack.Value;

    // ---- Temel sayı ----

    [Theory]
    [InlineData(1, 8)]
    [InlineData(2, 12)]
    [InlineData(3, 16)]
    public void BaseRoster_FillsEveryOrdinaryQueueAndTheDeepSlotAtOnce(int queues, int expected)
    {
        Assert.Equal(expected, ExpeditionCapacity.BaseRoster(queues));
        Assert.Equal((queues + ExpeditionCapacity.DeepSlots) * ExpeditionCapacity.MaxTeamSize, ExpeditionCapacity.BaseRoster(queues));
    }

    [Fact]
    public void BaseRoster_NeedsAtLeastOneQueue()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ExpeditionCapacity.BaseRoster(0));
    }

    [Theory]
    [InlineData(3, 0, true)]
    [InlineData(7, 0, true)]
    [InlineData(7, 1, false)]
    [InlineData(5, 2, true)]
    [InlineData(8, 0, false)]
    [InlineData(9, 0, false)]
    public void FloorHero_IsDueOnlyWhileRosterAndWaitingFloorHeroesAreBelowBase(int roster, int waiting, bool due)
    {
        Assert.Equal(due, ExpeditionCapacity.FloorHeroDue(roster, waiting, 1));
    }

    // ---- Konak ----

    [Fact]
    public void LodgeRooms_AddSlots_ButNotTheBaseCount()
    {
        Assert.Equal(10, LodgeCapacity.Slots(1, 0));
        Assert.Equal(18, LodgeCapacity.Slots(1, LodgeCapacity.MaxRooms));
        Assert.Equal(14, LodgeCapacity.Slots(2, 0));
        Assert.Equal(8, ExpeditionCapacity.BaseRoster(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => LodgeCapacity.Slots(1, LodgeCapacity.MaxRooms + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => LodgeCapacity.Slots(1, -1));
    }

    [Fact]
    public void Lodge_AlwaysHoldsTheBaseRoster()
    {
        for (var queues = 1; queues <= 5; queues++)
        {
            Assert.True(LodgeCapacity.Slots(queues, 0) > ExpeditionCapacity.BaseRoster(queues));
        }
    }

    // ---- Şablon kahraman ----

    [Fact]
    public void SameDay_GivesTheSameHero()
    {
        var first = TemplateHeroes.Generate(P, Kol.Door(30000).CreateRandom());
        var again = TemplateHeroes.Generate(P, new KolSeed(20261222).Door(30000).CreateRandom());
        Assert.Equal(first.ToString(), again.ToString());
    }

    [Fact]
    public void Days_AndReturns_GiveDifferentHeroes()
    {
        var daily = Enumerable.Range(0, 60).Select(d => TemplateHeroes.Generate(P, Kol.Door((ulong)(30000 + d)).CreateRandom()).ToString());
        Assert.True(daily.Distinct().Count() > 10);

        var floor = Enumerable.Range(0, 60).Select(r => TemplateHeroes.Generate(P, Kol.Door(30000).Roster((ulong)r).CreateRandom()).ToString());
        Assert.True(floor.Distinct().Count() > 10);
    }

    [Fact]
    public void Hero_ComesFromATemplateRow_AndItsClassPools()
    {
        var templates = P.Heroes.Where(h => h.Kind == HeroKind.Template).ToDictionary(h => h.Id);
        Assert.NotEmpty(templates);
        for (ulong day = 0; day < 200; day++)
        {
            var hero = TemplateHeroes.Generate(P, Kol.Door(day).CreateRandom());
            var row = templates[hero.Template];
            var pool = TemplateHeroes.Pools[row.Class];
            Assert.Equal(row.Class, hero.Class);
            Assert.Equal(row.Origin, hero.Origin);
            Assert.Contains(hero.Name, pool.Names);
            Assert.Contains(hero.Profession, pool.Professions);
            Assert.Contains(hero.Wish, pool.Wishes);
        }
    }

    [Fact]
    public void EveryClass_HasAPlaceholderPool()
    {
        foreach (HeroClass heroClass in Enum.GetValues(typeof(HeroClass)))
        {
            var pool = TemplateHeroes.Pools[heroClass];
            Assert.NotEmpty(pool.Names);
            Assert.NotEmpty(pool.Professions);
            Assert.NotEmpty(pool.Wishes);
        }
    }

    [Fact]
    public void RosterName_StoryHeroKeepsItsName_TemplateRowTakesAPlaceholderFromItsClassPool()
    {
        // F3-01: başlangıç kadrosundaki şablon satırının adı boş kalmaz (önceden içerik kimliği "hero_0003" görünüyordu).
        foreach (var hero in P.Heroes)
        {
            var name = TemplateHeroes.RosterName(P, hero);
            Assert.False(string.IsNullOrWhiteSpace(name), hero.Id.Value);
            Assert.NotEqual(hero.Id.Value, name);
            if (hero.Name != null)
            {
                Assert.Equal(hero.Name, name);
            }
            else
            {
                Assert.Contains(name, TemplateHeroes.Pools[hero.Class].Names);
            }

            Assert.Equal(name, TemplateHeroes.RosterName(P, hero));
        }

        Assert.Equal("Sarya", TemplateHeroes.RosterName(P, P.Heroes.Single(h => h.Id.Value == "hero_0003")));
    }

    [Fact]
    public void KnownHero_IsStable()
    {
        // Havuz sırası kayıtlı oyunların parçasıdır: bu değer değişirse aynı günün kahramanı değişir.
        var hero = TemplateHeroes.Generate(P, Kol.Door(30000).CreateRandom());
        Assert.Equal(KnownDaily, hero.ToString());
    }

    private const string KnownDaily = "hero_0003:Hunter:Tolun:çoban:Kıtlığın bir daha gelmemesini istiyor.";
}
