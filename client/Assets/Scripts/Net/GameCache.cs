using System;
using System.IO;
using ErlikBorcu.Client.Net.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ErlikBorcu.Client.Net
{
    /// <summary>Önbellekten okunan son durum.</summary>
    public sealed class CachedState
    {
        public CachedState(JToken json, SyncResponse state)
        {
            Json = json;
            State = state;
        }

        public JToken Json { get; }

        public SyncResponse State { get; }
    }

    /// <summary>
    /// Son oyun özeti ve state_version, cihazda (Unity'de Application.persistentDataPath). Uygulama açılınca önce bu gösterilir,
    /// sonra /sync yapılır; ağ yokken salt okunurdur. Dosya sürüm alanlıdır: biçim, ortam ya da hesap tutmazsa silinir ve yok
    /// sayılır. Kurulum sırrı ve jetonlar burada yoktur (yalnızca <see cref="ISecretStore"/>'da); durum da Karalık denetiminden
    /// geçmeden yazılmaz ve okunmaz.
    /// </summary>
    public sealed class GameCache
    {
        /// <summary>Dosya biçiminin sürümü. Biçim değişince artırılır; eski dosyalar okunmaz.</summary>
        public const int FormatVersion = 1;

        private readonly string _environment;

        public GameCache(string directory, string environment)
        {
            if (string.IsNullOrEmpty(directory))
            {
                throw new ArgumentException("Önbellek klasörü boş.", nameof(directory));
            }

            _environment = string.IsNullOrEmpty(environment) ? throw new ArgumentException("Ortam adı boş.", nameof(environment)) : environment;
            FilePath = Path.Combine(directory, "erlik-cache-" + environment + ".json");
        }

        public string FilePath { get; }

        /// <summary>Son okumada dosya neden yok sayıldı (tanı); okunduysa ya da dosya yoksa null.</summary>
        public string LastDiscardReason { get; private set; }

        public bool Exists => File.Exists(FilePath);

        /// <summary>Bu hesabın önbelleği; yoksa, bozuksa ya da başka biçim/ortam/hesaba aitse null (ve dosya silinir).</summary>
        public CachedState Load(Guid accountId)
        {
            LastDiscardReason = null;
            if (!File.Exists(FilePath))
            {
                return null;
            }

            try
            {
                if (!(ErlikJson.Parse(File.ReadAllText(FilePath)) is JObject file))
                {
                    return Discard("JSON nesnesi değil");
                }

                if (file.Value<int?>("format_version") != FormatVersion)
                {
                    return Discard("biçim sürümü " + (file["format_version"]?.ToString() ?? "yok") + ", beklenen " + FormatVersion);
                }

                if (file.Value<string>("environment") != _environment)
                {
                    return Discard("başka ortamın önbelleği");
                }

                if (file.Value<string>("account_id") != accountId.ToString())
                {
                    return Discard("başka hesabın önbelleği");
                }

                var json = file["state"];
                if (json == null || json.Type != JTokenType.Object || PrivacyGuard.Violations(json).Count > 0)
                {
                    return Discard("durum yok ya da geçersiz");
                }

                var state = ErlikJson.ToObject<SyncResponse>(json);
                if (state == null || state.StateVersion != file.Value<long?>("state_version"))
                {
                    return Discard("sürüm alanı durumla tutmuyor");
                }

                return new CachedState(json, state);
            }
            catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException || e is FormatException ||
                                      e is InvalidCastException || e is ArgumentException)
            {
                return Discard("okunamadı: " + e.Message);
            }
        }

        /// <summary>Başarılı bir /sync ya da eylem yanıtını yazar (önce geçici dosyaya, sonra yerine).</summary>
        public void Save(Guid accountId, JToken stateJson, long stateVersion)
        {
            if (stateJson == null || PrivacyGuard.Violations(stateJson).Count > 0)
            {
                throw new ArgumentException("Önbelleğe yalnızca denetlenmiş oyun özeti yazılır.", nameof(stateJson));
            }

            var file = new JObject
            {
                ["format_version"] = FormatVersion,
                ["environment"] = _environment,
                ["account_id"] = accountId.ToString(),
                ["state_version"] = stateVersion,
                ["state"] = stateJson.DeepClone(),
            };
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, file.ToString(Formatting.None));
            if (File.Exists(FilePath))
            {
                File.Delete(FilePath);
            }

            File.Move(temp, FilePath);
        }

        public void Clear()
        {
            if (File.Exists(FilePath))
            {
                File.Delete(FilePath);
            }
        }

        private CachedState Discard(string reason)
        {
            LastDiscardReason = reason;
            try
            {
                File.Delete(FilePath);
            }
            catch (IOException)
            {
                // Silinemese de okunmaz; sonraki başarılı sync üzerine yazar.
            }

            return null;
        }
    }
}
