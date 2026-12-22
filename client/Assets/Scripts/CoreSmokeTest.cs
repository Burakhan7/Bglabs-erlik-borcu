using ErlikBorcu.Core.Random;
using UnityEngine;

namespace ErlikBorcu.Client
{
    /// <summary>
    /// Test sahnelerinde ErlikBorcu.Core DLL'ini çağırır; sonucu SplitMix64 referans değerleriyle
    /// karşılaştırıp ekrana ve konsola yazar. IL2CPP build'inde de aynı değerleri vermelidir.
    /// </summary>
    public sealed class CoreSmokeTest : MonoBehaviour
    {
        // core/ErlikBorcu.Core.Tests/XorShift128PlusTests.cs ile aynı değerler (xorshift128+, seed = 0).
        private static readonly ulong[] Expected =
        {
            0x509946A41CD733A3UL,
            0x020EE24BB357EE47UL,
            0x5FB8E9CD63BB975EUL,
        };

        public bool Passed { get; private set; }

        public string Message { get; private set; } = "";

        public static bool CoreMatchesReference()
        {
            var rng = new XorShift128Plus(0);
            foreach (var expected in Expected)
            {
                if (rng.NextULong() != expected)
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
