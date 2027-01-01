using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Core.Content;
using UnityEngine;

namespace ErlikBorcu.Client.Online
{
    /// <summary>
    /// Sahneden bağımsız çevrimiçi oturum (F3-01): seçili ortamın <see cref="GameClient"/>'ı. Açılışta önce önbellekteki son durum
    /// (salt okunur), sonra /sync. Asıl ekranlar F3-02'de bunu kullanır; şimdilik yalnızca geliştirici paneli (Development build).
    /// Toplu modda (CI testleri, determinizm oyuncusu) kurulmaz.
    /// </summary>
    public sealed class OnlineSession : MonoBehaviour
    {
        private CancellationTokenSource _lifetime;
        private ContentPack _pack;

        public static OnlineSession Instance { get; private set; }

        /// <summary>Seçili ortam; release build'de staging yapılandırılmadıysa null (çevrimiçi yok).</summary>
        public ServerEnvironment Environment { get; private set; }

        public GameClient Client { get; private set; }

        /// <summary>Crow'un replik geçmişi (F3-03), seçili ortamın önbellek klasöründe.</summary>
        public BarkCache Barks { get; private set; }

        public bool Busy { get; private set; }

        /// <summary>İçerik paketi (boss savaşını yerelde kurmak için).</summary>
        public ContentPack Pack => _pack ?? (_pack = CoreSmokeTest.LoadContent());

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Application.isBatchMode || Instance != null)
            {
                return;
            }

            var host = new GameObject("ErlikOnline");
            DontDestroyOnLoad(host);
            host.AddComponent<OnlineSession>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            host.AddComponent<DebugPanel>();
#endif
        }

        private void Awake()
        {
            Instance = this;
            _lifetime = new CancellationTokenSource();
            Select(ServerEnvironments.Default());
        }

        private void OnDestroy()
        {
            _lifetime.Cancel();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Ortamı seçer: kimlik ve önbellek o ortamındır. Hesap varsa önce önbellek, sonra /sync.</summary>
        public void Select(ServerEnvironment environment)
        {
            Environment = environment;
            Client = null;
            Barks = null;
            if (environment == null)
            {
                Debug.LogWarning("Çevrimiçi ortam yok: bu build staging adresi olmadan derlendi.");
                return;
            }

            var clock = new ServerClock(new StopwatchClock());
            var transport = new UnityWebRequestTransport(environment.BaseUrl);
            var auth = new AuthSession(transport, SecretStores.For(environment), environment.Name, clock);
            var cache = new GameCache(Path.Combine(Application.persistentDataPath, "cache"), environment.Name);
            Barks = new BarkCache(Path.Combine(Application.persistentDataPath, "cache"), environment.Name);
            Client = new GameClient(new ApiClient(transport, auth, clock), cache, clock, new TaskDelay(),
                new ReportStore(Path.Combine(Application.persistentDataPath, "cache"), environment.Name));
            Client.Notice += message => Debug.Log("[Erlik] " + message);
            if (ServerEnvironments.IsDevelopmentBuild)
            {
                ServerEnvironments.Remember(environment);
            }

            if (Client.Auth.HasAccount)
            {
                Client.LoadCache();
                Run(c => c.SyncAsync(null, _lifetime.Token));
            }
        }

        /// <summary>Bir istemci işini başlatır; aynı anda tek iş (panel düğmeleri). Hata yutulmaz, uyarı olarak yazılır.</summary>
        public async void Run(Func<GameClient, Task> work)
        {
            var client = Client;
            if (client == null || Busy)
            {
                return;
            }

            Busy = true;
            try
            {
                await work(client);
            }
            catch (OperationCanceledException)
            {
                // Uygulama kapanıyor.
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Erlik] İstemci işi hata verdi: " + e);
            }
            finally
            {
                Busy = false;
            }
        }

        public CancellationToken Lifetime => _lifetime.Token;
    }
}
