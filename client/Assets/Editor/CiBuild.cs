using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ErlikBorcu.Client.CiTools
{
    /// <summary>
    /// CI derleme giriş noktaları (game-ci/unity-builder buildMethod). Proje ayarlarını kalıcı olarak değiştirmez:
    /// arka uç seçimi yalnızca CI'daki çalışma kopyasında olur.
    /// </summary>
    public static class CiBuild
    {
        /// <summary>
        /// F1-11: Linux masaüstü oyuncusu, IL2CPP. Determinizm seti bu oyuncuda başsız koşulur
        /// (bkz. DeterminismRunner, .github/workflows/unity.yml).
        /// </summary>
        public static void LinuxIl2Cpp()
        {
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = Argument("-customBuildPath") ?? "build/StandaloneLinux64/BlackAnvil",
                target = BuildTarget.StandaloneLinux64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            };

            var summary = BuildPipeline.BuildPlayer(options).summary;
            Debug.Log($"CiBuild.LinuxIl2Cpp: {summary.result}, {summary.totalErrors} hata, {summary.outputPath}");
            if (summary.result != BuildResult.Succeeded)
            {
                EditorApplication.Exit(1);
            }
        }

        private static string Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
