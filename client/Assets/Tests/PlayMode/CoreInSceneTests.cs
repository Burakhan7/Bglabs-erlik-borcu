using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ErlikBorcu.Client.Tests
{
    public class CoreInSceneTests
    {
        [UnityTest]
        public IEnumerator Scene_CallsCore([Values("TestPortrait", "TestLandscape")] string sceneName)
        {
            yield return SceneManager.LoadSceneAsync(sceneName);
            yield return null;

            var smokeTest = Object.FindAnyObjectByType<CoreSmokeTest>();
            Assert.IsNotNull(smokeTest);
            Assert.IsTrue(smokeTest.Passed, smokeTest.Message);
            StringAssert.Contains("İçerik ", smokeTest.Message);
            Assert.AreEqual(3, smokeTest.Message.Split('\n').Count(l => l.StartsWith("Eşya ")), smokeTest.Message);
            StringAssert.Contains("ExcessiveReroll", smokeTest.Message);
            StringAssert.Contains("eritildi", smokeTest.Message);
            StringAssert.Contains("kormos", smokeTest.Message);
            StringAssert.Contains("kalan bütçe 1080 dk", smokeTest.Message);
            StringAssert.Contains("Derin sefer: 20 sefer, ", smokeTest.Message);
            StringAssert.Contains("Boss Goldblack: ", smokeTest.Message);
            StringAssert.Contains("Karalık kademesi: Erlik", smokeTest.Message);
        }
    }
}
