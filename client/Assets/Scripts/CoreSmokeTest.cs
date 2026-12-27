using System;
using System.Collections.Generic;
using System.Linq;
using ErlikBorcu.Core.Anvil;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Stats;
using UnityEngine;

namespace ErlikBorcu.Client
{
    /// <summary>
    /// Test sahnelerinde ErlikBorcu.Core DLL'ini çağırır; sonucu referans değerleriyle (xorshift128+, sabit
    /// nokta, stat sırası) karşılaştırıp ekrana ve konsola yazar. IL2CPP build'inde de aynı değerleri vermelidir.
    /// Ardından içerik paketini (Resources/Content/content.json) yükler, tabloların satır sayısını yazar ve
    /// paketten sabit RNG'lerle 3 eşya üretip nadirliklerini ve affix'lerini yazar. Son olarak bir eşyayı Kara Örs'te
    /// 21 kez reroll edip olayı ve son affix'leri, sonra eritip kor miktarını yazar. En sonda içerikteki kahramanlarla
    /// 30 dakikalık bir sıradan sefer koşup öldürme, loot sayısı, kor ve derinliği yazar; ardından bir kuyruğa 3 Yol
    /// Tütsüsü kullanıp kalan günlük bütçeyi yazar. Sonra aynı takımla art arda 20 derin sefer (her biri elle başlatılıp
    /// 120 dakika sonra toplanır) koşup ölüm sayısını ve toplam loot'u yazar. En sonda Goldblack'e karşı otomatik bir
    /// boss savaşı oynayıp kaydı yeniden oynatır; tur sayısını, sonucu ve hash'i yazar. Sonra bir Karalık olay dizisi
    /// oynatıp yalnızca kademeyi (hitap ve ayna) yazar; sayı istemciye hiç çıkmaz.
    /// </summary>
    public sealed class CoreSmokeTest : MonoBehaviour
    {
        // core/ErlikBorcu.Core.Tests/XorShift128PlusTests.cs ile aynı değerler (xorshift128+, seed = 0).
        private static readonly ulong[] Expected =
        {
            0x509946A41CD733A3UL,
            0x020EE24BB357EE47UL,
            0x5FB8E9CD63BB975EUL,
        };

        public bool Passed { get; private set; }

        public string Message { get; private set; } = "";

        /// <summary>Resources içindeki paketin yolu (uzantısız); ContentBuilder çıktısının kopyası.</summary>
        public const string ContentResource = "Content/content";

        /// <summary>Paketi Resources'tan yükler. Yoksa ya da geçersizse <see cref="ContentPackException"/>.</summary>
        public static ContentPack LoadContent()
        {
            var asset = Resources.Load<TextAsset>(ContentResource);
            if (asset == null)
            {
                throw new ContentPackException($"Resources/{ContentResource}.json bulunamadı.");
            }

            return ContentPack.Load(asset.bytes);
        }

        public static string ContentSummary(ContentPack pack) =>
            $"İçerik {pack.ContentVersion}: {pack.Items.Count} eşya, {pack.Affixes.Count} affix, {pack.Layers.Count} kat, " +
            $"{pack.Bosses.Count} boss, {pack.Heroes.Count} kahraman, {pack.Barks.Count} replik, {pack.Glossary.Count} sözlük";

        /// <summary>
        /// Duman testindeki eşyaların RNG seed'leri. İstemci seed türetmez; burada yalnızca sabit değerler.
        /// Bugünkü içerikle Kat 1'de Rare, Kat 2'de Wrought, Kat 3'te Epic eşya verirler (hepsi affix'li).
        /// </summary>
        public static readonly ulong[] SmokeItemSeeds = { 15UL, 3UL, 18UL };

        /// <summary>Her seed için ilk kattan başlayarak sırayla bir kattan bir eşya üretir; satır başına bir eşya.</summary>
        public static IReadOnlyList<string> SmokeItems(ContentPack pack)
        {
            var generator = new ItemGenerator(pack);
            var lines = new List<string>();
            for (var i = 0; i < SmokeItemSeeds.Length; i++)
            {
                var layer = pack.Layers[i % pack.Layers.Count];
                lines.Add(DescribeItem(generator.Generate(layer, new XorShift128Plus(SmokeItemSeeds[i]))));
            }

            return lines;
        }

        /// <summary>Reroll duman testinin sayısı: 21. reroll Karalık olayını (ExcessiveReroll) üretir.</summary>
        public const int SmokeRerolls = BlackAnvil.ExcessiveRerollThreshold + 1;

