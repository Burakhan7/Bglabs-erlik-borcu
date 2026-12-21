using ErlikBorcu.Core;
using UnityEngine;

namespace ErlikBorcu.Client
{
    /// <summary>
    /// Test sahnelerinde ErlikBorcu.Core DLL'ini çağırır; sonucu SplitMix64 referans değerleriyle
    /// karşılaştırıp ekrana ve konsola yazar.
    /// </summary>
    public sealed class CoreSmokeTest : MonoBehaviour
    {
        // core/ErlikBorcu.Core.Tests/DeterministicRandomTests.cs ile aynı değerler (seed = 0).
        private static readonly ulong[] Expected =
        {
            0xE220A8397B1DCDAFUL,
            0x6E789E6AA1B965F4UL,
            0x06C45D188009454FUL,
        };

        public bool Passed { get; private set; }

        public string Message { get; private set; } = "";

        public static bool CoreMatchesReference()
        {
            var rng = new DeterministicRandom(0);
            foreach (var expected in Expected)
            {
                if (rng.NextUInt64() != expected)
                {
                    return false;
                }
            }

            return true;
        }

        private void Start()
        {
            Passed = CoreMatchesReference();
            Message = Passed ? "ErlikBorcu.Core: OK" : "ErlikBorcu.Core: HATALI SONUÇ";

            if (Passed)
            {
                Debug.Log(Message, this);
            }
            else
            {
                Debug.LogError(Message, this);
            }
        }

        private void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, Screen.height / 30) };
            GUI.Label(new Rect(16, 16, Screen.width - 32, Screen.height / 8f), Message, style);
        }
    }
}
