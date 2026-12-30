using ErlikBorcu.BalanceSim;
using ErlikBorcu.Core.Content;

namespace ErlikBorcu.BalanceSim.Tests;

public class BalanceSimTests
{
    private static readonly Lazy<ContentPack> Pack = new(() => ContentPack.Load(File.ReadAllBytes(Cli.DefaultContent())));

    private static SimulationResult Run(PlayerProfile profile, bool incense, ulong seed = 1, int days = 30, int stories = 0) =>
        Simulator.Run(Pack.Value, new SimulationOptions { Profile = profile, Days = days, Seed = seed, Incense = incense, MaidenStories = stories });

    private static string Full(SimulationResult r) => Report.Csv(new[] { r }) + Report.Summary(r) + Report.Json(new[] { r });

    [Theory]
    [InlineData(PlayerProfile.Continuous)]
    [InlineData(PlayerProfile.FiveADay)]
    [InlineData(PlayerProfile.TwoADay)]
    public void Same_seed_and_input_give_byte_identical_report(PlayerProfile profile)
    {
        var a = System.Text.Encoding.UTF8.GetBytes(Full(Run(profile, true, seed: 7)));
        var b = System.Text.Encoding.UTF8.GetBytes(Full(Run(profile, true, seed: 7)));
        Assert.Equal(a, b);
        Assert.NotEqual(a, System.Text.Encoding.UTF8.GetBytes(Full(Run(profile, true, seed: 8))));
    }

    [Fact]
    public void Cli_writes_the_same_file_twice()
    {
        var dir = Directory.CreateTempSubdirectory("balancesim");
        try
        {
            string RunCli(string name)
            {
                var path = Path.Combine(dir.FullName, name);
                var output = new StringWriter();
                Assert.Equal(0, Cli.Run(new[] { "--profile", "two_a_day", "--days", "10", "--seed", "3", "--incense", "off", "--out", path }, output, TextWriter.Null));
                return File.ReadAllText(path) + output.ToString().Replace(path, "");
            }

            Assert.Equal(RunCli("a.json"), RunCli("b.json"));
        }
        finally
        {
            dir.Delete(true);
        }
    }

    /// <summary>Kanon: tütsü sürekli oynayan oyuncunun günlük toplamını artırmaz.</summary>
    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    [InlineData(3UL)]
    public void Continuous_incense_does_not_change_the_30_day_total(ulong seed)
    {
        var on = Run(PlayerProfile.Continuous, true, seed);
        var off = Run(PlayerProfile.Continuous, false, seed);
        Assert.True(on.Days.Sum(d => d.IncenseMinutes) > 0);
        Assert.Equal(off.Days.Sum(d => d.TotalLoot), on.Days.Sum(d => d.TotalLoot));
        Assert.Equal(off.Days.Sum(d => d.TotalEmbers), on.Days.Sum(d => d.TotalEmbers));
        Assert.All(on.Days.Concat(off.Days), d => Assert.Equal(1440, d.OrdinaryMinutes));
    }