        /// <summary>
        /// Üçüncü duman eşyasını <see cref="SmokeRerolls"/> kez reroll eder, sonra eritir. Gerçek reroll_seed
        /// sunucudadır (kol_seed istemcide yok); burada yaprak yerine sabit değerler: RerollSeed(1000 + sayaç).
        /// </summary>
        public static IReadOnlyList<string> SmokeAnvil(ContentPack pack)
        {
            var layer = pack.Layers[(SmokeItemSeeds.Length - 1) % pack.Layers.Count];
            var item = new ItemGenerator(pack).Generate(layer, new XorShift128Plus(SmokeItemSeeds[SmokeItemSeeds.Length - 1]));
            var anvil = new BlackAnvil(pack);
            var lines = new List<string>();
            long cost = 0;
            for (var i = 0; i < SmokeRerolls; i++)
            {
                var result = anvil.Reroll(item, new RerollSeed(1000UL + (ulong)item.RerollCount).CreateRandom());
                cost += result.Cost;
                foreach (var e in result.Events)
                {
                    lines.Add($"Örs: {result.Item.RerollCount}. reroll → olay {e.Kind}");
                }

                item = result.Item;
            }

            lines.Add($"Örs: {item.RerollCount} reroll ({cost} kor) sonrası {DescribeItem(item)}");
            var melt = anvil.Melt(item);
            lines.Add($"Örs: eritildi, {melt.Embers} kor{(melt.ItemDestroyed ? ", eşya yok oldu" : "")}");
            return lines;
        }

        /// <summary>Duman seferinin süresi (dakika).</summary>
        public const int SmokeExpeditionMinutes = 30;

        /// <summary>
        /// İçerikteki bütün kahramanlar, ilk katta 30 dakikalık bir sıradan sefer. Gerçek sefer_seed sunucudadır
        /// (kol_seed istemcide yok); burada sabit bir değer: SeferSeed(2026).
        /// </summary>
        public static ExpeditionState SmokeExpedition(ContentPack pack)
        {
            var team = new List<ExpeditionMember>();
            foreach (var hero in pack.Heroes)
            {
                team.Add(new ExpeditionMember(hero.Id, hero.Class, Array.Empty<ItemInstance>(), false));
            }

            var plan = new ExpeditionPlan(pack, pack.Layers[0], team, SmokeExpeditionMinutes, Depth.Zero, new SeferSeed(2026UL), Fixed.One);
            return plan.Run();
        }

        public static string DescribeExpedition(ExpeditionState state) =>
            $"Sefer {state.Plan.Layer.Id}, {state.MinutesElapsed} dk, güç {state.Plan.TeamPower}: {state.Kills} kormos, " +
            $"{state.Loot.Count} loot, {state.Embers} kor, derinlik {state.Depth}" +
            (state.IsDefeated ? ", yenilgi" : "") + (state.BossGateOpen ? ", boss kapısı açık" : "");

        /// <summary>
        /// Duman testindeki kuyruğun saati: 2026-12-28 08:00 TR (05:00 UTC), Unix UTC saniye. Gerçek saat sunucudan
        /// gelir (cihaz saati kullanılmaz); burada sabit bir an.
        /// </summary>
        public const long SmokeQueueUtcSeconds = 1798434000L;

        /// <summary>Kuyrukta duman seferini başlatır, aynı anda 3 tütsü kullanır, sonuçları ve kalan bütçeyi yazar.</summary>
        public static IReadOnlyList<string> SmokeIncense(ContentPack pack)
        {
            var plan = SmokeExpedition(pack).Plan;
            var longPlan = new ExpeditionPlan(pack, plan.Layer, plan.Team, 24 * 60, Depth.Zero, plan.Seed!.Value, Fixed.One);
            var now = SmokeQueueUtcSeconds;
            var queue = ExpeditionQueue.Create(now).Start(longPlan, now, false);
            var lines = new List<string>();
            for (var i = 0; i < 3; i++)
            {
                var result = queue.UseIncense(now, false);
                queue = result.Queue;
                lines.Add($"Tütsü {i + 1}: {result.Status}, {result.MinutesCompleted} dk");
            }

            lines.Add($"Kuyruk: {GameDay.FromUtcSeconds(now)}, sefer {queue.Expedition!.MinutesElapsed} dk, " +
                      $"kalan bütçe {queue.BudgetRemaining(now)} dk");
            return lines;
        }

