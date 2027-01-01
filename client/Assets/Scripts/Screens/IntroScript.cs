using System;
using System.Collections.Generic;
using System.Linq;

namespace ErlikBorcu.Client.Screens
{
    /// <summary>Girişin beş sahnesi (F3-04). Sunucunun adımlarına denk gelir; dördüncü ve beşinci sahne arasında sefer sürer.</summary>
    public enum IntroScene
    {
        Death = 0,
        Name = 1,
        FirstHero = 2,
        Tutorial = 3,
        FirstMelt = 4,
    }

    /// <summary>Sayfanın anlatının yanında gösterdiği şey.</summary>
    public enum IntroShows
    {
        Nothing = 0,

        /// <summary>Defterin Paid sütunu: uzun, her satırın yanında tik (yer tutucu satırlar, F3-07/F3-11).</summary>
        Paid = 1,

        /// <summary>Crow'un satırı: replik motorundan (<see cref="IntroPage.Trigger"/>).</summary>
        Crow = 2,

        /// <summary>Kapıdaki hikâyeli kahraman ve dileği.</summary>
        Door = 3,

        /// <summary>Öğretici seferin durumu (kalan süre ya da döndü).</summary>
        Tutorial = 4,

        /// <summary>Seferden gelen eşya.</summary>
        Item = 5,

        /// <summary>Defterin kendiliğinden yazılan ilk sayfası.</summary>
        LedgerPage = 6,
    }

    /// <summary>Bir sayfa: anlatı cümlesi (kanondan birebir) ve yanında gösterilen şey.</summary>
    public sealed class IntroPage
    {
        public IntroPage(string text, IntroShows shows = IntroShows.Nothing, string trigger = null)
        {
            Text = text ?? "";
            Shows = shows;
            Trigger = trigger;
        }

        public string Text { get; }

        public IntroShows Shows { get; }

        /// <summary>Crow'un satırı için replik motorunun tetikleyicisi (<c>on_intro_…</c>); yoksa null.</summary>
        public string Trigger { get; }
    }

    /// <summary>Bir sahne: sunucu adımı, başlık, sayfalar ve sahnenin düğmesi. <see cref="After"/>: eylemden sonra okunan sayfalar.</summary>
    public sealed class IntroSceneScript
    {
        public IntroSceneScript(IntroScene scene, string step, string title, string action, IReadOnlyList<IntroPage> pages,
            IReadOnlyList<IntroPage> after = null)
        {
            Scene = scene;
            Step = step;
            Title = title;
            Action = action;
            Pages = pages;
            After = after ?? Array.Empty<IntroPage>();
        }

        public IntroScene Scene { get; }

        /// <summary>Sunucunun adımı (<c>intro.step</c>).</summary>
        public string Step { get; }

        public string Title { get; }

        /// <summary>Son sayfadaki düğmenin adı.</summary>
        public string Action { get; }

        public IReadOnlyList<IntroPage> Pages { get; }

        public IReadOnlyList<IntroPage> After { get; }
    }

    /// <summary>
    /// Girişin metni. Sürüm parametresi sunucunun <c>intro.variant</c>'ıdır; şimdilik yalnızca ilk kuşağın girişi var
    /// (<see cref="FirstGeneration"/>). Sonraki kuşakların kısa girişi F6'da gelir; bilinmeyen sürümde giriş katmanı açılmaz.
    /// Anlatı cümleleri Kurgu İncili'nden birebirdir: bir sahnenin sayfaları boşlukla birleşince kanon metni verir
    /// (Crow'un sözleri replik motorundan gelir, <c>replikler.csv</c>'deki <c>on_intro_</c> satırları).
    /// </summary>
    public sealed class IntroScript
    {
        public const string FirstGeneration = "first_generation";

        public const string StepDeath = "death";
        public const string StepName = "name";
        public const string StepFirstHero = "first_hero";
        public const string StepTutorial = "tutorial_expedition";
        public const string StepFirstMelt = "first_melt";
        public const string StepDone = "done";

        public const string NameTrigger = "on_intro_name";
        public const string FirstMeltTrigger = "on_intro_first_melt";

        /// <summary>Paid sütununun yer tutucu satırları (babanın ödediği satırlar; gerçek metin F3-11, defter ekranı F3-07).</summary>
        public const int PaidRows = 9;

        private static readonly IntroScript First = new IntroScript(FirstGeneration, new[]
        {
            new IntroSceneScript(IntroScene.Death, StepDeath, "I · Ölüm", "Mektubu katla", new[]
            {
                new IntroPage("Gece yarısı, Ancestral Yard; tek ışık örsün kızıllığı."),
                new IntroPage("Er'in babası Silent Erlik örsün başında, çekici elinde ölü."),
                new IntroPage("Örsün üstünde yarım kalmış bir darbe izi."),
                new IntroPage("Geriye Black Anvil, Ledger of Debt ve bir mektup kalır: \"Borcu öde. Benim yapamadığımı yap.\""),
            }),
            new IntroSceneScript(IntroScene.Name, StepName, "II · Ad", "Defteri kapat", new[]
            {
                new IntroPage("Black Crow kuyunun ağzına konar ve ilk kez konuşur, Er'e yeni adını verir: Erlik."),
                new IntroPage("Defteri açar ve yalnızca \"Paid\" sütununu gösterir; sütun uzundur, her satırın yanında bir tik vardır.", IntroShows.Paid),
                new IntroPage("Sonra hemen \"Er\" demeye döner:", IntroShows.Crow, NameTrigger),
            }),
            new IntroSceneScript(IntroScene.FirstHero, StepFirstHero, "III · İlk kahraman", "Kapıyı aç", new[]
            {
                new IntroPage("Kapı çalınır."),
                new IntroPage("Hikâyeli kahramanlardan biri dileğiyle gelir.", IntroShows.Door),
            }),
            new IntroSceneScript(IntroScene.Tutorial, StepTutorial, "IV · Öğretici sefer", "Kuyuya indir", new[]
            {
                new IntroPage("Öğretici sefer: kahraman kuyudan iner, ilk kormosu yener ve bir eşyayla döner.", IntroShows.Tutorial),
            }),
            new IntroSceneScript(IntroScene.FirstMelt, StepFirstMelt, "V · İlk eritme", "Örste erit", new[]
            {
                new IntroPage("Eşya Black Anvil'de eritilir.", IntroShows.Item),
            }, new[]
            {
                new IntroPage("Örs bir an parlar ve defterin ilk sayfası kendiliğinden yazılır: Goldblack'in bir anısı.", IntroShows.LedgerPage),
                new IntroPage("", IntroShows.Crow, FirstMeltTrigger),
            }),
        });

        private IntroScript(string variant, IReadOnlyList<IntroSceneScript> scenes)
        {
            Variant = variant;
            Scenes = scenes;
        }

        public string Variant { get; }

        public IReadOnlyList<IntroSceneScript> Scenes { get; }

        /// <summary>Sürümün metni; bilinmeyen sürümde null (giriş katmanı açılmaz, eylemler yine sunucu bitirene dek kapalı).</summary>
        public static IntroScript For(string variant) => variant == FirstGeneration ? First : null;

        /// <summary>Sunucu adımının sahnesi; <c>done</c> ya da bilinmeyen adımda null.</summary>
        public IntroSceneScript SceneOf(string step) => Scenes.FirstOrDefault(s => s.Step == step);

        public IntroSceneScript SceneOf(IntroScene scene) => Scenes.First(s => s.Scene == scene);

        /// <summary>Son eylemden sonra avluya dönüş düğmesi.</summary>
        public const string CloseAction = "Avluya çık";
    }
}
