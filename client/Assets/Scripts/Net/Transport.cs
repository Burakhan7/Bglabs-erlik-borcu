using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace ErlikBorcu.Client.Net
{
    /// <summary>Tek bir HTTP isteği: yol (sunucu köküne göre), JSON gövde, taşıyıcı jeton (varsa).</summary>
    public sealed class HttpCall
    {
        public HttpCall(string method, string path, string body, string bearerToken)
        {
            Method = method;
            Path = path;
            Body = body;
            BearerToken = bearerToken;
        }

        public string Method { get; }

        public string Path { get; }

        public string Body { get; }

        public string BearerToken { get; }
    }

    /// <summary>
    /// HTTP yanıtı. <see cref="Status"/> 0: yanıt hiç gelmedi (bağlantı, zaman aşımı, DNS); sunucunun isteği işleyip işlemediği
    /// bilinmez, bu yüzden eylem aynı istek kimliğiyle yeniden gönderilir.
    /// </summary>
    public sealed class HttpResult
    {
        public HttpResult(int status, string body, string dateHeader, string transportError = null)
        {
            Status = status;
            Body = body ?? "";
            DateHeader = dateHeader;
            TransportError = transportError;
        }

        public int Status { get; }

        public string Body { get; }

        /// <summary>Yanıt başlığındaki Date (RFC 1123), sunucunun saati.</summary>
        public string DateHeader { get; }

        public string TransportError { get; }

        public bool Reached => Status != 0;

        public static HttpResult NetworkFailure(string error) => new HttpResult(0, "", null, error);
    }

    /// <summary>Sunucuyla tek konuşma yolu. Unity'de UnityWebRequest (UnityWebRequestTransport), testte sahte katman.</summary>
    public interface IHttpTransport
    {
        Task<HttpResult> SendAsync(HttpCall call, CancellationToken cancellationToken);
    }

    /// <summary>Bekleme (yeniden deneme aralığı); testte anında döner.</summary>
    public interface IDelay
    {
        Task Wait(TimeSpan duration, CancellationToken cancellationToken);
    }

    public sealed class TaskDelay : IDelay
    {
        public Task Wait(TimeSpan duration, CancellationToken cancellationToken) => Task.Delay(duration, cancellationToken);
    }

    /// <summary>Tekdüze (monotonic) geçen süre. Cihazın duvar saati değildir; kullanıcı saati değiştirse de ileri akar.</summary>
    public interface IMonotonicClock
    {
        TimeSpan Elapsed { get; }
    }

    public sealed class StopwatchClock : IMonotonicClock
    {
        private readonly Stopwatch _watch = Stopwatch.StartNew();

        public TimeSpan Elapsed => _watch.Elapsed;
    }

    /// <summary>
    /// Sunucu saati. İstemci cihaz saatini hiçbir hesapta kullanmaz: şimdiki an, sunucunun son bildirdiği an artı o yanıttan beri
    /// geçen tekdüze süredir. Kalan süreler <c>bitiş − Now</c>'dır (sunucunun döndüğü bitiş zamanıyla).
    /// Kaynak: oyun özetindeki <c>server_time</c> (bitiş zamanlarıyla aynı saat, milisaniye hassas); özeti olmayan yanıtlarda
    /// (hata, kimlik) başlıktaki Date (saniye hassas).
    /// </summary>
    public sealed class ServerClock
    {
        private readonly IMonotonicClock _monotonic;
        private DateTimeOffset _at;
        private TimeSpan _observedAt;

        public ServerClock(IMonotonicClock monotonic)
        {
            _monotonic = monotonic ?? throw new ArgumentNullException(nameof(monotonic));
        }

        /// <summary>Sunucudan en az bir zaman alındı mı; alınmadıysa istemci kalan süre göstermez, jeton süresini 401'den öğrenir.</summary>
        public bool Known { get; private set; }

        public DateTimeOffset Now => Known ? _at + (_monotonic.Elapsed - _observedAt) : throw new InvalidOperationException("Sunucu saati henüz bilinmiyor.");

        /// <summary>Bitişe kalan süre (geçmişse sıfır); sunucu saati bilinmiyorsa null.</summary>
        public TimeSpan? Remaining(DateTimeOffset endsAt)
        {
            if (!Known)
            {
                return null;
            }

            var left = endsAt - Now;
            return left < TimeSpan.Zero ? TimeSpan.Zero : left;
        }

        /// <summary>Oyun özetindeki sunucu saati.</summary>
        public void Observe(DateTimeOffset serverNow)
        {
            _at = serverNow;
            _observedAt = _monotonic.Elapsed;
            Known = true;
        }

        /// <summary>
        /// Yanıt başlığındaki Date. Yalnızca saat henüz bilinmiyorsa alınır: özet saati hem daha hassastır hem bitiş zamanlarıyla
        /// aynı kaynaktan gelir, ikisi karışırsa kalan süre sıçrardı.
        /// </summary>
        public void ObserveDateHeader(string dateHeader)
        {
            if (!Known && TryParseDate(dateHeader, out var date))
            {
                Observe(date);
            }
        }

        public static bool TryParseDate(string dateHeader, out DateTimeOffset date)
        {
            date = default;
            return !string.IsNullOrEmpty(dateHeader) &&
                   DateTimeOffset.TryParseExact(dateHeader, "r", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out date);
        }
    }
}
