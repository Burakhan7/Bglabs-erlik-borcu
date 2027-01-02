using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Core.Content;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ErlikBorcu.ClientNet.Tests
{
    /// <summary>
    /// F3-04: giriş, ekran modelinin düğmeleriyle istemcinin ağ katmanından gerçek sunucuya. Adımı sunucu tutar; uygulama yeniden
    /// açılınca sunucunun adımından sürer; Crow'un sözleri Core'un motorundan kanon metni; hikâye anı kilidi ilk dönüşte de tutar.
    /// </summary>
    [Trait("Category", "Docker")]
    public sealed class IntroScreenTests : ClientHarness
    {
        private readonly CancellationToken _ct = CancellationToken.None;

        private readonly YardContent _content = YardContent.From(Pack);

        private IntroFlow _flow = new IntroFlow(new CrowVoice(Pack).Speak);

        protected override IReadOnlyDictionary<string, string> Settings => new Dictionary<string, string> { ["Intro:Enabled"] = "true" };

        private YardModel Model() => YardModels.Build(YardInput.From(Game, _content, busy: false), new YardNavigation(), _flow);

        [Fact]
        public async Task TheFirstTenMinutes_PlayThroughTheClient_AndResumeAfterARestart()
        {
            Ok(await Game.CreateGuestAsync(Heir, false, _ct), "misafir");
            var model = Model();
            Assert.Equal(IntroScene.Death, model.Intro.Scene);
            Assert.Empty(Game.State.Heroes);
            Assert.True(model.StoryMoment);
            Assert.False(model.Actions.Enabled);
            Assert.Equal(YardModels.IntroClosed, model.Actions.Reason);

            await PlaySceneAsync(IntroScene.Death, "name");
            var name = await PlaySceneAsync(IntroScene.Name, "first_hero");
            Assert.Equal("Crow: «Adın artık Erlik. Ama ben sana bir süre daha Er diyeceğim.\nUnvan giyilir; daha omzuna oturmadı.»", name.Crow);
            var door = await PlaySceneAsync(IntroScene.FirstHero, "tutorial_expedition");
            Assert.Contains("Dilek: [PH] ", door.Card);
            Assert.Single(Game.State.Heroes);

            // Uygulama kapanıp açılır: yeni istemci yığını, yeni okuma durumu; sahne sunucunun adımından, ilk sayfasından.
            Build(Secrets);
            _flow = new IntroFlow(new CrowVoice(Pack).Speak);
            Ok(await Game.SyncAsync(null, _ct), "yeniden açılış");
            Assert.Equal(IntroScene.Tutorial, Model().Intro.Scene);
            Assert.Equal(0, Model().Intro.Page);

            var tutorial = await PlaySceneAsync(IntroScene.Tutorial, "tutorial_expedition");
            Assert.Equal("start_tutorial", tutorial.Command.Intent);
            var running = Model().Intro;
            Assert.False(running.Action.Enabled, "sefer sürüyor");
            Assert.Null(running.Command);
            AdvanceBoth(TimeSpan.FromSeconds(60));
            var back = Model().Intro;
            Assert.Equal("collect_tutorial", back.Command.Intent);
            await ExecuteAsync(back.Command);
            Assert.Equal("first_melt", Game.State.Intro.Step);
            Assert.Single(Game.State.Inventory);
            Assert.Equal("common", Game.State.Inventory[0].Rarity);

            var melt = await PlaySceneAsync(IntroScene.FirstMelt, "done");
            Assert.Equal(IntroCommandKind.Melt, melt.Command.Kind);
            Assert.Empty(Game.State.Inventory);

            // Eritmeden sonra: defterin ilk sayfası (sunucudan, kalıcı), sonra Crow; kapatmak sunucuya gitmez.
            var page = Model().Intro;
            Assert.True(page.After);
            // Sunucu anının kimliğini verir (Goldblack'in ilk anısı), metin içerikten.
            var first = Game.State.Ledger.Pages.Single();
            Assert.Equal(Pack.MemoriesOf(new GlossaryId("soz_0012"))[0].Id.Value, first.Memory);
            Assert.Equal("Sayfa 1 · " + _content.Memories[first.Memory], page.Card);
            _flow.Next();
            var crow = Model().Intro;
            Assert.Equal("Crow: «Gördün mü? Bir satır daha ödendi.»", crow.Crow);
            var version = Game.State.StateVersion;
            _flow.Close();
            model = Model();
            Assert.Null(model.Intro);
            Assert.Equal(version, Game.State.StateVersion);
            Assert.True(model.Actions.Enabled, model.Actions.Reason);
            Assert.Equal("Paid 1", model.Top.Ledger);
            Assert.True(model.StoryMoment, "girişi izleyen ilk dönüşe dek");
            Assert.Empty(PrivacyGuard.Violations(JToken.FromObject(model)));

            // İlk dönüş: kadro kapıdan tabana dolar, kilit hâlâ tutar.
            var queue = model.Well.Queues[0];
            Ok(await StartFromFormAsync(_content, new YardNavigation()), "sefer");
            // Sıradan sefer 24 saat; çevrimdışı sınır 12 saat olduğundan oyuncu arada bir döner.
            AdvanceBoth(TimeSpan.FromHours(12));
            Ok(await Game.SyncAsync(null, _ct), "sync");
            AdvanceBoth(TimeSpan.FromHours(12).Add(TimeSpan.FromMinutes(1)));
            Ok(await Game.SyncAsync(null, _ct), "sync");
            Ok(await Game.CollectOrdinaryAsync(queue.Index, _ct), "dönüş");
            var lodge = Game.State.Lodge;
            Assert.Equal(lodge.BaseRoster - 1, lodge.Door.Count(d => d.Kind == "floor"));
            Assert.True(StoryMomentLock.IsHeld(Game.State));
            Assert.True(Model().StoryMoment);
        }

        /// <summary>Sahnenin sayfalarına dokunur, son sayfanın düğmesine basar; sunucunun yeni adımını bekler.</summary>
        private async Task<IntroModel> PlaySceneAsync(IntroScene scene, string next)
        {
            var intro = Model().Intro;
            Assert.Equal(scene, intro.Scene);
            while (!intro.LastPage)
            {
                Assert.Null(intro.Action);
                _flow.Next();
                intro = Model().Intro;
            }

            Assert.True(intro.Action.Enabled, intro.Action.Reason);
            await ExecuteAsync(intro.Command);
            Assert.Equal(next, Game.State.Intro.Step);
            return intro;
        }

        private async Task ExecuteAsync(IntroCommand command)
        {
            switch (command.Kind)
            {
                case IntroCommandKind.Intent:
                    Ok(await Game.AdvanceIntroAsync(command.Intent, _ct), command.Intent);
                    break;
                case IntroCommandKind.AcceptDoor:
                    Ok(await Game.AcceptDoorAsync(command.Target, _ct), "kapı");
                    break;
                case IntroCommandKind.Melt:
                    Ok(await Game.MeltAsync(command.Target, _ct), "erit");
                    break;
                default:
                    throw new InvalidOperationException(command.Kind.ToString());
            }
        }
    }
}
