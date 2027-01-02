using System;
using System.Collections.Generic;
using System.Linq;
using ErlikBorcu.Client.Net.Contracts;

namespace ErlikBorcu.Client.Screens
{
    /// <summary>
    /// Hikâye anı kilidi (F3-04). Girişte ve girişi izleyen ilk Ancestral Yard dönüşünde hiçbir satış yüzeyi, rozet, reklam ya da
    /// bildirim görünmez. Kararı sunucu verir (<c>intro.story_moment</c>); istemci yalnızca okur. Durum bilinmiyorsa kilit
    /// kapalıdır: bir şey göstermek için önce sunucunun "hikâye anı bitti" demesi gerekir. F8'in vitrini ve bütün bildirim
    /// yüzeyleri göstermeden önce <see cref="IsHeld"/>'e bakar.
    /// </summary>
    public static class StoryMomentLock
    {
        public static bool IsHeld(SyncResponse state) => state == null || state.Intro == null || state.Intro.StoryMoment;

        /// <summary>Satış yüzeyi, rozet, reklam ya da bildirim şimdi gösterilebilir mi.</summary>
        public static bool Allows(SyncResponse state) => !IsHeld(state);
    }

    /// <summary>Giriş katmanının düğmesinin yaptığı iş.</summary>
    public enum IntroCommandKind
    {
        /// <summary>Sunucuya giriş niyeti (<c>POST /intro/advance</c>).</summary>
        Intent = 0,

        /// <summary>Kapıdaki hikâyeli kahramanı kadroya al (<c>POST /door/accept</c>).</summary>
        AcceptDoor = 1,

        /// <summary>Seferden gelen eşyayı örste erit (<c>POST /inventory/melt</c>).</summary>
        Melt = 2,

        /// <summary>Sunucuya bir şey gitmez: son sayfa okundu, katman kapanır.</summary>
        Close = 3,
    }

    public sealed class IntroCommand
    {
        public IntroCommandKind Kind { get; set; }

        /// <summary><see cref="IntroCommandKind.Intent"/> için niyet (<see cref="IntroIntents"/>).</summary>
        public string Intent { get; set; }

        /// <summary>Kapıdaki kahraman ya da eritilecek eşya.</summary>
        public Guid Target { get; set; }
    }

    /// <summary>Giriş katmanının ekran modeli: o anki sahne ve sayfa. Ekran yalnızca çizer; adımı sunucu tutar.</summary>
    public sealed class IntroModel
    {
        public IntroScene Scene { get; set; }

        public string Title { get; set; }

        public string Text { get; set; }

        /// <summary>Sahnedeki sayfa (0'dan) ve sayfa sayısı.</summary>
        public int Page { get; set; }

        public int Pages { get; set; }

        /// <summary>Crow'un satırı (biçimli); bu sayfada yoksa ya da motor sessizse null.</summary>
        public string Crow { get; set; }

        /// <summary>Paid sütunu (her satırın yanında tik); bu sayfada yoksa null.</summary>
        public IReadOnlyList<string> Paid { get; set; }

        /// <summary>Kapıdaki kahraman, seferin durumu, eşya ya da defter sayfası; yoksa null.</summary>
        public string Card { get; set; }

        /// <summary>Son sayfada sahnenin düğmesi; önceki sayfalarda null (dokunmak ilerletir).</summary>
        public ButtonModel Action { get; set; }

        public IntroCommand Command { get; set; }

        /// <summary>Dokunarak ilerleme ipucu; son sayfada null.</summary>
        public string Hint { get; set; }

        /// <summary>Eritmeden sonraki sayfalar (defterin ilk sayfası, Crow'un sözü).</summary>
        public bool After { get; set; }

        public bool LastPage => Page >= Pages - 1;

        /// <summary>Geçiş anahtarı: sahne ya da sayfa değişince kısa geçiş oynar.</summary>
        public string Key => Scene + "/" + (After ? "after/" : "") + Page;
    }

    /// <summary>
    /// Girişin istemcideki okuma durumu: sahnede hangi sayfada olunduğu ve eritmeden sonraki son sayfalar. Adımın kendisi
    /// sunucudadır; uygulama yeniden açılınca sunucunun adımından, o sahnenin ilk sayfasından devam edilir. Geri alma yoktur.
    /// </summary>
    public sealed class IntroFlow
    {
        public const string TapHint = "Devam için dokun";

        private readonly Func<string, YardInput, CrowLine> _speak;
        private readonly Dictionary<string, CrowLine> _lines = new Dictionary<string, CrowLine>(StringComparer.Ordinal);

        private string _step;
        private int? _generation;

        /// <param name="speak">Crow'un sesi (tetikleyici, durum → satır); null ise Crow sessiz.</param>
        public IntroFlow(Func<string, YardInput, CrowLine> speak = null)
        {
            _speak = speak;
        }

        public event Action Changed;

        /// <summary>Sahnede okunan sayfa (0'dan).</summary>
        public int Page { get; private set; }

