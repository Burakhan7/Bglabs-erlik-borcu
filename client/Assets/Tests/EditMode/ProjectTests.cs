using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ErlikBorcu.Client.Tests
{
    public class ProjectTests
    {
        [TestCase("Assets/Scenes/TestPortrait.unity", 360, 640)]
        [TestCase("Assets/Scenes/TestLandscape.unity", 640, 360)]
        public void Scene_OpensWithPixelPerfectCamera(string path, int width, int height)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            Assert.IsTrue(scene.isLoaded);

            var camera = Object.FindAnyObjectByType<PixelPerfectCamera>();
            Assert.IsNotNull(camera);
            Assert.AreEqual(32, camera.assetsPPU);
            Assert.AreEqual(width, camera.refResolutionX);
            Assert.AreEqual(height, camera.refResolutionY);
            Assert.IsNotNull(Object.FindAnyObjectByType<CoreSmokeTest>());
            Assert.IsTrue(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == path));
        }

        [Test]
        public void PlayerSettings_UseApprovedNames()
        {
            Assert.AreEqual("Black Anvil: Erlik's Debt", PlayerSettings.productName);
            foreach (var target in new[] { NamedBuildTarget.Standalone, NamedBuildTarget.Android, NamedBuildTarget.iOS })
            {
                Assert.AreEqual("com.bglabs.blackanvil", PlayerSettings.GetApplicationIdentifier(target));
            }
        }

        [Test]
        public void Android_UsesArm64Il2CppAndPlayTargetApi()
        {
            Assert.AreEqual(ScriptingImplementation.IL2CPP, PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android));
            Assert.AreEqual(AndroidArchitecture.ARM64, PlayerSettings.Android.targetArchitectures);
            Assert.AreEqual(26, (int)PlayerSettings.Android.minSdkVersion);
            Assert.AreEqual(36, (int)PlayerSettings.Android.targetSdkVersion);
        }

        [Test]
        public void Core_MatchesReferenceValues() => Assert.IsTrue(CoreSmokeTest.CoreMatchesReference());

        [Test]
        public void Content_LoadsFromResources_WithEveryTable()
        {
            var pack = CoreSmokeTest.LoadContent();
            Assert.AreEqual(ErlikBorcu.Core.Content.ContentPack.SupportedFormatVersion, pack.FormatVersion);
            Assert.AreEqual(12, pack.ContentVersion.Length);
            Assert.Greater(pack.Items.Count, 0);
            Assert.Greater(pack.Affixes.Count, 0);
            Assert.Greater(pack.Layers.Count, 0);
            Assert.Greater(pack.Bosses.Count, 0);
            Assert.Greater(pack.Heroes.Count, 0);
            Assert.Greater(pack.Barks.Count, 0);
            Assert.Greater(pack.Glossary.Count, 0);
            StringAssert.StartsWith("İçerik " + pack.ContentVersion + ":", CoreSmokeTest.ContentSummary(pack));
        }

        [Test]
        public void SmokeItems_AreThreeDeterministicItemsWithRarityAndAffixes()
        {
            var pack = CoreSmokeTest.LoadContent();
            var first = CoreSmokeTest.SmokeItems(pack);
            Assert.AreEqual(3, first.Count);
            CollectionAssert.AreEqual(first, CoreSmokeTest.SmokeItems(CoreSmokeTest.LoadContent()));
            foreach (var line in first)
            {
                StringAssert.StartsWith("Eşya ", line);
                Assert.IsTrue(System.Enum.GetNames(typeof(ErlikBorcu.Core.Content.Rarity)).Any(r => line.Contains(" " + r + " ")), line);
            }
        }

        [Test]
        public void SmokeAnvil_FiresExcessiveRerollOnce_ThenMelts()
        {
            var lines = CoreSmokeTest.SmokeAnvil(CoreSmokeTest.LoadContent());
            Assert.AreEqual(3, lines.Count, string.Join("\n", lines));
            StringAssert.Contains("21. reroll", lines[0]);
            StringAssert.Contains("ExcessiveReroll", lines[0]);
            StringAssert.StartsWith("Örs: 21 reroll", lines[1]);
            StringAssert.Contains("eşya yok oldu", lines[2]);
        }

        [Test]
        public void SmokeExpedition_RunsThirtyMinutes_Deterministically()
        {
            var pack = CoreSmokeTest.LoadContent();
            var state = CoreSmokeTest.SmokeExpedition(pack);
            Assert.IsTrue(state.IsFinished);
            Assert.AreEqual(CoreSmokeTest.SmokeExpeditionMinutes, state.MinutesElapsed, CoreSmokeTest.DescribeExpedition(state));
            Assert.Greater(state.Kills, 0);
            Assert.Greater(state.Depth.BasisPoints, 0);
            Assert.AreEqual(CoreSmokeTest.DescribeExpedition(state), CoreSmokeTest.DescribeExpedition(CoreSmokeTest.SmokeExpedition(pack)));
            StringAssert.StartsWith("Sefer ", CoreSmokeTest.DescribeExpedition(state));
        }

        [Test]
        public void SmokeIncense_ThreeIncenseLeave1080MinutesOfBudget()
        {
            var lines = CoreSmokeTest.SmokeIncense(CoreSmokeTest.LoadContent());
            Assert.AreEqual(4, lines.Count, string.Join("\n", lines));
            for (var i = 0; i < 3; i++)
            {
                StringAssert.Contains("Completed, 120 dk", lines[i]);
            }

            StringAssert.Contains("sefer 360 dk", lines[3]);
            StringAssert.EndsWith("kalan bütçe 1080 dk", lines[3]);
        }

        [Test]
        public void SmokeDeep_RunsTwentyDeepExpeditions_WithoutTouchingTheBudget()
        {
            var pack = CoreSmokeTest.LoadContent();
            var line = CoreSmokeTest.SmokeDeep(pack);
            StringAssert.StartsWith("Derin sefer: 20 sefer, ", line);
            StringAssert.Contains(" ölüm, ", line);
            StringAssert.Contains("ölümden sonra yeni derin sefer PendingDeathDecision", line);
            StringAssert.Contains("tütsü DeepExpedition", line);
            StringAssert.EndsWith("kuyruk bütçesi 1440 dk", line);
            Assert.AreEqual(line, CoreSmokeTest.SmokeDeep(pack));
        }

        [Test]
        public void SmokeBoss_AutoBattleAgainstGoldblack_ReplaysDeterministically()
        {
            var pack = CoreSmokeTest.LoadContent();
            var line = CoreSmokeTest.SmokeBoss(pack);
            StringAssert.StartsWith("Boss Goldblack: ", line);
            StringAssert.Contains(" tur, ", line);
            StringAssert.Contains("hash ", line);
            StringAssert.DoesNotContain("reddedildi", line);
            Assert.AreEqual(line, CoreSmokeTest.SmokeBoss(pack));
        }

        [Test]
        public void SmokeBlackening_WritesOnlyTheTier_NeverTheNumber()
        {
            var line = CoreSmokeTest.SmokeBlackening(CoreSmokeTest.LoadContent());
            Assert.AreEqual("Karalık kademesi: Erlik, hitap Erlik, ayna AnvilSoot, bir kez kuralı işledi", line);
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(line, "[0-9]"), line);

            // Sayı istemcide okunamaz: public üye yok.
            Assert.IsNull(typeof(ErlikBorcu.Core.Lineage.Blackening).GetProperty("Value"));
        }

        [Test]
        public void Client_CannotCreateOrReadRootSeeds()
        {
            // Kök seed'ler (kol_seed, season_seed) yalnızca sunucuda üretilir; istemcide açık kurucu ya da değer yoktur.
            foreach (var root in new[] { typeof(ErlikBorcu.Core.Random.KolSeed), typeof(ErlikBorcu.Core.Random.SeasonSeed) })
            {
                Assert.IsTrue(root.IsClass, root.Name);
                Assert.IsEmpty(root.GetConstructors(), root.Name);
                Assert.IsNull(root.GetProperty("Value"), root.Name);
            }
        }
    }
}
