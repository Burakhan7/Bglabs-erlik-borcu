using System.Reflection;
using System.Text;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Tests;

public class SeedHierarchyTests
{
    private const ulong KolValue = 20261222;
    private const ulong SeasonValue = 777;

    private static readonly KolSeed Kol = new(KolValue);
    private static readonly SeasonSeed Season = new(SeasonValue);

    private static readonly Type[] SeedTypes =
    {
        typeof(KolSeed), typeof(GenSeed), typeof(DescentSeed), typeof(SeferSeed), typeof(MinuteSeed),
        typeof(DeepSeed), typeof(BossSeed), typeof(BarkSeed), typeof(RerollSeed), typeof(DoorSeed),
        typeof(RosterSeed), typeof(SeasonSeed), typeof(RaidSeed), typeof(PvpSeed), typeof(IntroSeed),
    };

    // ---- Test vektörleri: bağımsız Python referansından. Değişirse kayıtlı oyunların seed'leri değişir. ----

    [Fact]
    public void KnownVectors_H()
    {
        Assert.Equal(0xE62DCB9022EF7974UL, SeedHash.H(0, SeedTag.Gen));
        Assert.Equal(0x2A4F481152A5244AUL, SeedHash.H(0, SeedTag.Gen, 0));
        Assert.Equal(0x9C711ABA78BFF47BUL, SeedHash.H(1, SeedTag.Gen, 2, 3));
        Assert.Equal(0xD57FB389D9AF303EUL, SeedHash.H(1, SeedTag.Gen, 3, 2));
    }

    [Fact]
    public void KnownVectors_EveryBranch()
    {
        var gen = Kol.Gen(1);
        var descent = gen.Descent(2);
        var sefer = descent.Sefer(3);
        var deep = descent.Deep(5);

        Assert.Equal(0x1FA7F0C0E3BC20B7UL, gen.Value);
        Assert.Equal(0x6716B663B6DA34DBUL, descent.Value);
        Assert.Equal(0xD5E241E8DB7DEDA9UL, sefer.Value);
        Assert.Equal(0xB3611F53EE3FD08BUL, sefer.Minute(4).Value);
        Assert.Equal(0x6EBCC0E098D2ECDEUL, deep.Value);
        Assert.Equal(0x83EA4FB4ECB10447UL, deep.Minute(6).Value);
        Assert.Equal(0xCCF4E7EFBFE1AF5BUL, deep.CreateDeathRandom().NextULong());
        Assert.Equal(0xC535C0A39D66BBD3UL, deep.CreateVictimRandom().NextULong());
        Assert.Equal(0x8C792DFD4CA689DFUL, descent.Boss(7, 8).Value);
        Assert.Equal(0xBD9E6A6B42D76292UL, gen.Bark(9).Value);
        Assert.Equal(0x77E75ABEA2137C93UL, gen.Intro().Value);
        Assert.Equal(0x0A43276292454E10UL, Kol.Reroll(10, 11).Value);
        Assert.Equal(0xF27D56217A569D23UL, Kol.Door(12).Value);
        Assert.Equal(0x1424BD85FE6B915DUL, Kol.Door(12).Roster(16).Value);
        Assert.Equal(0x4BA723BD01904C08UL, Season.Raid(13, 14).Value);
        Assert.Equal(0x43BDE88BA74BB54FUL, Season.Pvp(15).Value);
    }

    [Fact]
    public void KnownVectors_MinuteRandom()
    {
        var rng = Kol.Gen(1).Descent(2).Sefer(3).Minute(4).CreateRandom();
        Assert.Equal(0xE4780B98EDD2C872UL, rng.NextULong());
        Assert.Equal(0xBE8FE9AC37A361FEUL, rng.NextULong());
        Assert.Equal(0x85D8F1D7891D6197UL, rng.NextULong());
    }

    // ---- H ----

    [Fact]
    public void H_ParameterOrderAndCountChangeTheResult()
    {
        var values = new[]
        {
            SeedHash.H(42, SeedTag.Boss),
            SeedHash.H(42, SeedTag.Boss, 0),
            SeedHash.H(42, SeedTag.Boss, 0, 0),
            SeedHash.H(42, SeedTag.Boss, 1, 2),
            SeedHash.H(42, SeedTag.Boss, 2, 1),
            SeedHash.H(42, SeedTag.Boss, 1, 2, 0),
        };

        Assert.Equal(values.Length, values.Distinct().Count());
    }

    [Fact]
    public void H_SameParentAndParameters_OnDifferentTags_GiveDifferentSeeds()
    {
        var tags = (SeedTag[])Enum.GetValues(typeof(SeedTag));
        Assert.Equal(17, tags.Length);
        Assert.Equal(tags.Length, tags.Select(t => SeedHash.H(777, t, 5)).Distinct().Count());
    }

    [Fact]
    public void SeedTag_ValueIsTheAsciiOfItsName()
    {
        foreach (SeedTag tag in Enum.GetValues(typeof(SeedTag)))
        {
            var expected = Encoding.ASCII.GetBytes(tag.ToString().ToUpperInvariant())
                .Aggregate(0UL, (acc, b) => (acc << 8) | b);
            Assert.Equal(expected, (ulong)tag);
        }
    }