        /// <summary>Duman testindeki derin sefer sayısı.</summary>
        public const int SmokeDeepCount = 20;

        /// <summary>
        /// İçerikteki kahramanlarla ilk katta 20 derin sefer: her biri yuvada elle başlatılır, 120 dakika sonra
        /// toplanır; ganimet ve kor envantere geçer. deep_seed sunucudadır; burada sabit değerler DeepSeed(2026 + i).
        /// Göm ya da erit kararı F2-04'te olduğundan ölüm yeni derin seferi kilitler: her sefer kendi panosunda koşar ve
        /// ilk ölümden sonra kilidin sonucu yazılır.
        /// </summary>
        public static string SmokeDeep(ContentPack pack)
        {
            var team = SmokeExpedition(pack).Plan.Team;
            var queue = ExpeditionQueue.Create(SmokeQueueUtcSeconds);
            var now = SmokeQueueUtcSeconds;
            int deaths = 0, loot = 0;
            long kills = 0, embers = 0;
            var afterDeath = ExpeditionStartError.None;
            var board = new ExpeditionBoard(new[] { queue }, DeepSlot.Empty);
            for (var i = 0; i < SmokeDeepCount; i++)
            {
                board = new ExpeditionBoard(new[] { queue }, DeepSlot.Empty);
                var plan = new DeepExpeditionPlan(pack, pack.Layers[0], team, Depth.Zero, new DeepSeed(2026UL + (ulong)i), Fixed.One);
                var start = board.StartDeep(plan, now);
                if (!start.Accepted)
                {
                    return $"Derin sefer {i + 1}: reddedildi ({start.Error})";
                }

                now += DeepRules.DurationMinutes * 60L;
                board = start.Board.CollectDeep(now, out var result);
                if (result.Died && deaths++ == 0)
                {
                    afterDeath = board.StartDeep(plan, now).Error;
                }

                loot += result.Expedition.Loot.Count;
                kills += result.Expedition.Kills;
                embers += board.Inventory.Embers;
            }

            return $"Derin sefer: {SmokeDeepCount} sefer, {deaths} ölüm, {kills} kormos, {loot} loot, {embers} kor; " +
                   $"ölümden sonra yeni derin sefer {afterDeath}; tütsü {board.Deep.IncenseClosedReason}, " +
                   $"kuyruk bütçesi {board.Queues[0].BudgetRemaining(SmokeQueueUtcSeconds)} dk";
        }

        /// <summary>
        /// Goldblack'e (Kat 1 boss'u) karşı içerikteki kahramanlarla otomatik boss savaşı. Otomatik oyuncu girdi kaydı
        /// üretir, kayıt yeniden oynatıcıdan geçer (F2-06'da sunucunun yapacağı gibi). boss_seed sunucudadır; burada
        /// sabit bir değer: BossSeed(2026).
        /// </summary>
        public static string SmokeBoss(ContentPack pack)
        {
            var boss = BattleBalance.For(pack.Bosses[0]);
            var initial = BattleState.Create(boss, SmokeExpedition(pack).Plan.Team, Fixed.One);
            var seed = new BossSeed(2026UL);
            var log = AutoPlayer.Play(seed, initial);
            var replay = BattleReplay.Run(seed, initial, BattleLog.Decode(BattleLog.Encode(log)));
            if (!replay.IsValid)
            {
                return $"Boss {boss.Name}: kayıt reddedildi ({replay.Error} @{replay.ErrorIndex})";
            }

            var result = replay.Result;
            return $"Boss {boss.Name}: {result.Outcome}, {result.Rounds} tur, {log.Count} girdi, " +
                   $"ayakta {result.Survivors.Count}/{initial.Heroes.Count}, hash {result.Hash.Substring(0, 16)}";
        }

