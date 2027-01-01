using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using Newtonsoft.Json.Linq;
using Xunit;
using Xunit.Abstractions;

namespace ErlikBorcu.ClientNet.Tests
{
    /// <summary>
    /// Unity istemcisinin ağ katmanıyla misafirden boss savaşına (F3-01): hesap → sync → önbellek → sefer başlat/topla (kayıp
    /// yanıtta aynı istek kimliğiyle tekrar) → kapı → boss kapısı → yerelde oynanan boss (önce sahte hash: rejected, sonra gerçek
    /// kayıt: sunucu kabul eder) → uygulama yeniden açılır: önce önbellek, sonra sync. Her yanıt sözleşme denetiminden geçer.
    /// </summary>
    [Trait("Category", "Docker")]
    public sealed class GameFlowTests : ClientHarness
    {
        private const int MaxExpeditions = 6;

        private readonly ITestOutputHelper _log;
        private readonly CancellationToken _ct = CancellationToken.None;
        private readonly List<string> _notices = new List<string>();

        public GameFlowTests(ITestOutputHelper log)
        {
            _log = log;
        }

        [Fact]
        public async Task GuestToBoss_ThroughTheClientsNetLayer_WithCacheIdempotencyAndServerVerdicts()
        {
            Game.Notice += _notices.Add;
            var layer = FirstLayerId;

            var created = await Game.CreateGuestAsync(Heir, false, _ct);
            Ok(created, "misafir + ilk sync");
            Check(created);
            Assert.True(Game.CanAct);
            // Karalık sayısı istemciye hiç gelmez; yalnızca kökte ölçülmüş iki görünüm (F2-07).
            Assert.False(string.IsNullOrEmpty(created.Value.CrowAddress));
            Assert.False(string.IsNullOrEmpty(created.Value.MirrorFace));
            Assert.Equal(created.Value.StateVersion, Cache.Load(Game.Auth.AccountId.Value).State.StateVersion);
            await DoorAsync();

            var lostOnce = false;
            for (var n = 1; ; n++)
            {
                var floor = Floor(layer);
                if (floor != null && floor.BossGateOpen)
                {
                    _log.WriteLine($"Boss kapısı açık: derinlik {floor.Depth}");
                    break;
                }

                Assert.True(n <= MaxExpeditions, $"{MaxExpeditions} seferde boss kapısı açılmadı");
                var minutes = Math.Clamp(Needed(floor?.Depth ?? 0), 30, ExpeditionQueue.DailyBudgetMinutes);
                var team = GameClient.IdleTeam(Game.State);
                var versionBefore = Game.State.StateVersion;

                // İlk seferde sunucu isteği işler ama yanıt istemciye ulaşmaz: istemci aynı gövde ve aynı istek kimliğiyle tekrarlar,
                // sunucu ilk yanıtı verir (ikinci sefer başlamaz).
                if (n == 1)
                {
                    Transport.LoseResponse = c => c.Path == "/expeditions/ordinary/start" && !lostOnce && (lostOnce = true);
                }

                var start = await Game.StartOrdinaryAsync(0, team, layer, minutes, _ct);
                Transport.LoseResponse = null;
                Ok(start, $"sefer {n} başlat");
                Check(start);
                if (n == 1)
                {
                    var sent = Transport.Calls.Where(c => c.Path == "/expeditions/ordinary/start").ToList();
                    Assert.Equal(2, sent.Count);
                    Assert.Equal(sent[0].Body, sent[1].Body);
                    Assert.Equal(2, start.Attempts);
                    Assert.Equal(versionBefore + 1, start.Value.StateVersion);
                    Assert.Equal(1, Game.State.Queues.Count(q => q.Expedition != null));
                }

                var expedition = Game.State.Queues[0].Expedition;
                Assert.False(expedition.Finished);
                AdvanceBoth(TimeSpan.FromMinutes(expedition.DurationMinutes - expedition.MinutesElapsed) + TimeSpan.FromSeconds(5));
                Ok(await Game.SyncAsync(null, _ct), "sync");
                Assert.True(Game.State.Queues[0].Expedition.Finished);

                var collect = await Game.CollectOrdinaryAsync(0, _ct);
                Ok(collect, $"sefer {n} topla");
                Check(collect);
                _log.WriteLine($"Sefer {n}: {minutes} dk · kor +{collect.Value.Collected.Embers} · {collect.Value.Collected.Items.Count} eşya · derinlik {Floor(layer)?.Depth}");
                foreach (var dead in Game.State.Locks.PendingDeaths.ToList())
                {
                    Ok(await Game.DecideDeathAsync(dead, bury: true, _ct), "göm");
                }

                await DoorAsync();
            }

            // Sahte sonuç: gerçek kayıt, uydurma hash. Sunucu yeniden oynatır ve reddeder; ödül yazılmaz.
            var embersBefore = Game.State.Generation.Embers;
            var inventoryBefore = Game.State.Inventory.Count;
            var open = await Game.StartBossAsync(GameClient.IdleTeam(Game.State), layer, _ct);
            Ok(open, "boss start");
            Check(open);
            var session = Game.State.BossSession;
            Assert.NotNull(session);
            var honest = BossRunner.Play(Pack, session);
            var forged = await Game.SubmitBossAsync(session.Id, new BossPlay(honest.Log, "victory", new string('0', 64), honest.Rounds), _ct);
            Ok(forged, "boss submit (sahte)");
            Check(forged);
            Assert.Equal(Values.Rejected, forged.Value.BossResult.Status);
            Assert.Equal(0, forged.Value.BossResult.Embers);
            Assert.Empty(forged.Value.BossResult.Items);
            Assert.Equal(embersBefore, Game.State.Generation.Embers);
            Assert.Equal(inventoryBefore, Game.State.Inventory.Count);
            Assert.False(Floor(layer).BossDefeated);

            // Gerçek savaş: yerelde Core'un otomatik oyuncusuyla oynanır, sonucu sunucu yeniden oynatarak verir.
            var run = await Game.PlayBossAsync(Pack, GameClient.IdleTeam(Game.State), layer, _ct);
            Assert.Null(run.SetupError);
            Ok(run.Start, "boss start (gerçek)");
            Ok(run.Submit, "boss submit (gerçek)");
            Check(run.Submit);
            _log.WriteLine($"Boss: yerelde {run.Play.Outcome} ({run.Play.Log.Count} girdi, {run.Play.Rounds} tur) · sunucu {run.Status}");
            Assert.Contains(run.Status, new[] { Values.Won, Values.Lost });
            Assert.Equal(run.Play.Outcome == "victory" ? Values.Won : Values.Lost, run.Status);
            if (run.Status == Values.Won)
            {
                Assert.Equal(run.Play.Hash, run.Submit.Value.BossResult.Hash);
                Assert.True(Floor(layer).BossDefeated);
            }

            Assert.DoesNotContain(_notices, m => m.Contains("reddetti"));

            // Uygulama yeniden açılır: önce önbellek (salt okunur), sonra sync. Erişim jetonu bellekteydi; yenileme jetonuyla girer.
            var lastVersion = Game.State.StateVersion;
            Build(Secrets);
            Assert.True(Game.LoadCache());
            Assert.True(Game.FromCache);
            Assert.False(Game.CanAct);
            Assert.Equal(lastVersion, Game.State.StateVersion);
            var resumed = await Game.SyncAsync(null, _ct);
            Ok(resumed, "yeniden açılış sync");
            // Sync geçen süreyi işler; sürüm ilerleyebilir ama geri gitmez.
            Assert.True(resumed.Value.StateVersion >= lastVersion);
            Assert.False(Game.FromCache);
            Assert.True(Game.CanAct);
            Assert.Equal(1, Transport.Count("/auth/refresh"));
            Assert.Equal(0, Transport.Count("/auth/login"));
        }

        private async Task DoorAsync()
        {
            while (Game.State.Lodge.Door.Count > 0)
            {
                var door = Game.State.Lodge.Door[0];
                var room = Game.State.Lodge.Roster < Game.State.Lodge.Slots;
                var answer = room ? await Game.AcceptDoorAsync(door.Id, _ct) : await Game.DeclineDoorAsync(door.Id, _ct);
                Ok(answer, "kapı");
                Check(answer);
            }
        }

        private FloorView Floor(string layer) => Game.State.Floors.FirstOrDefault(f => f.Layer == layer);

        private static int Needed(int depth)
        {
            var order = Pack.Layers.OrderBy(l => l.Order).First().Order;
            var perMinute = ExpeditionBalance.DepthPerMinute(order);
            var left = Math.Max(0, ExpeditionBalance.FullDepth - depth);
            return (left + perMinute - 1) / perMinute;
        }

        private static void Check(ApiResponse<SyncResponse> response) => Contract.Matches<SyncResponse>(response.Json);
    }
}