    // ---- Her dal: aynı yol aynı seed, kardeşler farklı ----

    public static IEnumerable<object[]> Branches()
    {
        // Ad, kardeşleri üreten fonksiyon (aynı üst, farklı kimlik).
        var gen = Kol.Gen(0);
        var descent = gen.Descent(0);
        var sefer = descent.Sefer(0);
        var deep = descent.Deep(0);

        yield return Branch("gen", i => Kol.Gen(i).Value);
        yield return Branch("descent", i => gen.Descent(i).Value);
        yield return Branch("sefer", i => descent.Sefer(i).Value);
        yield return Branch("sefer.minute", i => sefer.Minute(i).Value);
        yield return Branch("deep", i => descent.Deep(i).Value);
        yield return Branch("deep.minute", i => deep.Minute(i).Value);
        yield return Branch("boss.kat", i => descent.Boss(i, 0).Value);
        yield return Branch("boss.oturum", i => descent.Boss(0, i).Value);
        yield return Branch("bark", i => gen.Bark(i).Value);
        yield return Branch("reroll.item", i => Kol.Reroll(i, 0).Value);
        yield return Branch("reroll.sayi", i => Kol.Reroll(0, i).Value);
        yield return Branch("door", i => Kol.Door(i).Value);
        yield return Branch("door.roster", i => Kol.Door(0).Roster(i).Value);
        yield return Branch("raid.hafta", i => Season.Raid(i, 0).Value);
        yield return Branch("raid.ocak", i => Season.Raid(0, i).Value);
        yield return Branch("pvp", i => Season.Pvp(i).Value);
    }

    private static object[] Branch(string name, Func<ulong, ulong> derive) => new object[] { name, derive };

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryBranch_SamePathSameSeed_SiblingsDifferent(string name, Func<ulong, ulong> derive)
    {
        Assert.False(string.IsNullOrEmpty(name));
        Assert.Equal(derive(3), derive(3));
        Assert.Equal(1000, Enumerable.Range(0, 1000).Select(i => derive((ulong)i)).Distinct().Count());
    }

    [Fact]
    public void SamePath_FromARebuiltRoot_GivesTheSameSeed()
    {
        var again = new KolSeed(KolValue);

        Assert.Equal(Kol.Gen(1).Descent(2).Sefer(3).Minute(4), again.Gen(1).Descent(2).Sefer(3).Minute(4));
        Assert.Equal(Kol.Gen(1).Descent(2).Deep(5).Minute(6), again.Gen(1).Descent(2).Deep(5).Minute(6));
        Assert.Equal(Kol.Gen(1).Descent(2).Boss(7, 8), again.Gen(1).Descent(2).Boss(7, 8));
        Assert.Equal(Kol.Gen(1).Bark(9), again.Gen(1).Bark(9));
        Assert.Equal(Kol.Reroll(10, 11), again.Reroll(10, 11));
        Assert.Equal(Kol.Door(12), again.Door(12));
        Assert.Equal(Season.Raid(13, 14), new SeasonSeed(SeasonValue).Raid(13, 14));
        Assert.Equal(Season.Pvp(15), new SeasonSeed(SeasonValue).Pvp(15));
    }

    [Fact]
    public void Death_And_Victim_FromTheSameDeepSeed_AreDifferent()
    {
        var deep = Kol.Gen(0).Descent(0).Deep(0);

        Assert.NotEqual(deep.CreateDeathRandom().NextULong(), deep.CreateVictimRandom().NextULong());
        // Aynı deep_seed'den ölüm zarı her zaman aynıdır.
        Assert.Equal(deep.CreateDeathRandom().NextULong(), deep.CreateDeathRandom().NextULong());
    }

    [Fact]
    public void Sefer_And_Deep_WithTheSameId_AreDifferent_AndSoAreTheirMinutes()
    {
        var descent = Kol.Gen(0).Descent(0);

        Assert.NotEqual(descent.Sefer(1).Value, descent.Deep(1).Value);
        Assert.NotEqual(descent.Sefer(1).Minute(0), descent.Deep(1).Minute(0));
    }

    [Fact]
    public void Reroll_CountPlusOne_GivesADifferentSeed()
    {
        for (ulong count = 0; count < 100; count++)
        {
            Assert.NotEqual(Kol.Reroll(55, count), Kol.Reroll(55, count + 1));
        }
    }

    [Fact]
    public void Reroll_SameItemOnTwoDifferentKolSeeds_IsDifferent()
    {
        var other = new KolSeed(KolValue + 1);

        Assert.NotEqual(Kol.Reroll(55, 0), other.Reroll(55, 0));
        Assert.NotEqual(Kol.Reroll(55, 7), other.Reroll(55, 7));
    }

