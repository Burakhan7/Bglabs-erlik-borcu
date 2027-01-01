using System;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ErlikBorcu.Client.Net
{
    /// <summary>Bir çağrının sonucu; ayrıntısı <see cref="ApiResponse{T}"/>'da.</summary>
    public enum ApiOutcome
    {
        /// <summary>2xx; değer okundu.</summary>
        Ok,

        /// <summary>Sunucu isteği reddetti (400, 409, 422, 429…); durum değişmedi. Kod <see cref="ApiResponse{T}.ErrorCode"/>'da.</summary>
        Rejected,

        /// <summary>Eylemin sürümü eskiydi (409 stale_state_version): önce /sync yapıldı, eylem tekrarlanmadı.</summary>
        StaleStateSynced,

        /// <summary>Yanıt gelmedi (yeniden denemeler de tükendi). Eylem sunucuda işlenmiş olabilir; aynı istek kimliğiyle yeniden denenebilir.</summary>
        NetworkError,

        /// <summary>5xx.</summary>
        ServerError,

        /// <summary>Oturum yok ya da sıfırlandı (<see cref="AuthFailure"/>).</summary>
        AuthFailed,

        /// <summary>Yanıt sözleşmeye uymuyor ya da Karalık alanı taşıyor; gösterilmedi, önbelleğe yazılmadı.</summary>
        InvalidResponse,

        /// <summary>Çevrimdışı ya da önbellekten gösteriliyor: eylemler kapalı, istek gönderilmedi.</summary>
        ActionsDisabled,
    }

    public sealed class ApiResponse<T>
        where T : class
    {
        public string Path { get; set; }

        public ApiOutcome Outcome { get; set; }

        /// <summary>HTTP durum kodu; yanıt gelmediyse 0.</summary>
        public int Status { get; set; }

        public T Value { get; set; }

        /// <summary>Ham gövde (geliştirici panelinde gösterilir).</summary>
        public string Body { get; set; }

        /// <summary>Gövdenin JSON ağacı (önbellek bunu yazar); JSON değilse null.</summary>
        public JToken Json { get; set; }

        public ErrorResponse Error { get; set; }

        public AuthFailure AuthFailure { get; set; }

        /// <summary>Kullanıcıya gösterilecek kısa açıklama.</summary>
        public string Message { get; set; }

        /// <summary>Eylemin istek kimliği (eylem değilse boş).</summary>
        public Guid RequestId { get; set; }

        /// <summary>Kaç kez gönderildi (ağ hatasında aynı kimlikle yeniden).</summary>
        public int Attempts { get; set; }

        public bool Ok => Outcome == ApiOutcome.Ok;

        public string ErrorCode => Error?.Error;

        public ApiResponse<TOther> As<TOther>()
            where TOther : class => new ApiResponse<TOther>
        {
            Path = Path, Outcome = Outcome, Status = Status, Body = Body, Json = Json, Error = Error, AuthFailure = AuthFailure, Message = Message,
            RequestId = RequestId, Attempts = Attempts,
        };
    }

    /// <summary>GET /me.</summary>
    public sealed class MeResponse
    {
        public Guid AccountId { get; set; }
    }

    /// <summary>
    /// Tipli HTTP katmanı: gövdeyi yazar, jetonu ekler, yanıtı okur. 401'de bir kez yeniler ve isteği bir kez tekrarlar
    /// (<see cref="AuthSession.RenewAsync"/>: aynı anda tek yenileme). Her yanıt önce Karalık denetiminden geçer
    /// (<see cref="PrivacyGuard"/>). Ağ hatasında yeniden deneme ve 409'da sync kararı bir üst katmanda (<see cref="GameClient"/>).
    /// </summary>
    public sealed class ApiClient
    {
        private readonly IHttpTransport _http;
        private readonly AuthSession _auth;
        private readonly ServerClock _clock;

        public ApiClient(IHttpTransport http, AuthSession auth, ServerClock clock)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _auth = auth ?? throw new ArgumentNullException(nameof(auth));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        public AuthSession Auth => _auth;

        /// <summary>JWT'li POST. Gövde çağıran tarafından bir kez yazılır; yeniden denemeler aynı metni gönderir.</summary>
        public Task<ApiResponse<T>> PostAsync<T>(string path, string jsonBody, CancellationToken cancellationToken)
            where T : class => SendAsync<T>("POST", path, jsonBody, cancellationToken);

        public Task<ApiResponse<MeResponse>> MeAsync(CancellationToken cancellationToken) => SendAsync<MeResponse>("GET", "/me", null, cancellationToken);

        private async Task<ApiResponse<T>> SendAsync<T>(string method, string path, string jsonBody, CancellationToken cancellationToken)
            where T : class
        {
            var token = await _auth.EnsureTokenAsync(cancellationToken);
            if (!token.Ok)
            {
                return AuthFailed<T>(path, token);
            }

            var http = await SendOnceAsync(method, path, jsonBody, token.Token, cancellationToken);
            if (http.Status == 401)
            {
                // Bir kez yenile, bir kez tekrarla. Yenileme de reddedilirse oturum sıfırlanır; istek tekrarlanmaz.
                var renewed = await _auth.RenewAsync(token.Token, cancellationToken);
                if (!renewed.Ok)
                {
                    return AuthFailed<T>(path, renewed);
                }

                http = await SendOnceAsync(method, path, jsonBody, renewed.Token, cancellationToken);
                if (http.Status == 401)
                {
                    return new ApiResponse<T>
                    {
                        Path = path, Outcome = ApiOutcome.AuthFailed, Status = 401, Body = http.Body, AuthFailure = AuthFailure.SessionReset,
                        Message = "Sunucu yeni jetonu da kabul etmedi.",
                    };
                }
            }

            return Interpret<T>(path, http);
        }

        private async Task<HttpResult> SendOnceAsync(string method, string path, string jsonBody, string token, CancellationToken cancellationToken)
        {
            HttpResult http;
            try
            {
                http = await _http.SendAsync(new HttpCall(method, path, jsonBody, token), cancellationToken);
            }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                http = HttpResult.NetworkFailure(e.Message);
            }

            _clock.ObserveDateHeader(http.DateHeader);
            return http;
        }

        /// <summary>Gelen yanıtın sınıflandırılması; testler ve önbellek okuma da kullanır.</summary>
        public static ApiResponse<T> Interpret<T>(string path, HttpResult http)
            where T : class
        {
            var response = new ApiResponse<T> { Path = path, Status = http.Status, Body = http.Body };
            if (!http.Reached)
            {
                response.Outcome = ApiOutcome.NetworkError;
                response.Message = "Sunucuya ulaşılamadı: " + http.TransportError;
                return response;
            }

            if (http.Body.Length > 0)
            {
                try
                {
                    response.Json = ErlikJson.Parse(http.Body);
                }
                catch (JsonException)
                {
                    response.Json = null;
                }
            }

            if (response.Json != null)
            {
                var violations = PrivacyGuard.Violations(response.Json);
                if (violations.Count > 0)
                {
                    response.Outcome = ApiOutcome.InvalidResponse;
                    response.Message = "Yanıtta gösterilmemesi gereken alan var: " + string.Join(", ", violations);
                    response.Json = null;
                    return response;
                }
            }

            if (http.Status >= 200 && http.Status < 300)
            {
                if (response.Json == null)
                {
                    response.Outcome = ApiOutcome.InvalidResponse;
                    response.Message = "Yanıt JSON değil.";
                    return response;
                }

                try
                {
                    response.Value = ErlikJson.ToObject<T>(response.Json);
                    response.Outcome = ApiOutcome.Ok;
                }
                catch (JsonException e)
                {
                    response.Outcome = ApiOutcome.InvalidResponse;
                    response.Message = "Yanıt sözleşmeye uymuyor: " + e.Message;
                }

                return response;
            }

            if (response.Json is JObject)
            {
                try
                {
                    response.Error = ErlikJson.ToObject<ErrorResponse>(response.Json);
                }
                catch (JsonException)
                {
                    response.Error = null;
                }
            }

            response.Outcome = http.Status >= 500 ? ApiOutcome.ServerError : ApiOutcome.Rejected;
            response.Message = http.Status == 429
                ? "Çok sık istek; biraz bekleyip yeniden dene."
                : "Sunucu reddetti: " + http.Status + (response.ErrorCode != null ? " " + response.ErrorCode : "");
            return response;
        }

        private static ApiResponse<T> AuthFailed<T>(string path, TokenResult token)
            where T : class => new ApiResponse<T>
        {
            Path = path,
            Outcome = token.Failure == AuthFailure.Network ? ApiOutcome.NetworkError : ApiOutcome.AuthFailed,
            AuthFailure = token.Failure,
            Message = token.Message,
        };
    }
}
