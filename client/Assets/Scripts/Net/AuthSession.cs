using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net.Contracts;

namespace ErlikBorcu.Client.Net
{
    /// <summary>
    /// Kimlik bilgilerinin güvenli deposu: Android Keystore, Windows DPAPI; düz dosya yalnızca editörde ve Development ortamında.
    /// Burada yalnızca hesap kimliği, kurulum sırrı ve yenileme jetonu durur; erişim jetonu bellekte kalır. Oyun önbelleği
    /// (<see cref="GameCache"/>) bunların hiçbirini içermez.
    /// </summary>
    public interface ISecretStore
    {
        /// <summary>Uygulama kapanınca da kalıyor mu (bellek deposunda false).</summary>
        bool IsPersistent { get; }

        string Get(string key);

        void Set(string key, string value);

        void Delete(string key);
    }

    /// <summary>Kalıcı güvenli depo olmayan platformda ve testte: oturum uygulama kapanınca biter.</summary>
    public sealed class MemorySecretStore : ISecretStore
    {
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>();

        public bool IsPersistent => false;

        public IReadOnlyDictionary<string, string> Values => _values;

        public string Get(string key) => _values.TryGetValue(key, out var value) ? value : null;

        public void Set(string key, string value) => _values[key] = value;

        public void Delete(string key) => _values.Remove(key);
    }

    public enum AuthFailure
    {
        None,

        /// <summary>Bu ortamda hesap yok; önce misafir hesap açılmalı.</summary>
        NoAccount,

        /// <summary>Sunucuya ulaşılamadı; oturum bozulmadı.</summary>
        Network,

        /// <summary>Yenileme jetonu reddedildi: oturum sıfırlandı (jetonlar silindi), istek tekrarlanmadı. Sonraki istek kurulum sırrıyla girer.</summary>
        SessionReset,

        /// <summary>Kurulum sırrıyla da girilemedi; hesap bu cihazda açılamıyor. Sır silinmez, kullanıcıya söylenir.</summary>
        AccountLost,

        /// <summary>Sunucu hatası ya da hız sınırı; oturum bozulmadı.</summary>
        Server,
    }

    public sealed class TokenResult
    {
        private TokenResult(string token, AuthFailure failure, string message)
        {
            Token = token;
            Failure = failure;
            Message = message;
        }

        public bool Ok => Failure == AuthFailure.None;

        public string Token { get; }

        public AuthFailure Failure { get; }

        public string Message { get; }

        public static TokenResult Success(string token) => new TokenResult(token, AuthFailure.None, null);

        public static TokenResult Fail(AuthFailure failure, string message) => new TokenResult(null, failure, message);
    }

    /// <summary>
    /// Misafir hesap ve oturum (F2-01): 15 dakikalık erişim jetonu + dönen yenileme jetonu. Aynı anda yalnızca tek yenileme isteği
    /// uçar: sunucu aynı yenileme jetonunun ikinci kullanımını yeniden kullanım sayıp bütün aileyi iptal eder, bu yüzden aynı anda
    /// 401 alan istekler tek yenilemeyi bekler. Yenileme reddedilirse oturum sıfırlanır ve <see cref="SessionReset"/> ile kullanıcıya
    /// söylenir; hesap kaybolmaz, sonraki istek kurulum sırrıyla yeni oturum açar.
    /// </summary>
    public sealed class AuthSession
    {
        /// <summary>Erişim jetonu bu kadar süre kala (sunucu saatine göre) önceden yenilenir.</summary>
        public static readonly TimeSpan RenewBefore = TimeSpan.FromSeconds(30);

        private readonly IHttpTransport _http;
        private readonly ISecretStore _secrets;
        private readonly ServerClock _clock;
        private readonly object _gate = new object();
        private readonly string _accountKey;
        private readonly string _secretKey;
        private readonly string _refreshKey;
        private TaskCompletionSource<TokenResult> _renewal;
        private string _accessToken;
        private DateTimeOffset _accessExpiresAt;
        private int _renewals;

        public AuthSession(IHttpTransport http, ISecretStore secrets, string environment, ServerClock clock)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            if (string.IsNullOrEmpty(environment))
            {
                throw new ArgumentException("Ortam adı boş.", nameof(environment));
            }

            _accountKey = "erlik." + environment + ".account_id";
            _secretKey = "erlik." + environment + ".install_secret";
            _refreshKey = "erlik." + environment + ".refresh_token";
        }