        /// <summary>Eritme bu oturumda görüldü: defterin ilk sayfası ve Crow'un sözü okunacak.</summary>
        public bool Epilogue { get; private set; }

        /// <summary>Sonraki sayfa (son sayfada bir şey yapmaz: orada sahnenin düğmesi var).</summary>
        public void Next()
        {
            Page++;
            Changed?.Invoke();
        }

        /// <summary>Son sayfa okundu; katman kapanır.</summary>
        public void Close()
        {
            Epilogue = false;
            Page = 0;
            Changed?.Invoke();
        }

        /// <summary>Sunucunun adımını görür: adım değiştiyse sahne ilk sayfasından başlar; first_melt → done eritmenin sonudur.</summary>
        internal void Observe(SyncResponse state)
        {
            var step = state?.Intro?.Step;
            if (step == null)
            {
                return;
            }

            var generation = state.Generation?.Number;
            if (generation != _generation)
            {
                _generation = generation;
                _lines.Clear();
                Epilogue = false;
                _step = null;
            }

            if (step == _step)
            {
                return;
            }

            Epilogue = _step == IntroScript.StepFirstMelt && step == IntroScript.StepDone;
            _step = step;
            Page = 0;
        }

        /// <summary>Crow'un satırı: tetikleyici başına bir kez seçilir (aynı sayfa yeniden çizilince değişmez).</summary>
        internal CrowLine Line(string trigger, YardInput input)
        {
            if (_lines.TryGetValue(trigger, out var line))
            {
                return line;
            }

            line = _speak?.Invoke(trigger, input);
            if (line != null)
            {
                _lines[trigger] = line;
            }

            return line;
        }

        internal void Clamp(int pages) => Page = Math.Max(0, Math.Min(Page, pages - 1));
    }

    /// <summary>Sunucu durumundan giriş katmanının modeli. Oyun kuralı yok: adım, kahraman, eşya ve sayfa sunucudan okunur.</summary>
    public static class IntroModels
    {
        /// <summary>Sunucuya göre giriş sürüyor mu (adım <c>done</c> değil). Sürerken avlunun eylemleri kapalıdır.</summary>
        public static bool InProgress(SyncResponse state) => state?.Intro != null && state.Intro.Step != IntroScript.StepDone;

        /// <summary>Katmanın modeli; giriş bitti ve son sayfalar da okunduysa ya da sürüm bilinmiyorsa null (katman görünmez).</summary>
        public static IntroModel Build(YardInput input, IntroFlow flow, ActionGate gate)
        {
            var state = input?.State;
            var intro = state?.Intro;
            if (intro == null || flow == null)
            {
                return null;
            }

            flow.Observe(state);
            var script = IntroScript.For(intro.Variant);
            if (script == null)
            {
                return null;
            }

            IntroSceneScript scene;
            IReadOnlyList<IntroPage> pages;
            if (intro.Step == IntroScript.StepDone)
            {
                if (!flow.Epilogue)
                {
                    return null;
                }

                scene = script.SceneOf(IntroScene.FirstMelt);
                pages = scene.After;
            }
            else
            {
                scene = script.SceneOf(intro.Step);
                if (scene == null)
                {
                    return null;
                }

                pages = scene.Pages;
            }

            flow.Clamp(pages.Count);
            var page = pages[flow.Page];
            var model = new IntroModel
            {
                Scene = scene.Scene,
                Title = scene.Title,
                Text = page.Text,
                Page = flow.Page,
                Pages = pages.Count,
                After = intro.Step == IntroScript.StepDone,
            };
            Show(model, page, state, input, flow);
            if (model.LastPage)
            {
                Act(model, scene, state, input, gate ?? ActionGate.Open, intro.Step == IntroScript.StepDone);
            }
            else
            {
                model.Hint = IntroFlow.TapHint;
            }

            return model;
        }

        private static void Show(IntroModel model, IntroPage page, SyncResponse state, YardInput input, IntroFlow flow)
        {
            switch (page.Shows)
            {
                case IntroShows.Paid:
                    model.Paid = Enumerable.Range(1, IntroScript.PaidRows).Select(PaidRow).ToList();
                    break;
                case IntroShows.Crow:
                    var line = flow.Line(page.Trigger, input);
                    model.Crow = line != null ? YardModels.CrowText(line.Text) : null;
                    break;
                case IntroShows.Door:
                    var door = IntroDoor(state);
                    model.Card = door == null ? "Kapıda kimse yok." : DoorCard(door);
                    break;
                case IntroShows.Tutorial:
                    model.Card = TutorialCard(state, input);
                    break;
                case IntroShows.Item:
                    var item = IntroItem(state);
                    model.Card = item == null ? "Envanter boş." : "Seferden gelen: " + YardModels.ItemName(input.Content, item);
                    break;
                case IntroShows.LedgerPage:
                    var first = (state.Ledger?.Pages ?? new List<LedgerPageView>()).OrderBy(p => p.Number).FirstOrDefault();
                    // Metin içerikten (F3-07): sunucu yalnızca anının kimliğini verir.
                    model.Card = first == null ? null : "Sayfa " + first.Number + " · " + LedgerScreens.MemoryText(input.Content, first);
                    break;
            }
        }

