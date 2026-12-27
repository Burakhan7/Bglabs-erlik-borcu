using System.Security.Cryptography;
using System.Text;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Tests;

public class DailyBudgetTests
{
    private static readonly Lazy<ContentPack> Pack = new(() => ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath)));

    private static ContentPack P => Pack.Value;

    private static readonly KolSeed Kol = new(20261222);

    /// <summary>Türkiye saati (UTC+3, sabit) → Unix UTC saniye. Testte DateTimeOffset serbest; çekirdekte yok.</summary>
    private static long Tr(int y, int mo, int d, int h, int mi) =>
        new DateTimeOffset(y, mo, d, h, mi, 0, TimeSpan.FromHours(3)).ToUnixTimeSeconds();

    /// <summary>Kat 1'de yenilmeyen takım (güç 86), uzun bir sefer.</summary>
    private static ExpeditionPlan LongPlan(int minutes = 5000, ulong sefer = 400) =>
        new(P, P.Layers[0], new[]
        {
            new ExpeditionMember(new HeroId("hero_0001"), HeroClass.Vanguard, Array.Empty<ItemInstance>(), false),
            new ExpeditionMember(new HeroId("hero_0002"), HeroClass.Hunter, Array.Empty<ItemInstance>(), false),
            new ExpeditionMember(new HeroId("hero_0003"), HeroClass.Wolf, Array.Empty<ItemInstance>(), false),
        }, minutes, Depth.Zero, Kol.Gen(0).Descent(0).Sefer(sefer), Fixed.One);

    private static ExpeditionQueue Started(long at, ExpeditionPlan? plan = null, bool lamp = false) =>
        ExpeditionQueue.Create(at).Start(plan ?? LongPlan(), at, lamp);

    private static string Loot(ExpeditionState s) =>
        $"{s.MinutesElapsed}|{s.Kills}|{s.Loot.Count}|{s.Embers}|" +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", s.Loot.Select(ItemGeneratorTests.Describe)))));

    // ---- Python referansı (tools/reference/daily_budget_ref.py) ----

    [Fact]
    public void ReferenceVector_OneDay()
    {
        var expected = new[]
        {
            "start|1798434000|day=20815|used=0|elapsed=0|-",
            "visit|1798484400|day=20815|used=720|elapsed=720|-",
            "incense|1798484400|day=20815|used=840|elapsed=840|Completed:120",
            "incense|1798484400|day=20815|used=960|elapsed=960|Completed:120",
            "incense|1798484400|day=20815|used=1080|elapsed=1080|Completed:120",
            "incense|1798484700|day=20815|used=1205|elapsed=1205|Completed:120",
            "advance|1798505940|day=20815|used=1440|elapsed=1440|-",
            "incense|1798505940|day=20815|used=1440|elapsed=1440|Closed:BudgetExhausted",
            "incense|1798506000|day=20816|used=120|elapsed=1560|Completed:120",
            "advance|1798525800|day=20816|used=450|elapsed=1890|-",
            "86000000|-|1890|22680|550|e1efde65090bac50|22680|10000|1|0|000",
        };

        var events = new (string Kind, long At)[]
        {
            ("start", Tr(2026, 12, 28, 8, 0)), ("visit", Tr(2026, 12, 28, 22, 0)),
            ("incense", Tr(2026, 12, 28, 22, 0)), ("incense", Tr(2026, 12, 28, 22, 0)), ("incense", Tr(2026, 12, 28, 22, 0)),
            ("incense", Tr(2026, 12, 28, 22, 5)), ("advance", Tr(2026, 12, 29, 3, 59)), ("incense", Tr(2026, 12, 29, 3, 59)),
            ("incense", Tr(2026, 12, 29, 4, 0)), ("advance", Tr(2026, 12, 29, 9, 30)),
        };

        var plan = LongPlan(2000);
        var queue = ExpeditionQueue.Create(events[0].At);
        var actual = new List<string>();
        foreach (var (kind, at) in events)
        {
            var result = "-";
            switch (kind)
            {
                case "start": queue = queue.Start(plan, at, false); break;
                case "visit": queue = queue.Visit(at, false); break;
                case "advance": queue = queue.Advance(at, false); break;
                default:
                    var r = queue.UseIncense(at, false);
                    queue = r.Queue;
                    result = r.Status == IncenseStatus.Closed ? $"Closed:{r.ClosedReason}" : $"{r.Status}:{r.MinutesCompleted}";
                    break;
            }

            var day = GameDay.FromUtcSeconds(at);
            actual.Add($"{kind}|{at}|day={day.Number}|used={queue.Budget.UsedOn(day)}|elapsed={queue.Expedition!.MinutesElapsed}|{result}");
        }

        var s = queue.Expedition!;
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join("\n", s.Loot.Select(ItemGeneratorTests.Describe))))).ToLowerInvariant()[..16];
        actual.Add($"{s.Plan.TeamPower.Raw}|-|{s.MinutesElapsed}|{s.Kills}|{s.Loot.Count}|{digest}|{s.Embers}|" +
                   $"{s.Depth.BasisPoints}|{(s.BossGateOpen ? 1 : 0)}|0|000");

        Assert.Equal(expected, actual);
    }

    // ---- Sürekli oynayan oyuncu: tütsü toplamı artırmaz ----

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ContinuousPlayer_DailyTotalIsTheSame_WithAndWithoutIncense(int days)
    {
        var start = Tr(2026, 12, 28, 4, 0);
        var end = start + days * GameDay.SecondsPerDay;

        ExpeditionState Play(bool incense)
        {
            var queue = Started(start);
            for (var t = start; t <= end; t += 30 * 60) // her yarım saatte bir bakar
            {
                queue = queue.Visit(t, false);
                var sinceRollover = (t - start) % GameDay.SecondsPerDay;
                if (incense && (sinceRollover == 4 * 3600 || sinceRollover == 11 * 3600) && t < end) // 08:00 ve 15:00
                {
                    for (var i = 0; i < 3; i++)
                    {
                        var r = queue.UseIncense(t, false);
                        Assert.Equal(IncenseStatus.Completed, r.Status);
                        queue = r.Queue;
                    }
                }
            }

            return queue.Expedition!;
        }

        var without = Play(false);
        var with = Play(true);
        Assert.Equal(days * 1440, without.MinutesElapsed);
        Assert.Equal(Loot(without), Loot(with)); // aynı dakikalar, aynı ganimet: tütsü yalnızca öne çeker
    }

    [Fact]
    public void Incense_PullsLootForward_ButTheQueueWaitsUntilRollover()
    {
        var start = Tr(2026, 12, 28, 4, 0);
        var queue = Started(start);
        for (var i = 0; i < 6; i++)
        {
            queue = queue.UseIncense(start, false).Queue; // 12 saat öne
        }

        Assert.Equal(720, queue.Expedition!.MinutesElapsed);
        Assert.Equal(1440, queue.Advance(Tr(2026, 12, 28, 16, 0), false).Expedition!.MinutesElapsed); // 12 saat gerçek zaman
        var stalled = queue.Advance(Tr(2026, 12, 29, 3, 59), false);
        Assert.Equal(1440, stalled.Expedition!.MinutesElapsed); // bütçe doldu, 16:00'dan beri bekliyor
        Assert.Equal(0, stalled.BudgetRemaining(Tr(2026, 12, 29, 3, 59)));
    }

    // ---- Günde iki kez bakan oyuncu: tütsü çevrimdışı sınırın kaybettirdiğini geri verir ----

    [Fact]
    public void TwiceADayPlayer_IncenseRecoversTheHoursLostToTheOfflineCap()
    {
        var start = Tr(2026, 12, 28, 4, 0);
        var evening = Tr(2026, 12, 28, 20, 0);
        var rollover = Tr(2026, 12, 29, 4, 0);

        // Sürekli oynayan: bütün gün.
        var continuous = Started(start);
        for (var t = start; t <= rollover; t += 3600)
        {
            continuous = continuous.Visit(t, false);
        }

        // 04:00 ve 20:00'de bakan: 04:00 + 12 saat = 16:00'da durur; 16:00-20:00 kaybolur (240 dk).
        ExpeditionQueue TwiceADay(int incense)
        {
            var q = Started(start).Visit(evening, false);
            Assert.Equal(720, q.Expedition!.MinutesElapsed);
            Assert.Equal(1440 - 720, q.BudgetRemaining(evening)); // kayıp saatler bütçede duruyor
            for (var i = 0; i < incense; i++)
            {
                q = q.UseIncense(evening, false).Queue;
            }

            return q.Advance(rollover, false);
        }

        var noIncense = TwiceADay(0);
        var twoIncense = TwiceADay(2);
        Assert.Equal(1440, continuous.Expedition!.MinutesElapsed);
        Assert.Equal(1200, noIncense.Expedition!.MinutesElapsed);
        Assert.Equal(Loot(continuous.Expedition), Loot(twoIncense.Expedition!)); // 2 tütsü = kayıp 4 saat geri
        Assert.Equal(1440, twoIncense.BudgetRemaining(rollover)); // yeni gün
    }

    // ---- Gün dönümü 04:00 TR ----

    [Fact]
    public void Rollover_IsAt0400TurkeyTime_Between0359And0400()
    {
        var before = Tr(2026, 12, 29, 3, 59);
        var at = Tr(2026, 12, 29, 4, 0);
        Assert.Equal(GameDay.FromUtcSeconds(before).Next, GameDay.FromUtcSeconds(at));
        Assert.Equal(GameDay.FromUtcSeconds(at), GameDay.FromUtcSeconds(at + GameDay.SecondsPerDay - 1));
        Assert.Equal(at, GameDay.FromUtcSeconds(at).StartUtcSeconds);
        Assert.Equal(GameDay.FromUtcSeconds(before), GameDay.FromUtcSeconds(at - 1));

        // Bütçe 03:59'da dolu (sabah bir tütsü, sonra her saat bakılmış), 04:00'te sıfır.
        var queue = Started(Tr(2026, 12, 28, 4, 0)).UseIncense(Tr(2026, 12, 28, 4, 0), false).Queue;
        for (var t = Tr(2026, 12, 28, 4, 0); t <= before; t += 3600)
        {
            queue = queue.Visit(t, false);
        }

        queue = queue.Visit(before, false);
        Assert.Equal(0, queue.BudgetRemaining(before));
        var closed = queue.UseIncense(before, false);
        Assert.Equal(IncenseStatus.Closed, closed.Status);
        Assert.Equal(IncenseClosedReason.BudgetExhausted, closed.ClosedReason);
        Assert.False(closed.Consumed);

        Assert.Equal(1440, closed.Queue.BudgetRemaining(at));
        var open = closed.Queue.UseIncense(at, false);
        Assert.Equal(IncenseStatus.Completed, open.Status);
        Assert.Equal(1440 - 120, open.Queue.BudgetRemaining(at));
    }

    [Fact]
    public void GameDay_IsComputedFromUtc_WithoutDaylightSaving()
    {
        // 04:00 TR her gün 01:00 UTC: Avrupa'nın yaz/kış saati geçişleri (29 Mart, 25 Ekim 2026) dahil.
        foreach (var (m, d) in new[] { (3, 28), (3, 29), (3, 30), (10, 24), (10, 25), (10, 26) })
        {
            var utcRollover = new DateTimeOffset(2026, m, d, 1, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
            Assert.Equal(utcRollover, GameDay.FromUtcSeconds(utcRollover).StartUtcSeconds);
            Assert.Equal(GameDay.FromUtcSeconds(utcRollover - 1).Next, GameDay.FromUtcSeconds(utcRollover));
        }

        // 3 000 gün boyunca gün dönümü DateTimeOffset ile aynı.
        var origin = new DateTimeOffset(2025, 1, 1, 4, 0, 0, TimeSpan.FromHours(3));
        var first = GameDay.FromUtcSeconds(origin.ToUnixTimeSeconds());
        for (var i = 0; i < 3000; i++)
        {
            var t = origin.AddDays(i).ToUnixTimeSeconds();
            Assert.Equal(first.Number + i, GameDay.FromUtcSeconds(t).Number);
            Assert.Equal(t, GameDay.FromUtcSeconds(t).StartUtcSeconds);
        }

        Assert.Equal(0, GameDay.FromUtcSeconds(3600).Number); // 1970-01-01 04:00 TR
        Assert.Equal(-1, GameDay.FromUtcSeconds(3599).Number);
        Assert.Equal(Kol.Door(20815UL), Kol.Door(GameDay.FromUtcSeconds(Tr(2026, 12, 28, 12, 0)).SeedValue));
    }

    // ---- Çevrimdışı sınır ----

    [Theory]
    [InlineData(false, 720)]
    [InlineData(true, 1440)]
    public void OfflineProgress_StopsAfter12Hours_Or24WithTheWellLamp(bool lamp, int cap)
    {
        var start = Tr(2026, 12, 28, 4, 0);
        var queue = Started(start, lamp: lamp);
        foreach (var hours in new[] { 1, 11, 12, 13, 23, 24, 30, 47 })
        {
            var later = queue.Advance(start + hours * 3600L, lamp);
            Assert.Equal(Math.Min(hours * 60, cap), later.Expedition!.MinutesElapsed);
        }

        // Oyuncu dönünce sınır yeniden başlar; geçmeyen saatler geri gelmez ama bütçede durur.
        var back = queue.Visit(start + 30 * 3600L, lamp);
        Assert.Equal(cap, back.Expedition!.MinutesElapsed);
        var resumed = back.Advance(start + 31 * 3600L, lamp);
        Assert.Equal(cap + 60, resumed.Expedition!.MinutesElapsed);
        Assert.Equal(1440 - 60, resumed.BudgetRemaining(start + 31 * 3600L)); // yeni gün: 04:00'ten sonra 60 dk
    }

    [Fact]
    public void Budget_IsPerQueue_AndSplitAtTheRollover()
    {
        var a = Started(Tr(2026, 12, 28, 22, 0), LongPlan(5000, 401));
        var b = Started(Tr(2026, 12, 28, 22, 0), LongPlan(5000, 402)).UseIncense(Tr(2026, 12, 28, 22, 0), false).Queue;

        var aNext = a.Advance(Tr(2026, 12, 29, 6, 0), false); // 22:00-04:00 = 360 dk eski gün, 04:00-06:00 = 120 yeni gün
        Assert.Equal(480, aNext.Expedition!.MinutesElapsed);
        Assert.Equal(1440 - 120, aNext.BudgetRemaining(Tr(2026, 12, 29, 6, 0)));
        Assert.Equal(1440 - 120, b.BudgetRemaining(Tr(2026, 12, 28, 22, 0)));
        Assert.Equal(1440, a.BudgetRemaining(Tr(2026, 12, 28, 22, 0))); // kuyruklar birbirinin bütçesine dokunmaz
    }

    // ---- Yol Tütsüsü ----

    [Fact]
    public void Incense_CompletesWhatIsLeft_WhenLessThan120MinutesRemain()
    {
        var start = Tr(2026, 12, 28, 4, 0);
        var queue = Started(start);
        for (var m = 60; m <= 1440 - 50; m += 60)
        {
            queue = queue.Visit(start + m * 60L, false);
        }

        queue = queue.Visit(start + (1440 - 50) * 60L, false); // bütçede 50 dk kaldı
        var partial = queue.UseIncense(start + (1440 - 50) * 60L, false);
        Assert.Equal(IncenseStatus.Partial, partial.Status);
        Assert.Equal(50, partial.MinutesCompleted);
        Assert.True(partial.Consumed);
        Assert.Equal(1440, partial.Queue.Expedition!.MinutesElapsed);

        // Seferin kalanı 120'den azsa: kalanı tamamlar, sefer biter.
        var shortTrip = Started(start, LongPlan(90));
        var done = shortTrip.UseIncense(start, false);
        Assert.Equal(IncenseStatus.Partial, done.Status);
        Assert.Equal(90, done.MinutesCompleted);
        Assert.True(done.Queue.Expedition!.IsFinished);
        Assert.Equal(1440 - 90, done.Queue.BudgetRemaining(start));
        var after = done.Queue.UseIncense(start, false);
        Assert.Equal(IncenseClosedReason.NoRunningExpedition, after.ClosedReason);
    }

    [Fact]
    public void Incense_IsClosed_ForDeepExpeditions_AndEmptyQueues()
    {
        Assert.Equal(IncenseClosedReason.DeepExpedition, RoadIncense.ClosedReasonFor(ExpeditionKind.Deep));
        Assert.Equal(IncenseClosedReason.None, RoadIncense.ClosedReasonFor(ExpeditionKind.Ordinary));
        Assert.Equal(120, RoadIncense.Minutes);

        var empty = ExpeditionQueue.Create(Tr(2026, 12, 28, 4, 0)).UseIncense(Tr(2026, 12, 28, 5, 0), false);
        Assert.Equal(IncenseStatus.Closed, empty.Status);
        Assert.Equal(IncenseClosedReason.NoRunningExpedition, empty.ClosedReason);
        Assert.Equal(0, empty.MinutesCompleted);
        Assert.Equal(1440, empty.Queue.BudgetRemaining(Tr(2026, 12, 28, 5, 0))); // boş kuyruk bütçe harcamaz
    }

    [Fact]
    public void Collect_EmptiesTheQueue_AndANewExpeditionContinuesTheSameBudget()
    {
        var start = Tr(2026, 12, 28, 4, 0);
        var queue = Started(start, LongPlan(60)).Advance(start + 2 * 3600L, false);
        Assert.True(queue.Expedition!.IsFinished);
        Assert.Throws<InvalidOperationException>(() => Started(start).Start(LongPlan(), start, false));

        var emptied = queue.Collect(start + 2 * 3600L, false, out var finished);
        Assert.Equal(60, finished.MinutesElapsed);
        Assert.Null(emptied.Expedition);
        Assert.Equal(1440 - 60, emptied.BudgetRemaining(start + 2 * 3600L)); // boşta geçen saat bütçe harcamaz

        var next = emptied.Start(LongPlan(5000, 403), start + 2 * 3600L, false).Advance(start + 3 * 3600L, false);
        Assert.Equal(60, next.Expedition!.MinutesElapsed);
        Assert.Equal(1440 - 120, next.BudgetRemaining(start + 3 * 3600L));
    }

    [Fact]
    public void Time_MustBeServerUtc_AndMoveForward()
    {
        var start = Tr(2026, 12, 28, 4, 0);
        var queue = Started(start).Visit(start + 3600, false);
        Assert.Throws<ArgumentException>(() => queue.Advance(start, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => ExpeditionQueue.Create(-1));
        Assert.Same(queue.Expedition, queue.Advance(start + 3600 + 59, false).Expedition); // dakikaya aşağı yuvarlanır
    }

    // ---- Günlük sayaç ----

    [Fact]
    public void DailyCounter_ResetsAtTheRollover()
    {
        var day = GameDay.FromUtcSeconds(Tr(2026, 12, 28, 12, 0));
        var ads = DailyCounter.Start(day).Add(day, 1).Add(day, 2);
        Assert.Equal(3, ads.UsedOn(day));
        Assert.Equal(0, ads.RemainingOn(day, 3)); // reklam: günde 3
        Assert.Equal(0, ads.UsedOn(day.Next));
        Assert.Equal(3, ads.RemainingOn(day.Next, 3));
        Assert.Equal(1, ads.Add(day.Next, 1).UsedOn(day.Next));
        Assert.Throws<ArgumentException>(() => ads.Add(day.Next, 1).UsedOn(day));
        Assert.Throws<ArgumentOutOfRangeException>(() => ads.Add(day, -1));
    }
}
