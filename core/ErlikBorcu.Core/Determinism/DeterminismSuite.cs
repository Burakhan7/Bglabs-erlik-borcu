using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ErlikBorcu.Core.Anvil;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Core.Hashing;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Trust;

namespace ErlikBorcu.Core.Determinism
{
    /// <summary>Senaryo türü.</summary>
    public enum ScenarioKind
    {
        Ordinary = 0,
        Deep = 1,
        Boss = 2,
        Items = 3,
        Anvil = 4,
        Budget = 5,
        Blackening = 6,
    }

    /// <summary>Bir senaryonun kanonik kaydı ve özeti.</summary>
    public sealed class ScenarioResult
    {
        internal ScenarioResult(int index, ScenarioKind kind, string record)
        {
            Index = index;
            Kind = kind;
            Record = record;
            Digest = Sha256.HexOf(record).Substring(0, 16);
        }

        public int Index { get; }

        public ScenarioKind Kind { get; }

        /// <summary>Kanonik kayıt: <c>0042|Ordinary|…</c>.</summary>
        public string Record { get; }

        /// <summary>Kaydın SHA-256'sının ilk 16 hanesi.</summary>
        public string Digest { get; }
    }

    /// <summary>
    /// Determinizm senaryo seti (F1-11): sabit kök seed'den türeyen 1 000 simülasyon. .NET testi, IL2CPP masaüstü
    /// oyuncusu (CI) ve Android aynı seti koşar; sonuç core/determinism/golden.txt ile karşılaştırılır.
    /// İçerik paketi Core'a gömülü test paketidir (core/ErlikBorcu.Core.Tests/TestData/item-pack.json); oyunun gerçek
    /// içeriği değiştikçe hash değişmesin diye.
    /// </summary>
    public static class DeterminismSuite
    {
        public const int Count = 1000;

        /// <summary>Kök kol seed'i (Python referanslarındaki KOL).</summary>
        internal const ulong RootKol = 20261222;

        /// <summary>Türlerin indeks aralıkları: [başlangıç, bitiş).</summary>
        private static readonly (ScenarioKind Kind, int Start, int End)[] Ranges =
        {
            (ScenarioKind.Ordinary, 0, 250),
            (ScenarioKind.Deep, 250, 400),
            (ScenarioKind.Boss, 400, 600),
            (ScenarioKind.Items, 600, 750),
            (ScenarioKind.Anvil, 750, 850),
            (ScenarioKind.Budget, 850, 950),
            (ScenarioKind.Blackening, 950, 1000),
        };

        private const string PackResource = "ErlikBorcu.Core.Determinism.scenario-pack.json";

        public static ScenarioKind KindOf(int index)
        {
            foreach (var r in Ranges)
            {
                if (index >= r.Start && index < r.End)
                {
                    return r.Kind;
                }
            }

            throw new ArgumentOutOfRangeException(nameof(index));
        }