        /// <summary>Paid sütununda bir satır: yer tutucu (babanın ödediği satırlar, F3-11), yanında tik.</summary>
        public static string PaidRow(int number) => "[PH] Paid · satır " + number + "  √";

        private static void Act(IntroModel model, IntroSceneScript scene, SyncResponse state, YardInput input, ActionGate gate, bool after)
        {
            if (after)
            {
                model.Action = new ButtonModel(IntroScript.CloseAction, true);
                model.Command = new IntroCommand { Kind = IntroCommandKind.Close };
                return;
            }

            switch (scene.Scene)
            {
                case IntroScene.Death:
                    Intent(model, scene.Action, IntroIntents.WitnessDeath, gate);
                    break;
                case IntroScene.Name:
                    Intent(model, scene.Action, IntroIntents.AcceptName, gate);
                    break;
                case IntroScene.FirstHero:
                    var door = IntroDoor(state);
                    model.Action = ButtonModel.Gated(scene.Action, gate, door != null, "Kapıda kimse yok.");
                    model.Command = door == null ? null : new IntroCommand { Kind = IntroCommandKind.AcceptDoor, Target = door.Id };
                    break;
                case IntroScene.Tutorial:
                    Tutorial(model, scene, state, input, gate);
                    break;
                case IntroScene.FirstMelt:
                    var item = IntroItem(state);
                    model.Action = ButtonModel.Gated(scene.Action, gate, item != null, "Eritilecek eşya yok.");
                    model.Command = item == null ? null : new IntroCommand { Kind = IntroCommandKind.Melt, Target = item.Id };
                    break;
            }
        }

        private static void Intent(IntroModel model, string label, string intent, ActionGate gate)
        {
            model.Action = ButtonModel.Gated(label, gate);
            model.Command = new IntroCommand { Kind = IntroCommandKind.Intent, Intent = intent };
        }

        /// <summary>Sefer başlamadıysa indir; sürüyorsa düğme kapalı, kalan süre yazılı; bittiyse dönüşü karşıla.</summary>
        private static void Tutorial(IntroModel model, IntroSceneScript scene, SyncResponse state, YardInput input, ActionGate gate)
        {
            var tutorial = state.Intro.Tutorial;
            if (tutorial?.StartedAt == null)
            {
                Intent(model, scene.Action, IntroIntents.StartTutorial, gate);
                return;
            }

            if (TutorialFinished(tutorial, Now(state, input)))
            {
                Intent(model, "Dönüşü karşıla", IntroIntents.CollectTutorial, gate);
                return;
            }

            model.Action = new ButtonModel("Kuyuda…", false, "Kahraman henüz dönmedi.");
            model.Command = null;
        }

        private static bool TutorialFinished(TutorialView tutorial, DateTimeOffset now) =>
            tutorial.Finished || (tutorial.EndsAt != null && now >= tutorial.EndsAt.Value);

        private static string TutorialCard(SyncResponse state, YardInput input)
        {
            var tutorial = state.Intro.Tutorial;
            if (tutorial == null)
            {
                return null;
            }

            var hero = (state.Heroes ?? new List<HeroView>()).FirstOrDefault(h => h.Id == tutorial.Hero);
            var head = (hero?.Name ?? "?") + " · " + YardModels.LayerTitle(input.Content, tutorial.Layer);
            if (tutorial.StartedAt == null)
            {
                return head + " · " + YardModels.Duration(TimeSpan.FromSeconds(tutorial.DurationSeconds));
            }

            var now = Now(state, input);
            if (TutorialFinished(tutorial, now))
            {
                return head + " · döndü";
            }

            return head + " · kalan " + YardModels.Duration(tutorial.EndsAt.Value - now);
        }

        private static DateTimeOffset Now(SyncResponse state, YardInput input) => input.ServerNow ?? state.ServerTime;

        private static DoorHeroView IntroDoor(SyncResponse state) =>
            (state.Lodge?.Door ?? new List<DoorHeroView>()).FirstOrDefault(d => d.Kind == "intro");

        /// <summary>Eritilecek eşya: kuşanılmamış ilk eşya (sunucunun sırasıyla; girişte envanterde yalnızca seferin eşyası vardır).</summary>
        private static ItemView IntroItem(SyncResponse state) =>
            (state.Inventory ?? new List<ItemView>()).FirstOrDefault(i => i.EquippedHero == null);

        private static string DoorCard(DoorHeroView door)
        {
            var lines = new List<string> { door.Name + " · " + YardModels.ClassName(door.Class) };
            var about = string.Join(" · ", new[] { door.Profession, door.Origin }.Where(s => !string.IsNullOrEmpty(s)));
            if (about.Length > 0)
            {
                lines.Add(about);
            }

            if (!string.IsNullOrEmpty(door.Wish))
            {
                lines.Add("Dilek: " + door.Wish);
            }

            return string.Join("\n", lines);
        }
    }
}