    [Fact]
    public void Reroll_IsIndependentOfGenAndDescent()
    {
        // Reroll kökün altında: kuşak ya da iniş değişse de aynı eşyanın aynı reroll'u aynıdır.
        Assert.Equal(Kol.Reroll(55, 3), new KolSeed(KolValue).Reroll(55, 3));
        Assert.Equal(SeedHash.H(KolValue, SeedTag.Reroll, 55, 3), Kol.Reroll(55, 3).Value);
    }

    [Fact]
    public void Siblings_DoNotAffectEachOther()
    {
        var sefer = Kol.Gen(0).Descent(0).Sefer(0);
        var secondBefore = sefer.Minute(1).CreateRandom().NextULong();

        var first = sefer.Minute(0).CreateRandom();
        for (var i = 0; i < 1000; i++)
        {
            first.NextULong();
        }

        Assert.Equal(secondBefore, sefer.Minute(1).CreateRandom().NextULong());
    }

    // ---- Tipler ağacı birebir izler ----

    [Theory]
    [InlineData(typeof(KolSeed), new[] { typeof(GenSeed), typeof(RerollSeed), typeof(DoorSeed) })]
    [InlineData(typeof(GenSeed), new[] { typeof(DescentSeed), typeof(BarkSeed), typeof(IntroSeed) })]
    [InlineData(typeof(DescentSeed), new[] { typeof(SeferSeed), typeof(DeepSeed), typeof(BossSeed) })]
    [InlineData(typeof(SeferSeed), new[] { typeof(MinuteSeed) })]
    [InlineData(typeof(DeepSeed), new[] { typeof(MinuteSeed) })]
    [InlineData(typeof(MinuteSeed), new Type[0])]
    [InlineData(typeof(BossSeed), new Type[0])]
    [InlineData(typeof(BarkSeed), new Type[0])]
    [InlineData(typeof(IntroSeed), new Type[0])]
    [InlineData(typeof(RerollSeed), new Type[0])]
    [InlineData(typeof(DoorSeed), new[] { typeof(RosterSeed) })]
    [InlineData(typeof(RosterSeed), new Type[0])]
    [InlineData(typeof(SeasonSeed), new[] { typeof(RaidSeed), typeof(PvpSeed) })]
    [InlineData(typeof(RaidSeed), new Type[0])]
    [InlineData(typeof(PvpSeed), new Type[0])]
    public void EachType_DerivesOnlyItsChildrenInTheTree(Type level, Type[] children)
    {
        var derived = level.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(m => SeedTypes.Contains(m.ReturnType) && m.ReturnType != level)
            .Select(m => m.ReturnType)
            .OrderBy(t => t.Name)
            .ToArray();

        Assert.Equal(children.OrderBy(t => t.Name).ToArray(), derived);
    }

    [Fact]
    public void OnlyLeaves_AndDeepSeed_GiveRandoms()
    {
        // Ara düzeyler kendi başına rastgele sayı vermez; rastgelelik ağacın yapraklarından gelir.
        Type[] withRandom =
        {
            typeof(MinuteSeed), typeof(BossSeed), typeof(BarkSeed), typeof(RerollSeed), typeof(DoorSeed),
            typeof(RosterSeed), typeof(RaidSeed), typeof(PvpSeed), typeof(DeepSeed), typeof(IntroSeed),
        };

        foreach (var type in SeedTypes)
        {
            var givesRandom = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Any(m => m.ReturnType == typeof(XorShift128Plus));
            Assert.True(withRandom.Contains(type) == givesRandom, type.Name);
        }
    }

    // ---- Kökler yalnızca sunucuda ----

    [Theory]
    [InlineData(typeof(KolSeed))]
    [InlineData(typeof(SeasonSeed))]
    public void Roots_CannotBeCreatedOrReadOutsideTheServer(Type root)
    {
        Assert.True(root.IsClass && root.IsSealed, "Kök sınıf olmalı: default(struct) sıfır değerli bir kök üretirdi.");
        Assert.Empty(root.GetConstructors(BindingFlags.Public | BindingFlags.Instance));
        Assert.DoesNotContain(root.GetMethods(BindingFlags.Public | BindingFlags.Static), m => m.ReturnType == root);
        Assert.Null(root.GetProperty("Value", BindingFlags.Public | BindingFlags.Instance));
        Assert.DoesNotContain(root.GetProperties(BindingFlags.Public | BindingFlags.Instance), p => p.PropertyType == typeof(ulong));
    }

    [Fact]
    public void Roots_DoNotPrintTheirValue()
    {
        Assert.DoesNotContain(KolValue.ToString("X"), Kol.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(KolValue.ToString(), Kol.ToString());
        Assert.DoesNotContain(SeasonValue.ToString(), Season.ToString());
    }

    [Fact]
    public void Internals_AreVisibleOnlyToTheServerDomainAndTheseTests()
    {
        var friends = typeof(KolSeed).Assembly
            .GetCustomAttributes<System.Runtime.CompilerServices.InternalsVisibleToAttribute>()
            .Select(a => a.AssemblyName)
            .OrderBy(n => n)
            .ToArray();

        Assert.Equal(new[] { "ErlikBorcu.Core.Tests", "ErlikBorcu.Domain" }, friends);
    }
}
