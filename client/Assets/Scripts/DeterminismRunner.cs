using System;
using System.Diagnostics;
using System.IO;
using ErlikBorcu.Core.Determinism;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace ErlikBorcu.Client
{
    /// <summary>
    /// F1-11 determinizm setinin oyuncudaki giriş noktası.
    /// <para>Başsız (CI, IL2CPP masaüstü oyuncusu):
    /// <c>BlackAnvil -batchmode -nographics -determinism -determinismOut rapor.txt -determinismGolden golden.txt -logFile -</c>.
    /// Hash'i stdout'a ve günlüğe <c>DETERMINISM_HASH=…</c> olarak yazar, raporu altın dosya biçiminde kaydeder; altın dosya
    /// verilmişse karşılaştırır, ilk farklı senaryoyu yazar. Çıkış kodu: 0 aynı, 2 fark, 1 hata.</para>
    /// <para>Android: geliştirici düğmesi (<see cref="CoreSmokeTest"/>) <see cref="Run"/>'ı çağırır; hash ekrana ve logcat'e düşer.</para>
    /// </summary>
    public static class DeterminismRunner
    {
        public const string Flag = "-determinism";
        public const string LogPrefix = "DETERMINISM_HASH=";

        /// <summary>Seti koşar, sonucu günlüğe yazar ve tek satırlık özet döner.</summary>
        public static string Run(out DeterminismReport report)
        {
            var watch = Stopwatch.StartNew();
            report = DeterminismSuite.Run();
            watch.Stop();
            Debug.Log(LogPrefix + report.Hash);
            return $"Determinizm: {report.Scenarios.Count} senaryo, {watch.ElapsedMilliseconds} ms, hash {report.Hash}";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RunFromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, Flag) < 0)
            {
                return;
            }

            var exitCode = 1;
            try
            {
                var summary = Run(out var report);
                Console.WriteLine(LogPrefix + report.Hash);
                Console.WriteLine(summary);

                var outPath = Value(args, "-determinismOut");
                if (outPath != null)
                {
                    File.WriteAllText(outPath, report.ToGoldenText());
                }

                exitCode = 0;
                var goldenPath = Value(args, "-determinismGolden");
                if (goldenPath != null)
                {
                    var mismatch = report.CompareTo(File.ReadAllText(goldenPath));
                    var verdict = mismatch == null ? "DETERMINISM_RESULT=MATCH" : "DETERMINISM_RESULT=MISMATCH " + mismatch;
                    Console.WriteLine(verdict);
                    Debug.Log(verdict);
                    exitCode = mismatch == null ? 0 : 2;
                }
            }
            catch (Exception e)
            {
                Console.WriteLine("DETERMINISM_RESULT=ERROR " + e);
                Debug.LogException(e);
            }

            // Başlangıç geri çağrısının içinden Application.Quit IL2CPP oyuncusunu kapanışta çökertiyor (SIGSEGV);
            // çıkış ilk karede yapılır.
            new GameObject(nameof(DeterminismQuit)).AddComponent<DeterminismQuit>().ExitCode = exitCode;
        }

        private static string Value(string[] args, string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
