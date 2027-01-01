using System;
using System.IO;
using ErlikBorcu.Client.Online;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ErlikBorcu.Client.CiTools
{
    /// <summary>
    /// Staging adresini build'e enjekte eder (F3-01). Adres repoya girmez: build başlarken <c>ERLIK_STAGING_URL</c> ortam
    /// değişkeninden ya da <c>-erlikStagingUrl</c> komut satırı argümanından (CI: secrets.ERLIK_STAGING_URL) okunur ve
    /// Assets/Resources/ErlikServer.json'a yazılır; build bitince silinir (dosya .gitignore'da). Adres yoksa ya da https değilse
    /// build staging'siz çıkar. Günlüğe adres yazılmaz, yalnızca var olup olmadığı.
    /// </summary>
    public sealed class ServerConfigBuildStep : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        public const string AssetPath = "Assets/Resources/" + ServerEnvironments.ConfigResource + ".json";

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            Remove();
            var url = StagingUrl();
            if (url == null)
            {
                Debug.Log("ServerConfigBuildStep: staging adresi yok; build staging'siz (yalnızca Development build'de yerel Docker).");
                return;
            }

            File.WriteAllText(AssetPath, new JObject { ["staging_url"] = url }.ToString());
            AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("ServerConfigBuildStep: staging adresi build'e eklendi.");
        }

        public void OnPostprocessBuild(BuildReport report) => Remove();

        /// <summary>Ortam değişkeni, yoksa komut satırı argümanı; https değilse yok sayılır.</summary>
        public static string StagingUrl()
        {
            var value = Environment.GetEnvironmentVariable(ServerEnvironments.StagingVariable);
            if (string.IsNullOrWhiteSpace(value))
            {
                var args = Environment.GetCommandLineArgs();
                var i = Array.IndexOf(args, "-erlikStagingUrl");
                value = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-", StringComparison.Ordinal) ? args[i + 1] : null;
            }

            value = value?.Trim();
            if (string.IsNullOrEmpty(value))
            {
                return null;
            }

            if (!ServerEnvironments.IsAcceptableStagingUrl(value))
            {
                Debug.LogWarning("ServerConfigBuildStep: staging adresi https değil; yok sayıldı.");
                return null;
            }

            return value.TrimEnd('/');
        }

        private static void Remove()
        {
            if (File.Exists(AssetPath) || File.Exists(AssetPath + ".meta"))
            {
                AssetDatabase.DeleteAsset(AssetPath);
                File.Delete(AssetPath);
                File.Delete(AssetPath + ".meta");
            }
        }
    }
}
