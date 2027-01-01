using System;
using System.Threading;
using ErlikBorcu.Client.Net;
using NUnit.Framework;

namespace ErlikBorcu.Client.Tests.Net
{
    /// <summary>Zaman (F3-01 › Zaman): kalan süre sunucu saatinden; cihaz saati hiçbir hesaba girmez.</summary>
    public class ServerClockTests
    {
        [Test]
        public void Remaining_ComesFromTheServersTime_PlusMonotonicElapsed()
        {
            var monotonic = new FakeMonotonic { Elapsed = TimeSpan.FromHours(5) };
            var clock = new ServerClock(monotonic);
            Assert.IsFalse(clock.Known);
            Assert.IsNull(clock.Remaining(Bodies.T0), "sunucu saati bilinmeden kalan süre yok");

            clock.Observe(Bodies.T0);
            monotonic.Elapsed += TimeSpan.FromMinutes(25);

            Assert.AreEqual(Bodies.T0.AddMinutes(25), clock.Now);
            Assert.AreEqual(TimeSpan.FromMinutes(95), clock.Remaining(Bodies.T0.AddMinutes(120)));
            Assert.AreEqual(TimeSpan.Zero, clock.Remaining(Bodies.T0.AddMinutes(10)), "geçmiş bitiş sıfırda durur");
        }

        [Test]
        public void DateHeader_IsUsedOnlyUntilTheBodysServerTimeArrives()
        {
            var monotonic = new FakeMonotonic();
            var clock = new ServerClock(monotonic);

            clock.ObserveDateHeader("Tue, 20 Feb 2052 01:00:00 GMT");
            Assert.AreEqual(new DateTimeOffset(2052, 2, 20, 1, 0, 0, TimeSpan.Zero), clock.Now);

            clock.Observe(Bodies.T0);
            clock.ObserveDateHeader("Tue, 20 Feb 2052 01:00:00 GMT");
            Assert.AreEqual(Bodies.T0, clock.Now, "saniye çözünürlüklü başlık gövdenin saatini ezmez");

            clock.ObserveDateHeader("bozuk");
            Assert.AreEqual(Bodies.T0, clock.Now);
        }

        [Test]
        public void SyncResponse_SetsTheClock_FromServerTime()
        {
            using (var rig = new Rig(call => call.Path == "/auth/refresh"
                       ? FakeHttp.Json(200, Bodies.Tokens("t", "r1"))
                       : FakeHttp.Json(200, Bodies.Sync(1, Bodies.T0.AddDays(3)))))
            {
                Async.Run(async () => await rig.Client.SyncAsync(null, CancellationToken.None));

                rig.Monotonic.Elapsed += TimeSpan.FromSeconds(90);
                Assert.AreEqual(Bodies.T0.AddDays(3).AddSeconds(90), rig.Clock.Now);
            }
        }
    }
}
