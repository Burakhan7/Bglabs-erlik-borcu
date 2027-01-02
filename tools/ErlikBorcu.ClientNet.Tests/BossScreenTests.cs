using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using Newtonsoft.Json;
using Xunit;

namespace ErlikBorcu.ClientNet.Tests
{
    /// <summary>
    /// F3-08: Kat 1 gerçek sunucuya karşı. Seferin şeridi sunucunun verdiği kormos dalgasını ve boss'a kalan dalgayı gösterir. Kapıdan
    /// inilince ilk oturum yüzleşmeyi açar (sunucu satır kimliklerini verir, metin içerikten); PC'nin elle yolu ve mobilin otomatik
    /// yolu aynı seed ve aynı girdilerle aynı kaydı verir ve sunucu onu doğrular. Uydurma kayıt reddedilir, ödül yok; yeniden denemede
    /// yüzleşme açılmaz. Redescent'te sahnenin yerine karşılama gelir.
    /// </summary>
    [Trait("Category", "Docker")]
    public sealed class BossScreenTests : ClientHarness
    {
        private const string CanonFirstLine = "Sen de mi borcu ödemeye geldin? Ben de öyle başladım.";

        private readonly CancellationToken _ct = CancellationToken.None;

        private readonly YardContent _content = YardContent.From(Pack);

        private readonly YardNavigation _navigation = new YardNavigation();

        private YardModel Model() => YardModels.Build(YardInput.From(Game, _content, busy: false), _navigation);

        private Guid Account => Game.Auth.AccountId!.Value;

        private static Layer Kat1 => Pack.Layers.OrderBy(l => l.Order).First();

        [Fact]
        public async Task Strip_ShowsTheServersWave_ThenGoldblack_ManualAndAutoSendTheSameLog_TheServerVerifies()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            Ok(await StartFromFormAsync(_content, _navigation, heroes: 2), "sefer başlat");
            var first = Game.State.Queues[0].Expedition;
            Assert.Equal(Kat1.Waves[0].Id.Value, first.Wave);
            Assert.Equal(Kat1.Waves.Count, first.WavesLeft);
            Assert.Contains("boss'a " + Kat1.Waves.Count + " dalga", Model().Strip);
            Assert.Contains(Kat1.Waves[0].Kormos[0].Name, Model().Strip);

            AdvanceBoth(TimeSpan.FromMinutes(60));
            Ok(await Game.SyncAsync(null, _ct), "sync");
            var middle = Game.State.Queues[0].Expedition;
            var expected = ExpeditionWaves.At(Kat1, middle.Depth);
            Assert.Equal((expected.Current?.Id.Value, expected.Left), (middle.Wave, middle.WavesLeft));
            Assert.Contains("boss'a " + expected.Left + " dalga", Model().Strip);

            await GateAsync(finishRunning: true);
            Assert.Equal(Kat1.Boss.Name + "'e in", Model().Well.BossDoor.Open.Label);

            var session = await OpenAsync();
            var confrontation = session.Confrontation;
            Assert.Equal(Values.Scene, confrontation.Kind);
            Assert.Equal(Pack.ConfrontationOf(Kat1.Boss.Glossary.Id, ConfrontationSection.Scene, null).Select(l => l.Id.Value), confrontation.Lines);
            Assert.Equal(Pack.ConfrontationOf(Kat1.Boss.Glossary.Id, ConfrontationSection.Summary, null).Select(l => l.Id.Value), confrontation.Summary);

            // PC: sahne, ilk satır kanon; satır satır savaşa.
            _navigation.Boss.Control = BossControl.Manual;
            _navigation.EnterBoss(session, BossBattle.Begin(Pack, session, BossControl.Manual), null);
            Assert.Equal(CanonFirstLine, Model().Boss.Confrontation.Lines[0].Text);
            for (var i = 1; i < confrontation.Lines.Count; i++)
            {
                _navigation.NextConfrontationLine();
            }

            Assert.NotNull(Model().Boss.Confrontation.Fight);
            _navigation.Fight();
            while (!_navigation.Boss.Battle.IsOver)
            {
                var wanted = AutoPlayer.Choose(_navigation.Boss.Battle.State);
                var action = Model().Boss.Battle.Actions.Single(a => a.Input.Equals(wanted));
                Assert.Equal(BattleInputError.None, _navigation.Boss.Battle.Act(action.Input));
            }