        /// <summary>Oturum sıfırlandı (yenileme reddedildi); ileti kullanıcıya gösterilir.</summary>
        public event Action<string> SessionReset;

        /// <summary>Kurulum sırrıyla girilemedi.</summary>
        public event Action<string> AccountLost;

        public Guid? AccountId => Guid.TryParse(_secrets.Get(_accountKey), out var id) ? id : (Guid?)null;

        public bool HasAccount => AccountId.HasValue && !string.IsNullOrEmpty(_secrets.Get(_secretKey));

        public bool HasAccessToken => _accessToken != null;

        /// <summary>Başlatılan yenileme ya da giriş isteği sayısı (tanı ve test: aynı anda tek yenileme).</summary>
        public int RenewalsStarted => Volatile.Read(ref _renewals);

        public bool SecretsPersistent => _secrets.IsPersistent;

        /// <summary>Kurulum sırrı: 32 rastgele bayt, base64url (sunucunun beklediği biçim).</summary>
        public static string NewInstallSecret()
        {
            var bytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }

            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        /// <summary>
        /// Yeni misafir hesap açar. Bu ortamda hesap varsa yalnızca <paramref name="replace"/> ile: eski hesabın kurulum sırrı silinir
        /// ve o hesap bu cihazdan bir daha açılamaz.
        /// </summary>
        public async Task<(HttpResult Http, TokenResult Result)> RegisterGuestAsync(bool replace, CancellationToken cancellationToken)
        {
            if (HasAccount && !replace)
            {
                return (null, TokenResult.Fail(AuthFailure.Server, "Bu ortamda zaten bir hesap var."));
            }

            var secret = NewInstallSecret();
            var http = await Post("/auth/guest", new GuestRequest { InstallSecret = secret }, cancellationToken);
            if (http.Status != 201)
            {
                return (http, TokenResult.Fail(http.Reached ? AuthFailure.Server : AuthFailure.Network, "Misafir hesap açılamadı (" + Describe(http) + ")."));
            }

            var tokens = ErlikJson.Deserialize<TokenResponse>(http.Body);
            lock (_gate)
            {
                _secrets.Set(_accountKey, tokens.AccountId.ToString());
                _secrets.Set(_secretKey, secret);
                ApplyLocked(tokens);
            }

            return (http, TokenResult.Success(tokens.AccessToken));
        }

        /// <summary>Bu ortamdaki hesabı cihazdan siler (geliştirici paneli). Sunucudaki hesap kalır ama buradan açılamaz.</summary>
        public void ForgetAccount()
        {
            lock (_gate)
            {
                _secrets.Delete(_accountKey);
                _secrets.Delete(_secretKey);
                _secrets.Delete(_refreshKey);
                _accessToken = null;
            }
        }

        /// <summary>Geçerli erişim jetonu; yoksa ya da süresi (sunucu saatine göre) dolmak üzereyse tek yenilemeyi bekler.</summary>
        public Task<TokenResult> EnsureTokenAsync(CancellationToken cancellationToken)
        {
            string token;
            lock (_gate)
            {
                token = _accessToken;
                if (token != null && (!_clock.Known || _accessExpiresAt - _clock.Now > RenewBefore))
                {
                    return Task.FromResult(TokenResult.Success(token));
                }
            }

            return RenewAsync(token, cancellationToken);
        }

        /// <summary>
        /// <paramref name="staleToken"/> reddedildi (401) ya da süresi doluyor: tek yenileme. O arada başka bir istek jetonu çoktan
        /// yenilediyse yenisi döner, ikinci yenileme gitmez. Aynı anda gelen çağrılar aynı sonucu bekler.
        /// </summary>
        public Task<TokenResult> RenewAsync(string staleToken, CancellationToken cancellationToken)
        {
            TaskCompletionSource<TokenResult> mine;
            lock (_gate)
            {
                if (_accessToken != null && _accessToken != staleToken)
                {
                    return Task.FromResult(TokenResult.Success(_accessToken));
                }

                if (_renewal != null)
                {
                    return _renewal.Task;
                }

                if (!HasAccount)
                {
                    return Task.FromResult(TokenResult.Fail(AuthFailure.NoAccount, "Bu ortamda hesap yok."));
                }

                mine = _renewal = new TaskCompletionSource<TokenResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                _renewals++;
            }

            // Yenileme tek bir çağıranın iptaline bağlı değildir: onu bekleyen başka istekler de vardır.
            _ = CompleteRenewalAsync(mine);
            return mine.Task;
        }

