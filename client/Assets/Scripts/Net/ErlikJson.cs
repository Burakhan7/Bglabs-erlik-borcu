using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace ErlikBorcu.Client.Net
{
    /// <summary>
    /// Sunucuyla aynı JSON kuralları: snake_case alan adları, ISO-8601 zaman (DateTimeOffset olarak okunur). Bilinmeyen alan
    /// yanıtı bozmaz (sunucu önce yayına çıkabilir); sözleşme testi ise katı ayarla okur (<see cref="Strict"/>).
    /// </summary>
    public static class ErlikJson
    {
        public static readonly JsonSerializerSettings Settings = Create(MissingMemberHandling.Ignore);

        /// <summary>Sözleşme testleri için: sunucunun gönderip istemcinin tanımadığı her alan hata verir.</summary>
        public static readonly JsonSerializerSettings Strict = Create(MissingMemberHandling.Error);

        public static string Serialize(object value) => JsonConvert.SerializeObject(value, Settings);

        public static T Deserialize<T>(string json) => JsonConvert.DeserializeObject<T>(json, Settings);

        public static T ToObject<T>(JToken token) => token.ToObject<T>(JsonSerializer.Create(Settings));

        /// <summary>Metni JSON ağacına çevirir; zamanlar dokunulmadan metin kalır (önbellek yazılırken biçim değişmesin).</summary>
        public static JToken Parse(string json)
        {
            using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
            {
                var token = JToken.ReadFrom(reader);
                // Sonda fazladan içerik varsa geçersiz yanıt sayılır.
                if (reader.Read() && reader.TokenType != JsonToken.Comment)
                {
                    throw new JsonReaderException("JSON'dan sonra fazladan içerik var.");
                }

                return token;
            }
        }

        private static JsonSerializerSettings Create(MissingMemberHandling missing) => new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver { NamingStrategy = new SnakeCaseNamingStrategy() },
            DateParseHandling = DateParseHandling.DateTimeOffset,
            DateTimeZoneHandling = DateTimeZoneHandling.RoundtripKind,
            MissingMemberHandling = missing,
            NullValueHandling = NullValueHandling.Include,
            Formatting = Formatting.None,
        };
    }

    /// <summary>
    /// Kanon kuralı 12 (F2-07), istemci tarafı: yanıtta Karalık'a ait alan olmamalı. Sunucunun mimari ve çalışma zamanı testleriyle
    /// aynı ölçüt: alan adında <c>kara</c>, <c>black</c> ya da <c>dark</c> geçmez. Böyle bir yanıt gösterilmez ve önbelleğe yazılmaz.
    /// </summary>
    public static class PrivacyGuard
    {
        private static readonly Regex Forbidden = new Regex("kara|black|dark", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Yasak alanların yolları (ör. <c>$.generation.karalik</c>); boşsa yanıt temizdir.</summary>
        public static IReadOnlyList<string> Violations(JToken token)
        {
            var found = new List<string>();
            Walk(token, "$", found);
            return found;
        }

        private static void Walk(JToken token, string path, List<string> found)
        {
            if (token is JObject obj)
            {
                foreach (var property in obj.Properties())
                {
                    var child = path + "." + property.Name;
                    if (Forbidden.IsMatch(property.Name))
                    {
                        found.Add(child);
                    }

                    Walk(property.Value, child, found);
                }
            }
            else if (token is JArray array)
            {
                for (var i = 0; i < array.Count; i++)
                {
                    Walk(array[i], path + "[" + i + "]", found);
                }
            }
        }
    }
}