            var manual = _navigation.Boss.Battle.Finish();
            var auto = BossBattle.Begin(Pack, session, BossControl.Auto);
            auto.AutoToEnd();
            var autoPlay = auto.Finish();
            Assert.Equal(autoPlay.Log, manual.Log);
            Assert.Equal(autoPlay.Hash, manual.Hash);
            Assert.Equal(BossRunner.Play(Pack, session).Log, manual.Log);

            // Mobil: aynı yüzleşmenin özeti; ilk satır aynı kanon satırı.
            var mobile = new YardNavigation();
            mobile.Boss.Control = BossControl.Auto;
            mobile.EnterBoss(session, auto, null);
            var summary = YardModels.Build(YardInput.From(Game, _content, busy: false), mobile).Boss.Confrontation;
            Assert.Equal(CanonFirstLine, summary.Lines[0].Text);
            Assert.InRange(summary.Lines.Count, 1, 2);

            var submit = await Game.SubmitBossAsync(session.Id, manual, _ct);
            Ok(submit, "boss submit");
            var result = submit.Value.BossResult;
            Assert.Equal(manual.Outcome == Values.Victory ? Values.Won : Values.Lost, result.Status);
            Assert.Equal(manual.Hash, result.Hash);
            _navigation.ShowBossResult(result, null);
            var shown = Model().Boss.Result;
            if (result.Status == Values.Won)
            {
                Assert.Equal("Zafer", shown.Title);
                Assert.Equal("Kat 1 · Golden Pit temizlendi.", shown.FloorCleared);
                _navigation.CloseBoss();
                Assert.Equal("Kat 1 · Golden Pit", Model().Top.Floor);
                Assert.Contains("temizlendi", Model().Well.BossDoor.Text);
                Assert.DoesNotContain("Kat 2", JsonConvert.SerializeObject(new object[] { Model().Top, Model().Well, Model().Strip }));
            }
            else
            {
                Assert.Equal("Yenilgi", shown.Title);
                Assert.NotNull(shown.Retry);
            }
        }

        [Fact]
        public async Task AForgedLog_IsRejected_NoReward_TheRetryOpensNoConfrontation()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            await GateAsync(finishRunning: false);
            var embers = Game.State.Generation.Embers;
            var items = Game.State.Inventory.Count;

            var session = await OpenAsync();
            Assert.NotNull(session.Confrontation);
            var honest = BossRunner.Play(Pack, session);
            var log = honest.Log.ToList();
            var actor = log[0].Split(' ')[0];
            log[0] = log[0].Contains(" Defend ") ? actor + " Attack boss" : actor + " Defend -";
            var rejected = await Game.SubmitBossAsync(session.Id, new BossPlay(log, honest.Outcome, honest.Hash, honest.Rounds), _ct);
            Ok(rejected, "uydurma kayıt");
            Assert.Equal(Values.Rejected, rejected.Value.BossResult.Status);
            Assert.Equal(embers, Game.State.Generation.Embers);
            Assert.Equal(items, Game.State.Inventory.Count);

            _navigation.EnterBoss(session, BossBattle.Begin(Pack, session, BossControl.Auto), null);
            _navigation.ShowBossResult(rejected.Value.BossResult, null);
            var shown = Model().Boss.Result;
            Assert.Equal("Sunucu savaşı doğrulamadı", shown.Title);
            Assert.Null(shown.Embers);
            Assert.Empty(shown.Items);
            Assert.NotNull(shown.Retry);

