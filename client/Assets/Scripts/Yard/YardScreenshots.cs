using System;
using System.Collections;
using System.IO;
using ErlikBorcu.Client.Screens;
using UnityEngine;

namespace ErlikBorcu.Client.Yard
{
    /// <summary>
    /// CI ekran görüntüsü (F3-02): <c>BlackAnvil -yardShots klasör -screen-fullscreen 0</c>. Hub'a örnek durumu
    /// (<see cref="YardDemo"/>) verir, iki düzende birkaç ekranın PNG'sini yazar ve çıkar. Sunucuya bağlanmaz, eylem göndermez.
    /// Bayrak yoksa hiçbir şey yapmaz.
    /// </summary>
    public sealed class YardScreenshots : MonoBehaviour
    {
        public const string Flag = "-yardShots";

        private const string LogPrefix = "YARD_SHOT=";

        private string _directory;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void FromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, Flag);
            if (i < 0 || i + 1 >= args.Length)
            {
                return;
            }

            var go = new GameObject("Yard Screenshots");
            DontDestroyOnLoad(go);
            go.AddComponent<YardScreenshots>()._directory = args[i + 1];
        }

        private IEnumerator Start()
        {
            var exitCode = 1;
            var hub = FindAnyObjectByType<YardHub>();
            if (hub == null)
            {
                Debug.LogError("[Erlik] -yardShots: sahnede YardHub yok.");
                Application.Quit(exitCode);
                yield break;
            }

            // Açılış ekranı (Unity splash) sönmeden çekilen görüntü kararır.
            while (!UnityEngine.Rendering.SplashScreen.isFinished)
            {
                yield return null;
            }

            Directory.CreateDirectory(_directory);
            var content = YardContent.From(CoreSmokeTest.LoadContent());
            hub.UseSource(() => YardDemo.Input(content));
            var navigation = hub.Navigation;

            yield return Shot(hub, YardHub.Layout.Portrait, "portrait-sefer", () => navigation.Select(YardTab.Expedition));
            yield return Shot(hub, YardHub.Layout.Portrait, "portrait-avlu", () => navigation.Select(YardTab.Yard));
            yield return Shot(hub, YardHub.Layout.Portrait, "portrait-kapi", () => navigation.Open(YardPlace.Door));
            yield return Shot(hub, YardHub.Layout.Portrait, "portrait-ayna", () => navigation.Open(YardPlace.Mirror));
            yield return Shot(hub, YardHub.Layout.Landscape, "landscape-sefer", () => navigation.Select(YardTab.Expedition));
            yield return Shot(hub, YardHub.Layout.Landscape, "landscape-konak", () =>
            {
                navigation.Select(YardTab.Gear);
                navigation.SelectHero(YardDemo.Aybike);
            });
            yield return Shot(hub, YardHub.Layout.Landscape, "landscape-kapi", () =>
            {
                navigation.Open(YardPlace.Door);
                navigation.BeginReplace(YardDemo.Visitor);
            });
            yield return Shot(hub, YardHub.Layout.Landscape, "landscape-mezarlik", () => navigation.Open(YardPlace.Graveyard));

            // Dördüncü kademe (F3-03): aynı satır alçak tonda, balon sönük ve küçük (yer tutucu görsel fark, F3-09).
            hub.UseSource(() =>
            {
                var input = YardDemo.Input(content);
                input.State.CrowAddress = "master_low_voice";
                return input;
            });
            yield return Shot(hub, YardHub.Layout.Portrait, "portrait-alcak-ses", () => navigation.Select(YardTab.Expedition));

            // Sefer ekranları (F3-05): başlatma formu, derin seferin riski ve onayı, tütsü, dönüş raporu (iki düzende).
            yield return ExpeditionShots(hub, content, YardHub.Layout.Portrait, "portrait");
            yield return ExpeditionShots(hub, content, YardHub.Layout.Landscape, "landscape");

            // Örs (F3-06): seçim ve kart, reroll onayı ve sonucu (eski/yeni yan yana, Crow), Heirloom uyarısı, eritme (örs parlar),
            // dönüş raporunda kahramanı eritme onayı (iki düzende).
            yield return AnvilShots(hub, content, YardHub.Layout.Portrait, "portrait");
            yield return AnvilShots(hub, content, YardHub.Layout.Landscape, "landscape");

            // Defter (F3-07): Paid sütunu ve açık sayfa (son sayfa), ardından Paid satırından açılan eski bir sayfa (iki düzende).
            yield return LedgerShots(hub, content, YardHub.Layout.Portrait, "portrait");
            yield return LedgerShots(hub, content, YardHub.Layout.Landscape, "landscape");

            // Giriş (F3-04): avlunun üstünde beş sahne, örnek adımlarla (IntroDemo). Sayfa, sahnenin ilk sayfasından dokunarak.
            yield return IntroShot(hub, content, YardHub.Layout.Portrait, "portrait-giris-1-olum", IntroScript.StepDeath, 0);
            yield return IntroShot(hub, content, YardHub.Layout.Portrait, "portrait-giris-1-mektup", IntroScript.StepDeath, 3);
            yield return IntroShot(hub, content, YardHub.Layout.Portrait, "portrait-giris-2-paid", IntroScript.StepName, 1);
            yield return IntroShot(hub, content, YardHub.Layout.Portrait, "portrait-giris-2-crow", IntroScript.StepName, 2);
            yield return IntroShot(hub, content, YardHub.Layout.Portrait, "portrait-giris-3-kapi", IntroScript.StepFirstHero, 1);
            yield return IntroShot(hub, content, YardHub.Layout.Portrait, "portrait-giris-4-sefer", IntroScript.StepTutorial, 0, 30);
            yield return IntroShot(hub, content, YardHub.Layout.Portrait, "portrait-giris-5-erit", IntroScript.StepFirstMelt, 0);
            yield return IntroShot(hub, content, YardHub.Layout.Portrait, "portrait-giris-5-defter", IntroScript.StepDone, 0);
            yield return IntroShot(hub, content, YardHub.Layout.Portrait, "portrait-giris-5-crow", IntroScript.StepDone, 1);
            yield return IntroShot(hub, content, YardHub.Layout.Landscape, "landscape-giris-1-olum", IntroScript.StepDeath, 0);
            yield return IntroShot(hub, content, YardHub.Layout.Landscape, "landscape-giris-2-paid", IntroScript.StepName, 1);
            yield return IntroShot(hub, content, YardHub.Layout.Landscape, "landscape-giris-3-kapi", IntroScript.StepFirstHero, 1);
            yield return IntroShot(hub, content, YardHub.Layout.Landscape, "landscape-giris-5-erit", IntroScript.StepFirstMelt, 0);
            yield return IntroShot(hub, content, YardHub.Layout.Landscape, "landscape-giris-5-crow", IntroScript.StepDone, 1);

            exitCode = 0;
            Application.Quit(exitCode);
        }

        /// <summary>
        /// Sefer ekranlarının dört görüntüsü: sıradan sefer formu (iki kahraman seçili, form panelin altında), derin seferin riski ve
        /// onayı, tütsülü kuyruk ve Crow satırlı dönüş raporu (derin: ganimet kartları, yaralı, ölüm kararı).
        /// </summary>
        private IEnumerator ExpeditionShots(YardHub hub, YardContent content, YardHub.Layout layout, string prefix)
        {
            var navigation = hub.Navigation;
            IYardActions actions = hub;
            hub.UseSource(() => YardDemo.Input(content, online: true));
            yield return Shot(hub, layout, prefix + "-sefer-formu", () =>
            {
                navigation.ResetDraft();
                navigation.Select(YardTab.Expedition);
                navigation.ToggleHero(YardDemo.Kaan);
                navigation.ToggleHero(YardDemo.Bori);
            }, after: () => hub.ScrollPanelTo(0));
            yield return Shot(hub, layout, prefix + "-sefer-derin", () =>
            {
                navigation.ResetDraft();
                navigation.Select(YardTab.Expedition);
                actions.SelectKind(StartKind.Deep);
                navigation.ToggleHero(YardDemo.Kaan);
                navigation.SelectTelling(true);
            }, after: () => hub.ScrollPanelTo(0));
            yield return Shot(hub, layout, prefix + "-sefer-tutsu", () =>
            {
                navigation.ResetDraft();
                navigation.Select(YardTab.Expedition);
            });

            // Rapor: aynı rapor nesnesi her çizimde (Crow satırı bir kez seçilir ve raporda kalır).
            var report = YardDemo.ReportInput(content, online: true);
            hub.UseSource(() =>
            {
                var input = YardDemo.ReportInput(content, online: true);
                input.Reports = report.Reports;
                return input;
            });
            yield return Shot(hub, layout, prefix + "-donus-raporu", () => navigation.Select(YardTab.Expedition));
            navigation.ResetDraft();
        }

        /// <summary>
        /// Örsün altı görüntüsü. Eylemler sunucuya gitmez: hub'ın test dikişi (<see cref="YardHub.Intercept"/>) örnek yanıtı verir
        /// (<see cref="YardDemo.AnvilReply"/>); Crow'un satırı gerçek replik motorundan.
        /// </summary>
        private IEnumerator AnvilShots(YardHub hub, YardContent content, YardHub.Layout layout, string prefix)
        {
            var navigation = hub.Navigation;
            IYardActions actions = hub;
            hub.UseSource(() => YardDemo.Input(content, online: true));
            hub.Intercept = action =>
            {
                // Eritme defterin son sayfasını yazmış gibi (F3-07): sonuçta "Deftere geç".
                action.Anvil = YardDemo.AnvilReply(action.Kind == YardActionKind.Reroll, action.Item, pageWritten: 3);
                return true;
            };
            yield return Shot(hub, layout, prefix + "-ors-secim", () =>
            {
                navigation.Select(YardTab.Anvil);
                navigation.SelectAnvilItem(YardDemo.Mail);
            });
            yield return Shot(hub, layout, prefix + "-ors-dov-onay", () =>
            {
                navigation.SelectAnvilItem(YardDemo.Mail);
                navigation.AskReroll();
            });
            yield return Shot(hub, layout, prefix + "-ors-dov-sonuc", () =>
            {
                navigation.SelectAnvilItem(YardDemo.Mail);
                hub.Refresh();
                actions.Reroll(YardDemo.Mail);
            });
            yield return Shot(hub, layout, prefix + "-ors-heirloom", () =>
            {
                navigation.SelectAnvilItem(YardDemo.Heirloom);
                navigation.AskMelt(true);
            });
            yield return Shot(hub, layout, prefix + "-ors-eritme", () =>
            {
                navigation.SelectAnvilItem(YardDemo.Trinket);
                hub.Refresh();
                actions.Melt(YardDemo.Trinket);
            }, 0.3f);
            navigation.ClearAnvilResult();

            var report = YardDemo.ReportInput(content, online: true);
            hub.UseSource(() =>
            {
                var input = YardDemo.ReportInput(content, online: true);
                input.Reports = report.Reports;
                return input;
            });
            yield return Shot(hub, layout, prefix + "-olum-erit", () =>
            {
                navigation.Select(YardTab.Expedition);
                navigation.AskHeroMelt(YardDemo.Kaan);
            }, after: () => hub.ScrollPanelTo(0));
            navigation.CancelAnvil();
            hub.Intercept = null;
        }

        /// <summary>Defterin iki görüntüsü: örnek durumun defteri (iki kuşak, üç anı sayfası, beş Paid satırı).</summary>
        private IEnumerator LedgerShots(YardHub hub, YardContent content, YardHub.Layout layout, string prefix)
        {
            var navigation = hub.Navigation;
            hub.UseSource(() => YardDemo.Input(content, online: true));
            // Açık sayfa düzenler arasında korunur; ilk görüntü son sayfayla (varsayılan) başlar.
            yield return Shot(hub, layout, prefix + "-defter", () =>
            {
                navigation.Select(YardTab.Ledger);
                navigation.SelectLedgerPage(3);
            });
            yield return Shot(hub, layout, prefix + "-defter-sayfa", () => navigation.OpenLedgerPage(1), after: () => hub.ScrollPanelTo(0));
        }

        /// <summary>Girişin bir sayfası: adımın örnek durumu, sahnenin ilk sayfasından <paramref name="page"/> kez dokunulmuş.</summary>
        private IEnumerator IntroShot(YardHub hub, YardContent content, YardHub.Layout layout, string name, string step, int page,
            int? tutorialSeconds = null)
        {
            return Shot(hub, layout, name, () =>
            {
                // Hesap var sayılır ki düğmeler açık görünsün; eylem yine gitmez (UseSource: run yok).
                hub.UseSource(() => IntroDemo.Input(content, step, online: true, tutorialSeconds: tutorialSeconds));
                hub.Navigation.Select(YardTab.Yard);
                hub.Refresh();
                for (var i = 0; i < page; i++)
                {
                    hub.IntroFlow.Next();
                }
            }, YardHub.IntroFadeSeconds + 0.1f);
        }

        private IEnumerator Shot(YardHub hub, YardHub.Layout layout, string name, Action navigate, float settle = 0, Action after = null)
        {
            var size = layout == YardHub.Layout.Portrait ? new Vector2Int(720, 1280) : new Vector2Int(1280, 720);
            Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
            for (var i = 0; i < 10 && (Screen.width != size.x || Screen.height != size.y); i++)
            {
                yield return null;
            }

            hub.ForceLayout(layout);
            if (navigate != null)
            {
                navigate();
            }

            hub.Refresh();
            for (var i = 0; i < 3; i++)
            {
                yield return null;
            }

            if (after != null)
            {
                after();
                yield return null;
            }

            if (settle > 0)
            {
                yield return new WaitForSecondsRealtime(settle);
            }

            yield return new WaitForEndOfFrame();
            var texture = ScreenCapture.CaptureScreenshotAsTexture();
            var path = Path.Combine(_directory, name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Destroy(texture);
            Debug.Log(LogPrefix + path + " " + Screen.width + "x" + Screen.height);
        }
    }
}
