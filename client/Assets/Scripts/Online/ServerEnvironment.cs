using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ErlikBorcu.Client.Online
{
    /// <summary>Bir sunucu ortamı: adı (kimlik ve önbellek bu adla ayrılır) ve kök adresi.</summary>
    public sealed class ServerEnvironment
    {
        public ServerEnvironment(string name, string baseUrl)
        {
            Name = name;
            BaseUrl = baseUrl;
        }

        public string Name { get; }

        public string BaseUrl { get; }

        public bool IsDevelopment => Name == ServerEnvironments.DevelopmentName;

        public override string ToString() => Name + " (" + BaseUrl + ")";
    }

    /// <summary>
    /// Ortam başına sunucu adresi.
    /// <list type="bullet">
    /// <item>Development: yerel Docker (ops/docker-compose.yml, 127.0.0.1:8080). Yalnızca editörde ve Development build'de; düz
    /// HTTP de yalnızca orada açık (Player Settings › Allow downloads over HTTP: development builds).</item>
    /// <item>Staging: adres repoda yoktur. CI build'inde <c>ERLIK_STAGING_URL</c> ortam değişkeninden (ya da <c>-erlikStagingUrl</c>
    /// argümanından) build sırasında Resources/ErlikServer.json'a yazılır ve build bitince silinir (client/Assets/Editor/
    /// ServerConfigBuildStep.cs). Değişken yoksa build staging'siz çıkar. Editörde aynı ortam değişkeni okunur.</item>
    /// </list>
    /// Development build'de ve editörde varsayılan Development'tır; seçim geliştirici panelinden değişir ve hatırlanır.
    /// </summary>
    public static class ServerEnvironments
    {
        public const string DevelopmentName = "development";
        public const string StagingName = "staging";
        public const string DevelopmentUrl = "http://127.0.0.1:8080";

        /// <summary>Build sırasında yazılan yapılandırma (Resources/ErlikServer.json; repoya girmez).</summary>
        public const string ConfigResource = "ErlikServer";

        public const string StagingVariable = "ERLIK_STAGING_URL";

        private const string ChoiceKey = "erlik.environment";

        /// <summary>Editör ya da Development build mi (geliştirici paneli, yerel Docker ve düz HTTP yalnızca orada).</summary>
        public static bool IsDevelopmentBuild => Debug.isDebugBuild;

        public static ServerEnvironment Development => new ServerEnvironment(DevelopmentName, DevelopmentUrl);

        /// <summary>Staging; adres yapılandırılmadıysa null.</summary>
        public static ServerEnvironment Staging
        {
            get
            {
                var url = StagingUrl();
                return string.IsNullOrEmpty(url) ? null : new ServerEnvironment(StagingName, url);
            }
        }

        public static IReadOnlyList<ServerEnvironment> Available()
        {
            var list = new List<ServerEnvironment>();
            if (IsDevelopmentBuild)
            {
                list.Add(Development);
            }

            var staging = Staging;
            if (staging != null)
            {
                list.Add(staging);
            }

            return list;
        }

        /// <summary>Açılıştaki ortam: geliştirici panelinde seçilen (Development build), yoksa Development, release'te Staging (yoksa null).</summary>
        public static ServerEnvironment Default()
        {
            var available = Available();
            if (IsDevelopmentBuild)
            {
                var chosen = PlayerPrefs.GetString(ChoiceKey, DevelopmentName);
                foreach (var environment in available)
                {
                    if (environment.Name == chosen)
                    {
                        return environment;
                    }
                }
            }

            return available.Count > 0 ? available[0] : null;
        }

        public static void Remember(ServerEnvironment environment)
        {
            PlayerPrefs.SetString(ChoiceKey, environment.Name);
            PlayerPrefs.Save();
        }

        /// <summary>Yapılandırma metnindeki staging adresi; yoksa ya da https değilse null.</summary>
        public static string ParseStagingUrl(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            try
            {
                var url = JObject.Parse(json).Value<string>("staging_url");
                return IsAcceptableStagingUrl(url) ? url.TrimEnd('/') : null;
            }
            catch (Newtonsoft.Json.JsonException)
            {
                return null;
            }
        }

        /// <summary>Staging yalnızca https ile (release build'de düz HTTP kapalı).</summary>
        public static bool IsAcceptableStagingUrl(string url) =>
            !string.IsNullOrEmpty(url) && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

        private static string StagingUrl()
        {
#if UNITY_EDITOR
            var variable = Environment.GetEnvironmentVariable(StagingVariable);
            if (IsAcceptableStagingUrl(variable))
            {
                return variable.TrimEnd('/');
            }
#endif
            var asset = Resources.Load<TextAsset>(ConfigResource);
            return asset == null ? null : ParseStagingUrl(asset.text);
        }
    }
}
