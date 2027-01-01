using System;
using System.Collections.Generic;
using System.IO;
using ErlikBorcu.Core.Barks;
using ErlikBorcu.Core.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ErlikBorcu.Client.Net
{
    /// <summary>
    /// Crow'un replik geçmişi (F3-03), cihazda: her tetikleyicinin kaç kez tetiklendiği ve her satırın en son gösterilişi
    /// (kendi tetikleyicisinin kaçıncı tetiklenmesi, sunucu saatiyle an). Replik motoru (Core: <see cref="BarkEngine"/>) aynı
    /// geçmiş ve aynı bark_seed ile aynı satırı verir. Dosya oyun önbelleğinin yanındadır, aynı kurallarla: biçim, ortam ya da
    /// hesap tutmazsa silinir ve geçmiş boş başlar. Oyun durumu, seed ya da Karalık burada yoktur.
    /// </summary>
    public sealed class BarkCache
    {
        /// <summary>Dosya biçiminin sürümü. Biçim değişince artırılır; eski dosyalar okunmaz.</summary>
        public const int FormatVersion = 1;

        private readonly string _environment;

        public BarkCache(string directory, string environment)
        {
            if (string.IsNullOrEmpty(directory))
            {
                throw new ArgumentException("Önbellek klasörü boş.", nameof(directory));
            }

            _environment = string.IsNullOrEmpty(environment) ? throw new ArgumentException("Ortam adı boş.", nameof(environment)) : environment;
            FilePath = Path.Combine(directory, "erlik-barks-" + environment + ".json");
        }

        public string FilePath { get; }

        /// <summary>Son okumada dosya neden yok sayıldı (tanı); okunduysa ya da dosya yoksa null.</summary>
        public string LastDiscardReason { get; private set; }

        /// <summary>Bu hesabın geçmişi; yoksa, bozuksa ya da başka biçim/ortam/hesaba aitse boş geçmiş (ve dosya silinir).</summary>
        public BarkHistory Load(Guid accountId)
        {
            LastDiscardReason = null;
            if (!File.Exists(FilePath))
            {
                return BarkHistory.Empty;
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
                    return Discard("başka ortamın geçmişi");
                }

                if (file.Value<string>("account_id") != accountId.ToString())
                {
                    return Discard("başka hesabın geçmişi");
                }

                if (!(file["triggers"] is JObject triggers) || !(file["shown"] is JObject shown))
                {
                    return Discard("geçmiş alanları yok");
                }

                var counts = new List<KeyValuePair<string, long>>();
                foreach (var pair in triggers.Properties())
                {
                    counts.Add(new KeyValuePair<string, long>(pair.Name, (long)pair.Value));
                }

                var lines = new List<KeyValuePair<BarkId, BarkShown>>();
                foreach (var pair in shown.Properties())
                {
                    var at = (JObject)pair.Value;
                    lines.Add(new KeyValuePair<BarkId, BarkShown>(new BarkId(pair.Name),
                        new BarkShown((long)at["trigger_index"], (long)at["at"])));
                }

                return new BarkHistory(counts, lines);
            }
            catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException || e is FormatException ||
                                      e is InvalidCastException || e is ArgumentException || e is NullReferenceException)
            {
                return Discard("okunamadı: " + e.Message);
            }
        }

        /// <summary>Geçmişi yazar (önce geçici dosyaya, sonra yerine).</summary>
        public void Save(Guid accountId, BarkHistory history)
        {
            if (history == null)
            {
                throw new ArgumentNullException(nameof(history));
            }

            var triggers = new JObject();
            foreach (var pair in Sorted(history.Triggers.Keys))
            {
                triggers[pair] = history.Triggers[pair];
            }

            var ids = new List<BarkId>(history.Shown.Keys);
            ids.Sort();
            var shown = new JObject();
            foreach (var id in ids)
            {
                var at = history.Shown[id];
                shown[id.Value] = new JObject { ["trigger_index"] = at.TriggerIndex, ["at"] = at.AtSeconds };
            }

            var file = new JObject
            {
                ["format_version"] = FormatVersion,
                ["environment"] = _environment,
                ["account_id"] = accountId.ToString(),
                ["triggers"] = triggers,
                ["shown"] = shown,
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

        private static List<string> Sorted(IEnumerable<string> keys)
        {
            var list = new List<string>(keys);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        private BarkHistory Discard(string reason)
        {
            LastDiscardReason = reason;
            try
            {
                File.Delete(FilePath);
            }
            catch (IOException)
            {
                // Silinemese de okunmaz; sonraki kayıt üzerine yazar.
            }

            return BarkHistory.Empty;
        }
    }
}
