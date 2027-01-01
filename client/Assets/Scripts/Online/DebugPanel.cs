#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Linq;
using System.Text;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using UnityEngine;

namespace ErlikBorcu.Client.Online
{
    /// <summary>
    /// Geliştirici paneli (yalnızca editör ve Development build; release'te derlenmez): ortam, hesap aç, sync, sefer başlat/topla,
    /// boss oyna, önbelleği temizle, son yanıt. Asıl ekranlar F3-02'de. Panel karar vermez: sunucunun döndüğünü gösterir.
    /// Kalan süreler sunucu saatinden (<see cref="ServerClock"/>); cihaz saati kullanılmaz.
    /// </summary>
    public sealed class DebugPanel : MonoBehaviour
    {
        /// <summary>Panelin başlattığı sıradan seferin süresi (dakika; sunucu 30–1440 kabul eder).</summary>
        public const int ExpeditionMinutes = 120;

        private const int MaxBody = 6000;

        private bool _open;
        private string _heir = "Er";
        private Vector2 _scroll;

        private void OnGUI()
        {
            var session = OnlineSession.Instance;
            if (session == null)
            {
                return;
            }

            var scale = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            var width = Screen.width / scale;
            var height = Screen.height / scale;
            if (GUI.Button(new Rect(width - 96, 8, 88, 28), _open ? "Ağ ✕" : "Ağ"))
            {
                _open = !_open;
            }

            if (!_open)
            {
                return;
            }

            GUILayout.BeginArea(new Rect(8, 40, Mathf.Min(560, width - 16), height - 48), GUI.skin.box);
            _scroll = GUILayout.BeginScrollView(_scroll);
            Draw(session);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void Draw(OnlineSession session)
        {
            GUILayout.BeginHorizontal();
            foreach (var environment in ServerEnvironments.Available())
            {
                var selected = session.Environment != null && session.Environment.Name == environment.Name;
                if (GUILayout.Toggle(selected, environment.Name, GUI.skin.button) && !selected && !session.Busy)
                {
                    session.Select(environment);
                }
            }

            GUILayout.EndHorizontal();
            var client = session.Client;
            if (client == null)
            {
                GUILayout.Label("Çevrimiçi ortam yok (staging adresi olmadan derlendi).");
                return;
            }

            GUILayout.Label(session.Environment.BaseUrl);
            GUILayout.Label(Status(client));
            if (!string.IsNullOrEmpty(client.LastNotice))
            {
                GUILayout.Label("İleti: " + client.LastNotice);
            }

            GUI.enabled = !session.Busy;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Mirasçı", GUILayout.Width(64));
            _heir = GUILayout.TextField(_heir, 24);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(client.Auth.HasAccount ? "Yeni hesap (eskisini unut)" : "Hesap aç"))
            {
                var replace = client.Auth.HasAccount;
                session.Run(c => c.CreateGuestAsync(_heir, replace, session.Lifetime));
            }

            if (GUILayout.Button("Sync"))
            {
                session.Run(c => c.SyncAsync(c.State == null ? _heir : null, session.Lifetime));
            }

            GUILayout.EndHorizontal();

            GUI.enabled = !session.Busy && client.CanAct;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Sefer başlat (" + ExpeditionMinutes + " dk)"))
            {
                session.Run(c => c.StartOrdinaryAsync(0, GameClient.IdleTeam(c.State), FirstLayer(session), ExpeditionMinutes, session.Lifetime));
            }

            if (GUILayout.Button("Topla"))
            {
                session.Run(c =>
                {
                    var queue = c.State.Queues.FirstOrDefault(q => q.Expedition != null && q.Expedition.Finished);
                    if (queue == null && c.State.Deep != null && c.State.Deep.Finished)
                    {
                        return c.CollectDeepAsync(session.Lifetime);
                    }

                    return c.CollectOrdinaryAsync(queue?.Index ?? 0, session.Lifetime);
                });
            }

            if (GUILayout.Button("Boss oyna"))
            {
                session.Run(async c =>
                {
                    var layer = c.State.Floors.FirstOrDefault(f => f.BossGateOpen && !f.BossDefeated)?.Layer ?? FirstLayer(session);
                    await c.PlayBossAsync(session.Pack, GameClient.IdleTeam(c.State), layer, session.Lifetime);
                });
            }

            GUILayout.EndHorizontal();

            GUI.enabled = !session.Busy;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Önbelleği temizle"))
            {
                client.ClearCache();
            }

            GUI.enabled = !session.Busy && client.Pending != null;
            if (GUILayout.Button("Tekrar dene (aynı istek)"))
            {
                session.Run(c => c.RetryPendingAsync(session.Lifetime));
            }

            GUILayout.EndHorizontal();
            GUI.enabled = true;

            if (client.State != null)
            {
                GUILayout.Label(Summary(client));
            }

            var call = client.LastCall;
            if (call != null)
            {
                GUILayout.Label("Son çağrı: " + call.Path + " → " + call.Outcome + " (" + call.Status + ")" +
                                (call.Attempts > 1 ? ", " + call.Attempts + " gönderim" : "") +
                                (call.RequestId != Guid.Empty ? ", istek " + call.RequestId.ToString("N").Substring(0, 8) : ""));
                if (!string.IsNullOrEmpty(call.Message))
                {
                    GUILayout.Label(call.Message);
                }

                var body = call.Body ?? "";
                GUILayout.TextArea(body.Length > MaxBody ? body.Substring(0, MaxBody) + "…" : body);
            }
        }

