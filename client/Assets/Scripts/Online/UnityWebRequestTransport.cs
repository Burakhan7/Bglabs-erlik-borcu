using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using UnityEngine.Networking;

namespace ErlikBorcu.Client.Online
{
    /// <summary>
    /// <see cref="IHttpTransport"/>'un Unity uygulaması: UnityWebRequest, ana iş parçacığında. Yanıt hiç gelmezse (bağlantı, zaman
    /// aşımı) durum 0 döner; 4xx/5xx gövdesiyle birlikte döner.
    /// </summary>
    public sealed class UnityWebRequestTransport : IHttpTransport
    {
        /// <summary>Tek isteğin zaman aşımı (saniye).</summary>
        public const int TimeoutSeconds = 20;

        private readonly string _baseUrl;

        public UnityWebRequestTransport(string baseUrl)
        {
            _baseUrl = baseUrl.TrimEnd('/');
        }

        public Task<HttpResult> SendAsync(HttpCall call, CancellationToken cancellationToken)
        {
            var request = new UnityWebRequest(_baseUrl + call.Path, call.Method)
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = TimeoutSeconds,
            };
            if (call.Body != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(call.Body));
                request.SetRequestHeader("Content-Type", "application/json");
            }

            if (call.BearerToken != null)
            {
                request.SetRequestHeader("Authorization", "Bearer " + call.BearerToken);
            }

            var done = new TaskCompletionSource<HttpResult>();
            var registration = cancellationToken.Register(() =>
            {
                done.TrySetCanceled();
                request.Abort();
            });
            var operation = request.SendWebRequest();
            operation.completed += _ =>
            {
                registration.Dispose();
                done.TrySetResult(ToResult(request));
                request.Dispose();
            };
            return done.Task;
        }

        private static HttpResult ToResult(UnityWebRequest request)
        {
            if (request.result == UnityWebRequest.Result.ConnectionError || request.result == UnityWebRequest.Result.DataProcessingError ||
                request.responseCode == 0)
            {
                return HttpResult.NetworkFailure(request.error ?? "yanıt yok");
            }

            return new HttpResult((int)request.responseCode, request.downloadHandler?.text, request.GetResponseHeader("Date"));
        }
    }
}
