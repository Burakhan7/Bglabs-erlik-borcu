using System.Text;
using ErlikBorcu.Core.Content;

namespace ErlikBorcu.BalanceSim;

/// <summary>
/// Aynı profil, farklı seed'ler: koşu i'nin seed'i <c>seed + i</c>. Her koşu gizli sona ulaşana kadar (en fazla
/// <see cref="MaxDays"/> gün) sürer; ulaşma gününün dağılımı nearest-rank yüzdelikleriyle raporlanır.
/// </summary>
public static class MonteCarlo
{
    public const int MaxDays = 365;

    public sealed class Result
    {
        public Result(SimulationOptions options, int runs, IReadOnlyList<(ulong Seed, int? Day)> days)
        {
            Options = options;
            Runs = runs;
            Days = days;
            var reached = days.Where(d => d.Day.HasValue).Select(d => d.Day!.Value).OrderBy(d => d).ToList();
            Reached = reached.Count;
            if (reached.Count > 0)
            {
                Median = Percentile(reached, 50);
                P10 = Percentile(reached, 10);
                P90 = Percentile(reached, 90);
            }
        }

        public SimulationOptions Options { get; }

        public int Runs { get; }

        public IReadOnlyList<(ulong Seed, int? Day)> Days { get; }

        /// <summary><see cref="MaxDays"/> içinde ulaşan koşu sayısı.</summary>
        public int Reached { get; }

        public int? Median { get; }

        public int? P10 { get; }

        public int? P90 { get; }
    }

    public static Result Run(ContentPack pack, SimulationOptions options, int runs)
    {
        if (runs < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(runs), "--runs en az 1.");
        }

        var days = new List<(ulong, int?)>(runs);
        for (var i = 0; i < runs; i++)
        {
            var seed = unchecked(options.Seed + (ulong)i);
            var result = Simulator.Run(pack, new SimulationOptions
            {
                Profile = options.Profile,
                Days = MaxDays,
                Seed = seed,
                Incense = options.Incense,
                MaidenStories = options.MaidenStories,
                StopWhenReached = true,
            });
            days.Add((seed, result.ReachedDay));
        }

        return new Result(options, runs, days);
    }

    /// <summary>Nearest-rank: sıralı listenin ⌈p·n/100⌉. elemanı.</summary>
    public static int Percentile(IReadOnlyList<int> sorted, int p)
    {
        var rank = Math.Max(1, (p * sorted.Count + 99) / 100);
        return sorted[rank - 1];
    }

    public static string Summary(Result r)
    {
        var o = r.Options;
        string D(int? v) => v.HasValue ? Report.I(v.Value) : "-";
        var sb = new StringBuilder();
        sb.Append($"== Monte Carlo {Player.Name(o.Profile)} | {Report.I(r.Runs)} koşu | seed {o.Seed}..{unchecked(o.Seed + (ulong)(r.Runs - 1))} | tütsü {Report.OnOff(o.Incense)} | hikâye {Report.I(o.MaidenStories)}\n");
        sb.Append($"Gizli sona ulaşma günü: medyan {D(r.Median)}, p10 {D(r.P10)}, p90 {D(r.P90)} ({Report.I(r.Reached)}/{Report.I(r.Runs)} koşu {Report.I(MaxDays)} günde ulaştı)\n");
        var verdict = Report.CanonVerdict(o.Profile, r.Median);
        if (verdict != null)
        {
            sb.Append($"Kanon (günde 4-6 dönüş → {Report.I(Player.CanonMinDay)}-{Report.I(Player.CanonMaxDay)} gün, medyan): {verdict}\n");
        }

        return sb.ToString();
    }

    public static string Csv(IEnumerable<Result> results)
    {
        var sb = new StringBuilder("profil,tutsu,kosu,seed,ulasilan_gun\n");
        foreach (var r in results)
        {
            for (var i = 0; i < r.Days.Count; i++)
            {
                sb.Append($"{Player.Name(r.Options.Profile)},{Report.OnOff(r.Options.Incense)},{Report.I(i)},{r.Days[i].Seed},{(r.Days[i].Day.HasValue ? Report.I(r.Days[i].Day!.Value) : "")}\n");
            }
        }

        return sb.ToString();
    }
}