            var retry = await OpenAsync();
            Assert.Null(retry.Confrontation);
            _navigation.EnterBoss(retry, BossBattle.Begin(Pack, retry, BossControl.Auto), null);
            Assert.Equal(BossStep.Battle, _navigation.Boss.Step);
            Assert.Single(Game.State.Confrontations);
            Assert.Single(Model().Well.BossDoor.Confrontations);
        }

        [Theory]
        [InlineData(1, 0, "Yine mi sen?")]
        [InlineData(2, 0, "Goldblack susar.")]
        [InlineData(1, 67, "Sen de benim gibisin.")]
        public async Task Redescent_GreetsInsteadOfTheScene_TheResponseNamesNoTier(int descent, int blackening, string line)
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            await ExecuteAsync(ConnectionString, $"UPDATE generations SET descent_number = {descent} WHERE account_id = '{Account}' AND ended_at IS NULL");
            if (blackening > 0)
            {
                await ExecuteAsync(ConnectionString, $"UPDATE karalik SET value = {blackening} WHERE account_id = '{Account}'");
            }

            Ok(await Game.SyncAsync(null, _ct), "sync");
            await GateAsync(finishRunning: false);
            var start = await Game.StartBossAsync(GameClient.IdleTeam(Game.State), FirstLayerId, _ct);
            Ok(start, "boss start");
            var session = start.Value.BossSession;
            Assert.Equal(Values.Greeting, session.Confrontation.Kind);
            Assert.Equal(session.Confrontation.Lines, session.Confrontation.Summary);

            foreach (var control in new[] { BossControl.Manual, BossControl.Auto })
            {
                var navigation = new YardNavigation();
                navigation.Boss.Control = control;
                navigation.EnterBoss(session, BossBattle.Begin(Pack, session, control), null);
                var greeting = YardModels.Build(YardInput.From(Game, _content, busy: false), navigation).Boss.Confrontation;
                Assert.Equal(line, greeting.Lines[0].Text);
                Assert.DoesNotContain(greeting.Lines, l => l.Text == CanonFirstLine);
            }

            var json = JsonConvert.SerializeObject(session.Confrontation);
            Assert.DoesNotMatch("(?i)kara|black|abyss|master|tier|kademe|resembl|situation", json);
        }

        // ---- Yardımcılar ----

        /// <summary>Kapıyı gerçek yolla açar: bütün kadroyla 120 dakikalık sefer (süren sefer varsa önce o biter), dönüş toplanır.</summary>
        private async Task GateAsync(bool finishRunning)
        {
            if (finishRunning)
            {
                // Günlük yol bütçesi 24 saatlik seferi gün dönümüne taşır: bitene kadar günler geçer.
                for (var day = 0; day < 4 && !Game.State.Queues[0].Expedition.Finished; day++)
                {
                    AdvanceBoth(TimeSpan.FromDays(1));
                    Ok(await Game.SyncAsync(null, _ct), "sync");
                }

                Ok(await Game.CollectOrdinaryAsync(0, _ct), "dönüş");
            }

            for (var n = 0; n < 4 && !(Game.State.Floors?.FirstOrDefault(f => f.Layer == FirstLayerId)?.BossGateOpen ?? false); n++)
            {
                foreach (var dead in Game.State.Locks.PendingDeaths.ToList())
                {
                    Ok(await Game.DecideDeathAsync(dead, bury: true, _ct), "göm");
                }

                AdvanceBoth(TimeSpan.FromDays(1));
                Ok(await Game.SyncAsync(null, _ct), "sync");
                Ok(await Game.StartOrdinaryAsync(0, GameClient.IdleTeam(Game.State), FirstLayerId, 120, _ct), "sefer");
                AdvanceBoth(TimeSpan.FromMinutes(121));
                Ok(await Game.SyncAsync(null, _ct), "sync");
                Ok(await Game.CollectOrdinaryAsync(0, _ct), "dönüş");
            }

            foreach (var dead in Game.State.Locks.PendingDeaths.ToList())
            {
                Ok(await Game.DecideDeathAsync(dead, bury: true, _ct), "göm");
            }

            Assert.True(Game.State.Floors.Single(f => f.Layer == FirstLayerId).BossGateOpen, "boss kapısı açılmadı");
        }

        /// <summary>Kapı ekranındaki takımla oturum açar (ekranın göndereceği niyet).</summary>
        private async Task<BossSessionView> OpenAsync()
        {
            _navigation.OpenBossGate(FirstLayerId, GameClient.IdleTeam(Game.State));
            var gate = Model().Boss.Gate;
            Assert.True(gate.Start.Enabled, gate.Start.Reason);
            var start = await Game.StartBossAsync(_navigation.Boss.Team, _navigation.Boss.Layer, _ct);
            Ok(start, "boss start");
            return start.Value.BossSession;
        }
    }
}