        /// <summary>Gömülü senaryo paketi.</summary>
        public static ContentPack LoadPack()
        {
            using (var stream = typeof(DeterminismSuite).Assembly.GetManifestResourceStream(PackResource)
                ?? throw new InvalidOperationException($"Gömülü kaynak yok: {PackResource}"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                return ContentPack.Load(reader.ReadToEnd());
            }
        }

        /// <summary>Bütün seti koşar.</summary>
        public static DeterminismReport Run() => Run(-1);

        /// <summary>
        /// Seti koşar; <paramref name="tampered"/> numaralı senaryonun tek bir girdisi (seed numarası) bir artırılır.
        /// Bilerek kırma testi içindir.
        /// </summary>
        internal static DeterminismReport Run(int tampered)
        {
            var context = new Context(LoadPack());
            var results = new List<ScenarioResult>(Count);
            for (var i = 0; i < Count; i++)
            {
                results.Add(RunScenario(context, i, i == tampered ? 1 : 0));
            }

            return new DeterminismReport(results);
        }

        private sealed class Context
        {
            public Context(ContentPack pack)
            {
                Pack = pack;
                Kol = new KolSeed(RootKol);
                Descent = Kol.Gen(0).Descent(0);
                Generator = new ItemGenerator(pack);
                Anvil = new BlackAnvil(pack);
                Goldblack = BattleBalance.For(pack.Bosses[0]);
                ItemInstance Drop(int layer, ulong minute) => Generator.Generate(pack.Layers[layer], Descent.Sefer(1).Minute(minute).CreateRandom());
                Blade = Drop(0, 10);
                Mail = Drop(0, 2336);
                Ring = Drop(1, 31);
            }

            public ContentPack Pack { get; }

            public KolSeed Kol { get; }

            public DescentSeed Descent { get; }

            public ItemGenerator Generator { get; }

            public BlackAnvil Anvil { get; }

            public BossDefinition Goldblack { get; }

            public ItemInstance Blade { get; }

            public ItemInstance Mail { get; }

            public ItemInstance Ring { get; }
        }

        private static ScenarioResult RunScenario(Context c, int index, int salt)
        {
            var kind = KindOf(index);
            string payload;
            switch (kind)
            {
                case ScenarioKind.Ordinary:
                    payload = Ordinary(c, index, salt);
                    break;
                case ScenarioKind.Deep:
                    payload = Deep(c, index - 250, salt);
                    break;
                case ScenarioKind.Boss:
                    payload = Boss(c, index - 400, salt);
                    break;
                case ScenarioKind.Items:
                    payload = Items(c, index - 600, salt);
                    break;
                case ScenarioKind.Anvil:
                    payload = AnvilScenario(c, index - 750, salt);
                    break;
                case ScenarioKind.Budget:
                    payload = Budget(c, index - 850, salt);
                    break;
                default:
                    payload = BlackeningScenario(c, index - 950, salt);
                    break;
            }

            return new ScenarioResult(index, kind, index.ToString("D4", System.Globalization.CultureInfo.InvariantCulture) + "|" + kind + "|" + payload);
        }

        /// <summary>
        /// j'ye göre takım: 1-4 kişi; sınıf (h + j) mod 4, yaralı (j + h) mod 5 = 0, güven (j · h) mod 6.
        /// Her eşya en çok bir kahramanda: 1. kahraman j mod 3 ≠ 2 ise kılıç, 2. kahraman j mod 3 ≠ 1 ise zırh,
        /// 3. kahraman j çiftse yüzük.
        /// </summary>
        private static ExpeditionMember[] Team(Context c, int j)
        {
            var size = 1 + j % 4;
            var team = new ExpeditionMember[size];
            for (var h = 1; h <= size; h++)
            {
                var gear = new List<ItemInstance>();
                if (h == 1 && j % 3 != 2)
                {
                    gear.Add(c.Blade);
                }

                if (h == 2 && j % 3 != 1)
                {
                    gear.Add(c.Mail);
                }

                if (h == 3 && j % 2 == 0)
                {
                    gear.Add(c.Ring);
                }

                team[h - 1] = new ExpeditionMember(new HeroId("hero_" + h.ToString("D4", System.Globalization.CultureInfo.InvariantCulture)),
                    (HeroClass)((h + j) % 4), gear, (j + h) % 5 == 0, new HeroTrust(j * h % 6));
            }

            return team;
        }

        private static Fixed Multiplier(int j) => j % 5 == 0 ? Fixed.FromPercent(150) : Fixed.One;

        private static string Ordinary(Context c, int i, int salt)
        {
            var plan = new ExpeditionPlan(c.Pack, c.Pack.Layers[i % 3], Team(c, i), 1 + i * 37 % 120, Depth.FromBasisPoints(i * 997 % 10001),
                c.Descent.Sefer((ulong)(100000 + i + salt)), Multiplier(i));
            return Canonical.Expedition(plan.Run());
        }

        private static string Deep(Context c, int j, int salt)
        {
            var plan = new DeepExpeditionPlan(c.Pack, c.Pack.Layers[j % 3], Team(c, j), Depth.FromBasisPoints(j * 613 % 10001),
                c.Descent.Deep((ulong)(200000 + j + salt)), Multiplier(j));
            return Canonical.Expedition(plan.Expedition.Run()) + "|" + Canonical.Bool(plan.Dies) + "|" + (plan.Victim?.Hero.Value ?? "-");
        }

        private static string Boss(Context c, int j, int salt)
        {
            var initial = BattleState.Create(c.Goldblack, Team(c, j), j % 7 == 0 ? Fixed.FromPercent(120) : Fixed.One);
            var seed = c.Descent.Boss(1, (ulong)(300000 + j + salt));
            IReadOnlyList<TurnInput> log = j % 5 == 4 ? AttackOnly(seed, initial) : AutoPlayer.Play(seed, initial);
            var replay = BattleReplay.Run(seed, initial, log);
            return replay.IsValid ? Canonical.Battle(replay.Result!, log.Count) : "invalid|" + replay.Error;
        }

        /// <summary>Her sırada saldıran oyuncu.</summary>
        private static IReadOnlyList<TurnInput> AttackOnly(BossSeed seed, BattleState initial)
        {
            var rng = seed.CreateRandom();
            var state = BattleRules.Begin(initial, rng).State;
            var log = new List<TurnInput>();
            while (!state.IsOver)
            {
                var input = TurnInput.Attack(state.CurrentHero!.Id);
                log.Add(input);
                state = BattleRules.Resolve(state, input, rng).State;
            }

            return log;
        }

        private static string Items(Context c, int j, int salt)
        {
            var rng = c.Descent.Sefer((ulong)(400000 + j + salt)).Minute(0).CreateRandom();
            var items = new List<string>();
            for (var k = 0; k < 4; k++)
            {
                items.Add(Canonical.Item(c.Generator.Generate(c.Pack.Layers[(j + k) % 3], rng)));
            }

            return string.Join(";", items);
        }

        private static string AnvilScenario(Context c, int j, int salt)
        {
            var item = c.Generator.Generate(c.Pack.Layers[j % 3], c.Descent.Sefer((ulong)(500000 + j + salt)).Minute(0).CreateRandom());
            long cost = 0;
            var events = 0;
            var rerolls = GenerationRerolls.Empty;
            for (var k = 0; k < j % 25 && c.Anvil.CanReroll(item); k++)
            {
                var result = c.Anvil.Reroll(item, c.Kol.Reroll(item.Id.Value, (ulong)item.RerollCount).CreateRandom());
                cost += result.Cost;
                events += result.Events.Count;
                rerolls = rerolls.Record(result);
                item = result.Item;
            }

            var melt = c.Anvil.Melt(item);
            return string.Join("|", Canonical.Item(item), Canonical.Int(item.RerollCount), Canonical.Int(cost), Canonical.Int(events),
                Canonical.Int(rerolls.Total), Canonical.Int(melt.Embers));
        }

        private static string Budget(Context c, int j, int salt)
        {
            var lamp = j % 2 == 1;
            var t0 = 1798434000L + j * 7L * 3600;
            var plan = new ExpeditionPlan(c.Pack, c.Pack.Layers[0], Team(c, j), 5000, Depth.Zero, c.Descent.Sefer((ulong)(600000 + j + salt)), Fixed.One);
            var queue = ExpeditionQueue.Create(t0).Start(plan, t0, lamp);
            var parts = new List<string>();
            for (var k = 0; k < j % 4; k++)
            {
                var r = queue.UseIncense(t0, lamp);
                queue = r.Queue;
                parts.Add(r.Status + ":" + Canonical.Int(r.MinutesCompleted));
            }

            var t1 = t0 + 60L * (60 + j * 911 % 3000);
            queue = queue.Advance(t1, lamp);
            parts.Add(Canonical.Int(queue.Expedition!.MinutesElapsed) + ":" + Canonical.Int(queue.BudgetRemaining(t1)));
            queue = queue.Visit(t1, lamp);
            var t2 = t1 + 2L * 86400;
            queue = queue.Advance(t2, lamp);
            var late = queue.UseIncense(t2, lamp);
            queue = late.Queue;
            parts.Add(late.Status + ":" + late.ClosedReason + ":" + Canonical.Int(late.MinutesCompleted));
            var s = queue.Expedition!;
            parts.Add(string.Join(":", Canonical.Int(s.MinutesElapsed), Canonical.Int(s.Kills), Canonical.Int(s.Loot.Count), Canonical.Int(s.Embers),
                Canonical.Int(queue.BudgetRemaining(t2)), GameDay.FromUtcSeconds(t2).SeedValue.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            return string.Join(",", parts);
        }

        /// <summary>
        /// Rastgele olay dizisi: 40 Karalık olayı (arada kuşak değişimi), 25 Ysolde olayı, 10 kahraman güveni olayı.
        /// Çekişler <c>H(kol, GEN, 900000 + j)</c> akışından.
        /// </summary>
        private static string BlackeningScenario(Context c, int j, int salt)
        {
            var rng = new XorShift128Plus(SeedHash.H(RootKol, SeedTag.Gen, (ulong)(900000 + j + salt)));
            var b = Blackening.FirstGeneration();
            var steps = new List<string>();
            for (var k = 0; k < 40; k++)
            {
                var r = rng.NextInt(24);
                var subject = rng.NextInt(3) + 1;
                if (r >= 22)
                {
                    b = b.NextGeneration(r == 22 ? HeirLetter.PayTheDebt : HeirLetter.TellTheTruth);
                    steps.Add("G" + Canonical.Int(r - 22) + ":" + Canonical.Int(b.Value));
                    continue;
                }

                var kind = (BlackeningEvent)(r % 11);
                b = b.Apply(Occurrence(kind, subject), out var outcome);
                steps.Add(Canonical.Int((int)kind) + ":" + Canonical.Int((int)outcome) + ":" + Canonical.Int(b.Value));
            }

            var ysolde = YsoldeTrust.NotYetArrived;
            var ys = new List<string>();
            for (var k = 0; k < 25; k++)
            {
                var r = rng.NextInt(6);
                if (r == 5)
                {
                    ysolde = ysolde.Arrive();
                    ys.Add("A:" + Canonical.Int(ysolde.Value));
                    continue;
                }

                ysolde = ysolde.Apply((YsoldeTrustEvent)r, out var outcome);
                ys.Add(Canonical.Int(r) + ":" + Canonical.Int((int)outcome) + ":" + Canonical.Int(ysolde.Value));
            }

            var trust = HeroTrust.None;
            var hs = new List<string>();
            for (var k = 0; k < 10; k++)
            {
                trust = trust.Apply((HeroTrustEvent)rng.NextInt(4));
                hs.Add(Canonical.Int(trust.Value));
            }

            return "B=" + string.Join(",", steps) + ";Y=" + string.Join(",", ys) + ";H=" + string.Join(",", hs) + ";T=" + b.Tier;
        }

        private static BlackeningOccurrence Occurrence(BlackeningEvent kind, int subject)
        {
            var n = subject.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
            return kind switch
            {
                BlackeningEvent.MeltFallenHero => BlackeningOccurrence.MeltFallenHero(new HeroId("hero_" + n)),
                BlackeningEvent.BuryFallenHero => BlackeningOccurrence.BuryFallenHero(new HeroId("hero_" + n)),
                BlackeningEvent.LieToHero => BlackeningOccurrence.LieToHero(new HeroId("hero_" + n)),
                BlackeningEvent.ExcessiveReroll => BlackeningOccurrence.ExcessiveReroll(new ItemInstanceId((ulong)subject)),
                BlackeningEvent.FullAncestorSet => BlackeningOccurrence.FullAncestorSet(new SetId("set_" + n)),
                BlackeningEvent.Floor3Sacrifice => BlackeningOccurrence.Floor3Sacrifice,
                BlackeningEvent.Floor3Refusal => BlackeningOccurrence.Floor3Refusal,
                BlackeningEvent.Floor6Bargain => BlackeningOccurrence.Floor6Bargain,
                BlackeningEvent.BlackMaidenStoryCompleted => BlackeningOccurrence.BlackMaidenStoryCompleted(new LayerId("kat_" + n)),
                BlackeningEvent.WriteTheName => BlackeningOccurrence.WriteTheName(new LayerId("kat_" + n)),
                _ => BlackeningOccurrence.RememberTheName(new LayerId("kat_" + n)),
            };
        }
    }

    /// <summary>İlk farkın yeri.</summary>
    public sealed class DeterminismMismatch
    {
        internal DeterminismMismatch(int index, ScenarioKind? kind, string expected, string actual)
        {
            Index = index;
            Kind = kind;
            Expected = expected;
            Actual = actual;
        }

        /// <summary>İlk farklı senaryonun numarası; fark senaryo satırlarında değilse -1.</summary>
        public int Index { get; }

        public ScenarioKind? Kind { get; }

        public string Expected { get; }

        public string Actual { get; }

        public override string ToString() => Index >= 0
            ? $"İlk fark: senaryo {Index} ({Kind}); beklenen {Expected}, çıkan {Actual}"
            : $"Fark: beklenen \"{Expected}\", çıkan \"{Actual}\"";
    }

    /// <summary>
    /// Setin sonucu. Altın dosya biçimi (<see cref="ToGoldenText"/>): yorum satırları <c>#</c> ile başlar;
    /// <c>suite &lt;64 hane&gt;</c>, <c>count &lt;n&gt;</c>, sonra her senaryo için <c>&lt;numara&gt; &lt;tür&gt; &lt;özet&gt;</c>.
    /// Set hash'i = her kaydın sonuna <c>\n</c> eklenip birleştirilmesinin SHA-256'sı.
    /// </summary>
    public sealed class DeterminismReport
    {
        internal DeterminismReport(IReadOnlyList<ScenarioResult> scenarios)
        {
            Scenarios = scenarios;
            var all = new StringBuilder();
            foreach (var s in scenarios)
            {
                all.Append(s.Record).Append('\n');
            }

            Hash = Sha256.HexOf(all.ToString());
        }

        public IReadOnlyList<ScenarioResult> Scenarios { get; }

        public string Hash { get; }

        public string ToGoldenText()
        {
            var sb = new StringBuilder();
            sb.Append("# Determinizm altın hash'i (F1-11). Kurallar ya da senaryo seti değişirse bilinçli olarak yeniden üretilir:\n");
            sb.Append("#   ERLIK_WRITE_GOLDEN=1 dotnet test core/ErlikBorcu.Core.Tests --filter DeterminismSuiteTests\n");
            sb.Append("# PR açıklamasında neden değiştiği yazılır.\n");
            sb.Append("suite ").Append(Hash).Append('\n');
            sb.Append("count ").Append(Canonical.Int(Scenarios.Count)).Append('\n');
            foreach (var s in Scenarios)
            {
                sb.Append(s.Index.ToString("D4", System.Globalization.CultureInfo.InvariantCulture)).Append(' ').Append(s.Kind).Append(' ')
                    .Append(s.Digest).Append('\n');
            }

            return sb.ToString();
        }

        /// <summary>Altın metinle karşılaştırır; aynıysa null, değilse ilk fark (önce senaryo satırları, sonra set hash'i).</summary>
        public DeterminismMismatch? CompareTo(string goldenText)
        {
            var expected = Meaningful(goldenText);
            var actual = Meaningful(ToGoldenText());
            for (var i = 0; i < Math.Max(expected.Count, actual.Count); i++)
            {
                var e = i < expected.Count ? expected[i] : "(yok)";
                var a = i < actual.Count ? actual[i] : "(yok)";
                if (e == a || i < 2)
                {
                    continue;
                }

                var index = i - 2;
                return new DeterminismMismatch(index, index < Scenarios.Count ? Scenarios[index].Kind : (ScenarioKind?)null, e, a);
            }

            for (var i = 0; i < Math.Min(2, Math.Max(expected.Count, actual.Count)); i++)
            {
                var e = i < expected.Count ? expected[i] : "(yok)";
                var a = i < actual.Count ? actual[i] : "(yok)";
                if (e != a)
                {
                    return new DeterminismMismatch(-1, null, e, a);
                }
            }

            return null;
        }

        private static List<string> Meaningful(string text)
        {
            var lines = new List<string>();
            foreach (var raw in (text ?? string.Empty).Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length > 0 && line[0] != '#')
                {
                    lines.Add(line);
                }
            }

            return lines;
        }
    }
}