        private async Task CompleteRenewalAsync(TaskCompletionSource<TokenResult> mine)
        {
            TokenResult result;
            try
            {
                result = await RenewCoreAsync();
            }
            catch (Exception e)
            {
                result = TokenResult.Fail(AuthFailure.Network, "Oturum yenilenemedi: " + e.Message);
            }

            lock (_gate)
            {
                _renewal = null;
            }

            // Kullanıcıya önce söylenir, sonra bekleyen istekler sonucu alır.
            if (result.Failure == AuthFailure.SessionReset)
            {
                SessionReset?.Invoke(result.Message);
            }
            else if (result.Failure == AuthFailure.AccountLost)
            {
                AccountLost?.Invoke(result.Message);
            }

            mine.SetResult(result);
        }

        private async Task<TokenResult> RenewCoreAsync()
        {
            var refresh = _secrets.Get(_refreshKey);
            if (!string.IsNullOrEmpty(refresh))
            {
                var refreshed = await Post("/auth/refresh", new RefreshRequest { RefreshToken = refresh }, CancellationToken.None);
                if (refreshed.Status == 200)
                {
                    return Apply(refreshed);
                }

                if (!refreshed.Reached)
                {
                    return TokenResult.Fail(AuthFailure.Network, "Sunucuya ulaşılamadı; oturum korunuyor.");
                }

                if (refreshed.Status == 401 || refreshed.Status == 400)
                {
                    // Reddedilen yenileme jetonu bir daha denenmez (süresi dolmuş ya da aile iptal edilmiş). İstek tekrarlanmaz.
                    lock (_gate)
                    {
                        _accessToken = null;
                        _secrets.Delete(_refreshKey);
                    }

                    return TokenResult.Fail(AuthFailure.SessionReset,
                        "Oturumun süresi doldu ya da başka bir yerden kapatıldı; oturum sıfırlandı. Son işlem gönderilmedi, yeniden dene.");
                }

                return TokenResult.Fail(AuthFailure.Server, "Oturum yenilenemedi (" + Describe(refreshed) + ").");
            }

            var login = await Post("/auth/login", new LoginRequest { AccountId = _secrets.Get(_accountKey), InstallSecret = _secrets.Get(_secretKey) },
                CancellationToken.None);
            if (login.Status == 200)
            {
                return Apply(login);
            }

            if (!login.Reached)
            {
                return TokenResult.Fail(AuthFailure.Network, "Sunucuya ulaşılamadı.");
            }

            return login.Status == 401
                ? TokenResult.Fail(AuthFailure.AccountLost, "Bu cihazdaki hesapla girilemedi (invalid_credentials). Hesap bilgileri silinmedi.")
                : TokenResult.Fail(AuthFailure.Server, "Giriş yapılamadı (" + Describe(login) + ").");
        }

        private TokenResult Apply(HttpResult http)
        {
            var tokens = ErlikJson.Deserialize<TokenResponse>(http.Body);
            lock (_gate)
            {
                if (AccountId != tokens.AccountId)
                {
                    return TokenResult.Fail(AuthFailure.Server, "Sunucu başka bir hesabın jetonunu verdi.");
                }

                ApplyLocked(tokens);
                return TokenResult.Success(tokens.AccessToken);
            }
        }

        private void ApplyLocked(TokenResponse tokens)
        {
            // Dönen yenileme jetonu hemen saklanır: eskisi artık geçersizdir.
            _secrets.Set(_refreshKey, tokens.RefreshToken);
            _accessToken = tokens.AccessToken;
            _accessExpiresAt = tokens.AccessTokenExpiresAt;
        }

        private async Task<HttpResult> Post(string path, object body, CancellationToken cancellationToken)
        {
            HttpResult result;
            try
            {
                result = await _http.SendAsync(new HttpCall("POST", path, ErlikJson.Serialize(body), null), cancellationToken);
            }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                result = HttpResult.NetworkFailure(e.Message);
            }

            _clock.ObserveDateHeader(result.DateHeader);
            return result;
        }

        internal static string Describe(HttpResult http) => http.Reached ? http.Status + (http.Body.Length > 0 ? " " + Truncate(http.Body) : "") : "ağ: " + http.TransportError;

        private static string Truncate(string text) => text.Length > 120 ? text.Substring(0, 120) + "…" : text;
    }
}
