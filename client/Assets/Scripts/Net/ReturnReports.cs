using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ErlikBorcu.Client.Net.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ErlikBorcu.Client.Net
{
    /// <summary>
    /// Bir seferin dönüş raporu (F3-05): toplama yanıtının <c>collected</c>'ı, seferin katı ve dönüşe karışan kahramanların
    /// adları (gömülen kahraman sonra kadrodan çıkar, rapor adını korur). Crow'un "sen yokken" satırı rapor ilk gösterildiğinde
    /// seçilir ve burada kalır: rapor yeniden açılınca aynı satır görünür. Karalık yoktur.
    /// </summary>
    public sealed class ReturnReport
    {
        /// <summary>Toplama isteğinin kimliği (aynı istek yeniden gelirse ikinci rapor olmaz).</summary>
        public Guid Id { get; set; }

        /// <summary>Toplama yanıtının state_version'ı.</summary>
        public long StateVersion { get; set; }

        /// <summary>Sunucu saatiyle dönüş anı.</summary>
        public DateTimeOffset ServerTime { get; set; }

        /// <summary>Seferin katı (toplamadan önceki durumdan); bilinmiyorsa null.</summary>
        public string Layer { get; set; }

        public CollectedView Collected { get; set; }

        /// <summary>Dönenler ve düşen: kimlik, ad, sınıf (dönüş anındaki kadrodan).</summary>
        public List<HeroView> Heroes { get; set; } = new List<HeroView>();

        /// <summary>Crow'un satırı seçildi mi (satır yoksa da seçilmiş sayılır: yeniden tetiklenmez).</summary>
        public bool CrowChosen { get; set; }

        public string Crow { get; set; }

        public bool CrowLow { get; set; }

        /// <summary>Oyuncu raporu kapattı mı. Kapatılmamış rapor bir sonraki açılışta yine gelir.</summary>
        public bool Seen { get; set; }

        [JsonIgnore]
        public bool Deep => Collected != null && Collected.Kind == Values.DeepKind;

        /// <summary>
        /// Toplama yanıtından dönüş raporu (sıradan ve derin; girişin öğretici seferi girişin kendi sahnesidir, rapor olmaz: null).
        /// Kat toplamadan önceki durumdan, adlar yanıttaki kadrodan gelir.
        /// </summary>
        public static ReturnReport From(SyncResponse before, SyncResponse after, Guid requestId)
        {
            var collected = after?.Collected;
            if (collected == null || (collected.Kind != Values.Ordinary && collected.Kind != Values.DeepKind))
            {
                return null;
            }

            var layer = collected.Kind == Values.DeepKind
                ? before?.Deep?.Layer
                : (before?.Queues ?? new List<QueueView>()).FirstOrDefault(q => q.Index == collected.QueueIndex)?.Expedition?.Layer;
            var involved = new HashSet<Guid>((collected.Returned ?? new List<HeroReturnView>()).Select(r => r.Hero));
            if (collected.Fallen is Guid fallen)
            {
                involved.Add(fallen);
            }

            return new ReturnReport
            {
                Id = requestId != Guid.Empty ? requestId : Guid.NewGuid(),
                StateVersion = after.StateVersion,
                ServerTime = after.ServerTime,
                Layer = layer,
                Collected = collected,
                Heroes = (after.Heroes ?? new List<HeroView>()).Where(h => involved.Contains(h.Id))
                    .Select(h => new HeroView { Id = h.Id, Name = h.Name, Class = h.Class, Status = h.Status, Trust = h.Trust, Story = h.Story })
                    .ToList(),
            };
        }
    }

    /// <summary>
    /// Dönüş raporları, cihazda (oyun önbelleğinin yanında, aynı kurallarla: biçim, ortam ya da hesap tutmazsa silinir). Rapor
    /// toplama yanıtı gelir gelmez yazılır; oyuncu kapatınca görüldü işaretlenir. Uygulama rapor gösterilmeden kapanırsa rapor
    /// görülmemiş kalır ve bir sonraki açılışta yine gelir. Son <see cref="Keep"/> rapor tutulur (Defter ve Kuşam'dan açılır).
    /// </summary>
    public sealed class ReportStore
    {
        /// <summary>Dosya biçiminin sürümü. Biçim değişince artırılır; eski dosyalar okunmaz.</summary>
        public const int FormatVersion = 1;

        /// <summary>Saklanan en çok rapor; eskileri düşer.</summary>
        public const int Keep = 10;

        private readonly string _environment;

        public ReportStore(string directory, string environment)
        {
            if (string.IsNullOrEmpty(directory))
            {
                throw new ArgumentException("Önbellek klasörü boş.", nameof(directory));
            }

            _environment = string.IsNullOrEmpty(environment) ? throw new ArgumentException("Ortam adı boş.", nameof(environment)) : environment;
            FilePath = Path.Combine(directory, "erlik-reports-" + environment + ".json");
        }

        public string FilePath { get; }

        /// <summary>Son okumada dosya neden yok sayıldı (tanı); okunduysa ya da dosya yoksa null.</summary>
        public string LastDiscardReason { get; private set; }

        /// <summary>Bu hesabın raporları (eskiden yeniye); yoksa, bozuksa ya da başka biçim/ortam/hesaba aitse boş (dosya silinir).</summary>
        public List<ReturnReport> Load(Guid accountId)
        {
            LastDiscardReason = null;
            if (!File.Exists(FilePath))
            {
                return new List<ReturnReport>();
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
                    return Discard("başka ortamın raporları");
                }

                if (file.Value<string>("account_id") != accountId.ToString())
                {
                    return Discard("başka hesabın raporları");
                }

                if (!(file["reports"] is JArray reports))
                {
                    return Discard("rapor listesi yok");
                }

                return reports.Select(r => ErlikJson.Deserialize<ReturnReport>(r.ToString(Formatting.None))).Where(r => r?.Collected != null).ToList();
            }
            catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException || e is FormatException ||
                                      e is InvalidCastException || e is ArgumentException || e is NullReferenceException)
            {
                return Discard("okunamadı: " + e.Message);
            }
        }

        /// <summary>Raporları yazar (önce geçici dosyaya, sonra yerine); yalnızca son <see cref="Keep"/> rapor.</summary>
        public void Save(Guid accountId, IEnumerable<ReturnReport> reports)
        {
            var list = (reports ?? throw new ArgumentNullException(nameof(reports))).ToList();
            var kept = list.Skip(Math.Max(0, list.Count - Keep)).Select(r => ErlikJson.Parse(ErlikJson.Serialize(r)));
            var file = new JObject
            {
                ["format_version"] = FormatVersion,
                ["environment"] = _environment,
                ["account_id"] = accountId.ToString(),
                ["reports"] = new JArray(kept),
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

        private List<ReturnReport> Discard(string reason)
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

            return new List<ReturnReport>();
        }
    }

    /// <summary>
    /// Hesabın dönüş raporları (bellekte, <see cref="ReportStore"/> verilmişse cihazda da). <see cref="GameClient"/> toplama
    /// yanıtında raporu ekler; ekran görülmemiş ilk raporu gösterir ve kapatılınca <see cref="MarkSeen"/> der.
    /// </summary>
    public sealed class ReturnReports
    {
        private readonly ReportStore _store;
        private readonly Func<Guid?> _account;
        private readonly object _gate = new object();
        private List<ReturnReport> _reports;
        private Guid? _of;

        public ReturnReports(ReportStore store, Func<Guid?> account)
        {
            _store = store;
            _account = account ?? (() => null);
        }

        /// <summary>Raporlar değişti (eklendi, görüldü, Crow satırı seçildi).</summary>
        public event Action Changed;

        /// <summary>Eskiden yeniye bütün raporlar (en çok <see cref="ReportStore.Keep"/>).</summary>
        public IReadOnlyList<ReturnReport> All
        {
            get
            {
                lock (_gate)
                {
                    return new List<ReturnReport>(Current());
                }
            }
        }

        /// <summary>Görülmemiş en eski rapor; yoksa null.</summary>
        public ReturnReport Unseen => All.FirstOrDefault(r => !r.Seen);

        public ReturnReport Find(Guid id) => All.FirstOrDefault(r => r.Id == id);

        /// <summary>Toplama yanıtından rapor (aynı istek kimliği ikinci kez eklenmez).</summary>
        public void Add(ReturnReport report)
        {
            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            lock (_gate)
            {
                var reports = Current();
                if (reports.Any(r => r.Id == report.Id))
                {
                    return;
                }

                reports.Add(report);
                while (reports.Count > ReportStore.Keep)
                {
                    reports.RemoveAt(0);
                }

                Save();
            }

            Changed?.Invoke();
        }

        public void MarkSeen(Guid id) => Update(id, r => r.Seen = true);

        /// <summary>Crow'un "sen yokken" satırı (yoksa null); bir kez seçilir.</summary>
        public void SetCrow(Guid id, string text, bool low) => Update(id, r =>
        {
            r.CrowChosen = true;
            r.Crow = text;
            r.CrowLow = low;
        });

        /// <summary>Hesap değişti (yeni misafir): raporlar bir sonraki okumada hesabın dosyasından gelir.</summary>
        public void Reset()
        {
            lock (_gate)
            {
                _reports = null;
                _of = null;
            }

            Changed?.Invoke();
        }

        private void Update(Guid id, Action<ReturnReport> change)
        {
            lock (_gate)
            {
                var report = Current().FirstOrDefault(r => r.Id == id);
                if (report == null)
                {
                    return;
                }

                change(report);
                Save();
            }

            Changed?.Invoke();
        }

        private List<ReturnReport> Current()
        {
            var account = _account();
            if (_reports == null || _of != account)
            {
                _of = account;
                _reports = _store != null && account != null ? _store.Load(account.Value) : new List<ReturnReport>();
            }

            return _reports;
        }

        private void Save()
        {
            var account = _account();
            if (_store == null || account == null)
            {
                return;
            }

            try
            {
                _store.Save(account.Value, _reports);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Yazılamazsa rapor bellekte kalır; bir sonraki değişiklik yeniden dener.
            }
        }
    }
}