    /// <summary>Kanon: arada bir bakan oyuncu boşa geçen saatleri tütsüyle geri kazanır.</summary>
    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    [InlineData(3UL)]
    public void Two_a_day_incense_recovers_lost_hours(ulong seed)
    {
        var on = Run(PlayerProfile.TwoADay, true, seed);
        var off = Run(PlayerProfile.TwoADay, false, seed);
        Assert.True(off.Days.Sum(d => d.OfflineWastedMinutes) > 0, "Çevrimdışı sınır hiç devreye girmedi.");
        Assert.True(on.Days.Sum(d => d.OrdinaryMinutes) > off.Days.Sum(d => d.OrdinaryMinutes));
        Assert.True(on.Days.Sum(d => d.TotalLoot) > off.Days.Sum(d => d.TotalLoot));
        Assert.True(on.Days.Sum(d => d.TotalEmbers) > off.Days.Sum(d => d.TotalEmbers));
        Assert.All(on.Days, d => Assert.True(d.OrdinaryMinutes <= 1440));
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    public void Continuous_makes_at_most_12_deep_expeditions_a_day(ulong seed)
    {
        var r = Run(PlayerProfile.Continuous, false, seed);
        Assert.All(r.Days, d => Assert.InRange(d.DeepStarted, 0, 12));
        Assert.Contains(r.Days, d => d.DeepStarted == 12);
    }

    [Fact]
    public void Deep_expeditions_and_deaths_do_not_depend_on_incense()
    {
        foreach (var profile in Player.All)
        {
            var on = Run(profile, true, 5);
            var off = Run(profile, false, 5);
            Assert.Equal(off.Days.Select(d => (d.DeepStarted, d.Deaths, d.Buried, d.LootDeep, d.EmbersDeep)),
                on.Days.Select(d => (d.DeepStarted, d.Deaths, d.Buried, d.LootDeep, d.EmbersDeep)));
            Assert.Equal(off.ReachedDay, on.ReachedDay);
        }
    }

    [Fact]
    public void Every_death_is_buried_and_counts_toward_the_hidden_ending()
    {
        var r = Run(PlayerProfile.Continuous, false, 1);
        Assert.Equal(r.Days.Sum(d => d.Deaths), r.Days.Sum(d => d.Buried));
        Assert.Equal(r.BuriedDeaths, r.Days.Sum(d => d.Buried));
        var running = 0;
        var day = r.Days.First(d => (running += d.Buried) >= 9).Day;
        Assert.Equal(day, r.ReachedDay);
    }

    [Theory]
    [InlineData(0, 9)]
    [InlineData(3, 6)]
    [InlineData(9, 0)]
    public void Maiden_stories_reduce_the_required_deaths(int stories, int required)
    {
        var r = Run(PlayerProfile.FiveADay, false, 1, days: 5, stories: stories);
        Assert.Equal(required, r.RequiredDeaths);
        if (required == 0)
        {
            Assert.Equal(0, r.ReachedDay);
            Assert.Equal(0, r.RemainingDeepEstimate);
        }
    }

    [Fact]
    public void Remaining_deep_estimate_uses_the_canon_death_chance()
    {
        Assert.Equal(150, HiddenEnding.DeepExpeditionsFor(9));
        Assert.Equal(17, HiddenEnding.DeepExpeditionsFor(1));
        var r = Run(PlayerProfile.TwoADay, false, 1);
        Assert.Null(r.ReachedDay);
        Assert.Equal(HiddenEnding.DeepExpeditionsFor(r.RemainingDeaths), r.RemainingDeepEstimate);
        Assert.True(r.EstimatedDay > 30);
        Assert.Contains("tahmini gün", Report.Summary(r));
    }

    /// <summary>
    /// Kanon aralığı: 4-6 dönüşlü profilin medyanı 25-38 dışına çıkarsa test kırılmaz, ama özet bunu yazmak zorundadır.
    /// </summary>
    [Fact]
    public void Monte_carlo_summary_reports_the_canon_range()
    {
        var mc = MonteCarlo.Run(Pack.Value, new SimulationOptions { Profile = Player.CanonProfile, Seed = 1, Incense = false }, 20);
        Assert.Equal(20, mc.Reached);
        Assert.True(mc.P10 <= mc.Median && mc.Median <= mc.P90);
        var summary = MonteCarlo.Summary(mc);
        var inside = mc.Median >= Player.CanonMinDay && mc.Median <= Player.CanonMaxDay;
        Assert.Contains(inside ? Report.InsideCanon : Report.OutsideCanon, summary);
        Assert.DoesNotContain(inside ? Report.OutsideCanon : Report.InsideCanon, summary);
    }

    [Fact]
    public void Canon_verdict_is_only_for_the_four_to_six_return_profile()
    {
        Assert.Equal(Report.OutsideCanon, Report.CanonVerdict(PlayerProfile.FiveADay, 24));
        Assert.Equal(Report.InsideCanon, Report.CanonVerdict(PlayerProfile.FiveADay, 25));
        Assert.Equal(Report.InsideCanon, Report.CanonVerdict(PlayerProfile.FiveADay, 38));
        Assert.Equal(Report.OutsideCanon, Report.CanonVerdict(PlayerProfile.FiveADay, 39));
        Assert.Equal(Report.OutsideCanon, Report.CanonVerdict(PlayerProfile.FiveADay, null));
        Assert.Null(Report.CanonVerdict(PlayerProfile.Continuous, 30));
    }

    [Fact]
    public void Percentile_is_nearest_rank()
    {
        var sorted = Enumerable.Range(1, 10).ToList();
        Assert.Equal(1, MonteCarlo.Percentile(sorted, 10));
        Assert.Equal(5, MonteCarlo.Percentile(sorted, 50));
        Assert.Equal(9, MonteCarlo.Percentile(sorted, 90));
        Assert.Equal(7, MonteCarlo.Percentile(new[] { 7 }, 90));
    }

    [Fact]
    public void Returns_follow_the_profiles()
    {
        for (var day = 0; day < 50; day++)
        {
            var five = Player.Returns(PlayerProfile.FiveADay, Player.DayRandom(1, day));
            Assert.Equal(5, five.Length);
            Assert.All(five.Zip(five.Skip(1)), p => Assert.True(p.Second - p.First >= 180));
            Assert.True(five[0] + 1440 - five[4] >= 8 * 60, "gece 8 saat dönüş yok");
            var two = Player.Returns(PlayerProfile.TwoADay, Player.DayRandom(1, day));
            Assert.Equal(2, two.Length);
            Assert.InRange(two[0], 180, 300);
            Assert.InRange(two[1], 960, 1080);
        }

        Assert.Equal(Enumerable.Range(0, 12).Select(k => k * 120), Player.Returns(PlayerProfile.Continuous, Player.DayRandom(1, 0)));
    }

    [Fact]
    public void Cli_rejects_bad_arguments()
    {
        var err = new StringWriter();
        Assert.Equal(2, Cli.Run(new[] { "--profile", "daily" }, TextWriter.Null, err));
        Assert.Contains("Bilinmeyen profil", err.ToString());
        Assert.Equal(2, Cli.Run(new[] { "--maiden-stories", "10" }, TextWriter.Null, new StringWriter()));
        Assert.Equal(2, Cli.Run(new[] { "--incense", "maybe" }, TextWriter.Null, new StringWriter()));
    }
}
