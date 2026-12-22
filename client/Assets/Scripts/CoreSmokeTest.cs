using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Stats;
using UnityEngine;

namespace ErlikBorcu.Client
{
    /// <summary>
    /// Test sahnelerinde ErlikBorcu.Core DLL'ini çağırır; sonucu referans değerleriyle (xorshift128+, sabit
    /// nokta, stat sırası) karşılaştırıp ekrana ve konsola yazar. IL2CPP build'inde de aynı değerleri vermelidir.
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

            return FixedMatchesReference();
        }

        // core/ErlikBorcu.Core.Tests/FixedTests.cs ve StatCalculatorTests.cs ile aynı değerler.
        private static bool FixedMatchesReference()
        {
            if (Fixed.FromRatio(2, 3).Raw != 666_667 || Fixed.FromRatio(-2, 3).Raw != -666_667)
            {
                return false;
            }

            // 128 bitlik ara çarpım.
            if ((Fixed.FromRaw(3_037_000_499_975_000L) * Fixed.FromInt(3)).Raw != 9_111_001_499_925_000L)
            {
                return false;
            }

            // Her çarpan adımında yuvarlama, geliş sırasından bağımsız: 0.999999.
            var mods = new[]
            {
                StatModifier.Multiplier(StatType.Damage, Fixed.FromInt(3)),
                StatModifier.Multiplier(StatType.Damage, Fixed.FromRatio(1, 7)),
                StatModifier.Multiplier(StatType.Damage, Fixed.FromRatio(1, 3)),
            };
            return StatCalculator.Compute(StatType.Damage, Fixed.FromInt(7), mods).Raw == 999_999;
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