        private static string FirstLayer(OnlineSession session) =>
            session.Pack.Layers.OrderBy(l => l.Order).First().Id.Value;

        private static string Status(GameClient client)
        {
            var text = new StringBuilder();
            text.Append(client.Auth.HasAccount ? "Hesap " + client.Auth.AccountId.Value.ToString("N").Substring(0, 8) : "Hesap yok");
            if (!client.Auth.SecretsPersistent)
            {
                text.Append(" (kalıcı güvenli depo yok)");
            }

            text.Append(" · sürüm ").Append(client.State?.StateVersion.ToString() ?? "—");
            text.Append(client.Offline ? " · ÇEVRİMDIŞI" : "").Append(client.FromCache ? " · önbellekten" : "");
            text.Append(client.CanAct ? " · eylemler açık" : " · eylemler kapalı");
            if (client.Clock.Known)
            {
                text.Append(" · sunucu saati ").Append(client.Clock.Now.ToString("yyyy-MM-dd HH:mm:ss 'UTC'"));
            }

            return text.ToString();
        }

        private static string Summary(GameClient client)
        {
            var state = client.State;
            var text = new StringBuilder();
            text.Append("Kuşak ").Append(state.Generation?.Number).Append(" · kor ").Append(state.Generation?.Embers)
                .Append(" · Karga: ").Append(state.CrowAddress).Append(" · ayna: ").Append(state.MirrorFace).AppendLine();
            text.Append("Kadro: ").AppendLine(string.Join(", ", (state.Heroes ?? new System.Collections.Generic.List<HeroView>())
                .Select(h => h.Name + " (" + h.Status + ")")));
            foreach (var queue in state.Queues ?? new System.Collections.Generic.List<QueueView>())
            {
                var e = queue.Expedition;
                text.Append("Kuyruk ").Append(queue.Index).Append(": ")
                    .AppendLine(e == null ? "boş" : e.Layer + " " + e.MinutesElapsed + "/" + e.DurationMinutes + " dk" + (e.Finished ? " · bitti" : ""));
            }

            if (state.Deep != null)
            {
                var left = client.Clock.Remaining(state.Deep.EndsAt);
                text.Append("Derin: ").Append(state.Deep.Layer).Append(state.Deep.Finished ? " · bitti" : " · kalan " + Format(left)).AppendLine();
            }

            foreach (var floor in state.Floors ?? new System.Collections.Generic.List<FloorView>())
            {
                text.Append(floor.Layer).Append(": %").Append(floor.Depth / 100).Append(floor.BossGateOpen ? " · boss kapısı açık" : "")
                    .AppendLine(floor.BossDefeated ? " · boss yenildi" : "");
            }

            if (state.BossSession != null)
            {
                text.Append("Boss oturumu: ").Append(state.BossSession.BossName).Append(" · kalan ")
                    .AppendLine(Format(client.Clock.Remaining(state.BossSession.ExpiresAt)));
            }

            if (state.BossResult != null)
            {
                text.Append("Boss sonucu: ").Append(state.BossResult.Status)
                    .AppendLine(state.BossResult.Error != null ? " (" + state.BossResult.Error + ", adım " + state.BossResult.ErrorIndex + ")" : "");
            }

            text.Append("Envanter: ").Append(state.Inventory?.Count ?? 0).Append(" eşya");
            return text.ToString();
        }

        private static string Format(TimeSpan? left) =>
            left == null ? "?" : ((int)left.Value.TotalHours).ToString("00") + ":" + left.Value.Minutes.ToString("00") + ":" + left.Value.Seconds.ToString("00");
    }
}
#endif
