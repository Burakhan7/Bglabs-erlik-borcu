using System.Globalization;
using System.Text;
using ErlikBorcu.BalanceSim;
using ErlikBorcu.Core.Content;

return Cli.Run(args, Console.Out, Console.Error);

namespace ErlikBorcu.BalanceSim
{
    /// <summary>
    /// <c>dotnet run --project tools/BalanceSim -- --profile five_a_day --days 30 --seed 1 --incense on --out rapor.csv</c>
    /// <list type="bullet">
    /// <item><c>--profile</c> continuous | five_a_day | two_a_day | all (varsayılan all)</item>
    /// <item><c>--days</c> gün (varsayılan 30); <c>--seed</c> (varsayılan 1); <c>--incense</c> on | off (varsayılan on)</item>
    /// <item><c>--maiden-stories</c> 0-9 (varsayılan 0): bitirilen Karakız hikâyesi</item>
    /// <item><c>--runs</c> N: Monte Carlo (seed, seed+1, …); ulaşma gününün medyanı, p10, p90</item>
    /// <item><c>--out</c> dosya: .json ise JSON, değilse CSV; <c>--content</c> içerik paketi (varsayılan oyunun paketi)</item>
    /// </list>
    /// </summary>
    public static class Cli
    {
        public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
        {
            try
            {
                var o = Parse(args);
                var pack = ContentPack.Load(File.ReadAllBytes(o.Content));
                var profiles = o.Profile.HasValue ? new[] { o.Profile.Value } : Player.All;
                string text, file;
                if (o.Runs.HasValue)
                {
                    var results = profiles.Select(p => MonteCarlo.Run(pack, Options(o, p), o.Runs.Value)).ToList();
                    text = string.Concat(results.Select(MonteCarlo.Summary));
                    file = MonteCarlo.Csv(results);
                }
                else
                {
                    var results = profiles.Select(p => Simulator.Run(pack, Options(o, p))).ToList();
                    text = Report.Csv(results) + "\n" + string.Join("\n", results.Select(Report.Summary));
                    file = o.Out != null && o.Out.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? Report.Json(results) : Report.Csv(results);
                }

                stdout.Write(text);
                if (o.Out != null)
                {
                    File.WriteAllText(o.Out, file, new UTF8Encoding(false));
                    stdout.Write($"\nYazıldı: {o.Out}\n");
                }

                return 0;
            }
            catch (Exception e) when (e is ArgumentException || e is IOException || e is ContentPackException)
            {
                stderr.WriteLine("Hata: " + e.Message);
                return 2;
            }
        }

        private static SimulationOptions Options(Args o, PlayerProfile profile) => new()
        {
            Profile = profile,
            Days = o.Days,
            Seed = o.Seed,
            Incense = o.Incense,
            MaidenStories = o.MaidenStories,
        };

        private sealed class Args
        {
            public PlayerProfile? Profile { get; set; }

            public int Days { get; set; } = 30;

            public ulong Seed { get; set; } = 1;

            public bool Incense { get; set; } = true;

            public int MaidenStories { get; set; }

            public int? Runs { get; set; }

            public string? Out { get; set; }

            public string Content { get; set; } = DefaultContent();
        }

        private static Args Parse(string[] args)
        {
            var o = new Args();
            for (var i = 0; i < args.Length; i++)
            {
                string Value() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} bir değer ister.");
                switch (args[i])
                {
                    case "--profile":
                        var name = Value();
                        if (name == "all")
                        {
                            o.Profile = null;
                        }
                        else if (Player.TryParse(name, out var p))
                        {
                            o.Profile = p;
                        }
                        else
                        {
                            throw new ArgumentException($"Bilinmeyen profil: {name} (continuous, five_a_day, two_a_day, all).");
                        }

                        break;
                    case "--days":
                        o.Days = Int(Value(), "--days");
                        break;
                    case "--seed":
                        o.Seed = ulong.Parse(Value(), NumberStyles.None, CultureInfo.InvariantCulture);
                        break;
                    case "--incense":
                        var v = Value();
                        o.Incense = v switch
                        {
                            "on" => true,
                            "off" => false,
                            _ => throw new ArgumentException("--incense on ya da off."),
                        };
                        break;
                    case "--maiden-stories":
                        o.MaidenStories = Int(Value(), "--maiden-stories");
                        break;
                    case "--runs":
                        o.Runs = Int(Value(), "--runs");
                        break;
                    case "--out":
                        o.Out = Value();
                        break;
                    case "--content":
                        o.Content = Value();
                        break;
                    default:
                        throw new ArgumentException($"Bilinmeyen argüman: {args[i]}");
                }
            }

            return o;
        }

        private static int Int(string value, string name) =>
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : throw new ArgumentException($"{name} sayı olmalı.");

        /// <summary>Oyunun içerik paketi: deponun kökünden client/Assets/Resources/Content/content.json.</summary>
        public static string DefaultContent()
        {
            foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                {
                    if (File.Exists(Path.Combine(dir.FullName, "ErlikBorcu.sln")))
                    {
                        return Path.Combine(dir.FullName, "client", "Assets", "Resources", "Content", "content.json");
                    }
                }
            }

            return "content.json";
        }
    }
}