        /// <summary>
        /// İlk kuşakta bir olay dizisi: iki yalan, aşırı reroll, tam ata seti, ölen bir kahramanı eritmek ve ikinci kez
        /// aynı set (bir kez kuralı). Yalnızca kademe yazılır; Karalık sayısı Core'da internal'dır, istemci okuyamaz.
        /// </summary>
        public static string SmokeBlackening(ContentPack pack)
        {
            var hero = pack.Heroes[0].Id;
            var set = pack.Bosses[0].SetId;
            var b = Blackening.FirstGeneration();
            var events = new[]
            {
                BlackeningOccurrence.LieToHero(hero),
                BlackeningOccurrence.LieToHero(hero),
                BlackeningOccurrence.ExcessiveReroll(new ItemId("item_0001")),
                BlackeningOccurrence.FullAncestorSet(set),
                BlackeningOccurrence.MeltFallenHero(hero),
                BlackeningOccurrence.FullAncestorSet(set),
            };
            var skipped = 0;
            foreach (var e in events)
            {
                b = b.Apply(e, out var outcome);
                skipped += outcome == BlackeningOutcome.Applied ? 0 : 1;
            }

            return $"Karalık kademesi: {b.Tier}, hitap {b.CrowAddress}, ayna {b.MirrorFace}" +
                   (skipped > 0 ? ", bir kez kuralı işledi" : "");
        }

        public static string DescribeItem(ItemInstance item)
        {
            var affixes = item.Affixes.Count == 0
                ? "affix yok"
                : string.Join(", ", item.Affixes.Select(a => $"{a.Affix.Name} {a.Affix.Stat} +{a.Value * Fixed.FromInt(100)}%"));
            var name = item.BaseItem?.Name ?? item.Slot.ToString();
            return $"Eşya {item.Id}: {item.Rarity} {name} ({item.SourceLayer}) — {affixes}";
        }

        public static bool CoreMatchesReference()
        {
            var rng = new XorShift128Plus(0);
            foreach (var expected in Expected)
            {
                if (rng.NextULong() != expected)
                {
                    return false;
                }
            }

            return FixedMatchesReference();
        }

        // core/ErlikBorcu.Core.Tests/FixedTests.cs ve StatCalculatorTests.cs ile aynı değerler.
        private static bool FixedMatchesReference()
        {
            if (Fixed.FromRatio(2, 3).Raw != 666_667 || Fixed.FromRatio(-2, 3).Raw != -666_667)
            {
                return false;
            }

            // 128 bitlik ara çarpım.
            if ((Fixed.FromRaw(3_037_000_499_975_000L) * Fixed.FromInt(3)).Raw != 9_111_001_499_925_000L)
            {
                return false;
            }

            // Her çarpan adımında yuvarlama, geliş sırasından bağımsız: 0.999999.
            var mods = new[]
            {
                StatModifier.Multiplier(StatType.Damage, Fixed.FromInt(3)),
                StatModifier.Multiplier(StatType.Damage, Fixed.FromRatio(1, 7)),
                StatModifier.Multiplier(StatType.Damage, Fixed.FromRatio(1, 3)),
            };
            return StatCalculator.Compute(StatType.Damage, Fixed.FromInt(7), mods).Raw == 999_999;
        }

        private void Start()
        {
            Passed = CoreMatchesReference();
            Message = Passed ? "ErlikBorcu.Core: OK" : "ErlikBorcu.Core: HATALI SONUÇ";

            try
            {
                var pack = LoadContent();
                Message += "\n" + ContentSummary(pack);
                foreach (var line in SmokeItems(pack).Concat(SmokeAnvil(pack)).Append(DescribeExpedition(SmokeExpedition(pack))).Concat(SmokeIncense(pack)).Append(SmokeDeep(pack)).Append(SmokeBoss(pack)).Append(SmokeBlackening(pack)))
                {
                    Message += "\n" + line;
                }
            }
            catch (Exception e) when (e is ContentPackException)
            {
                Passed = false;
                Message += "\nİçerik: " + e.Message;
            }

            if (Passed)
            {
                Debug.Log(Message, this);
            }
            else
            {
                Debug.LogError(Message, this);
            }
        }

        /// <summary>Geliştirici düğmesi: F1-11 determinizm setini koşar; hash ekrana ve logcat'e (DETERMINISM_HASH=) yazılır.</summary>
        public string RunDeterminism()
        {
            var line = DeterminismRunner.Run(out _);
            Message += "\n" + line;
            Debug.Log(line, this);
            return line;
        }

        private void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, Screen.height / 30), wordWrap = true };
            GUI.Label(new Rect(16, 16, Screen.width - 32, Screen.height * 0.75f), Message, style);
            var button = new GUIStyle(GUI.skin.button) { fontSize = style.fontSize };
            var height = Mathf.Max(48, Screen.height / 14f);
            if (GUI.Button(new Rect(16, Screen.height - height - 16, Screen.width - 32, height), "Determinizm testi (1000 senaryo)", button))
            {
                RunDeterminism();
            }
        }
    }
}
