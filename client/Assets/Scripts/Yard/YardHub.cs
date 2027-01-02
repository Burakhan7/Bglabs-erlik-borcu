using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Online;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Core.Content;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ErlikBorcu.Client.Yard
{
    /// <summary>
    /// Ancestral Yard hub'ı (F3-02): üst bar, otomatik savaş şeridi, Crow'un balonu, sekmeler ve açık yerin paneli. İki düzen:
    /// dikey (360×640: şerit üstte, panel altta, sekmeler en altta) ve yatay (640×360: avlu solda, panel sağda, sekmeler
    /// panelin üstünde). Ekran yönü değişince yalnızca yerleşim değişir; gezinme durumu (<see cref="Navigation"/>) aynı kalır.
    ///
    /// Durum yalnızca F3-01'in istemci katmanından okunur (<see cref="YardInput.From"/>) ve ekran modeline çevrilir
    /// (<see cref="YardModels.Build"/>); ekranda oyun kuralı yoktur. Eylemler <see cref="OnlineSession.Run"/> üstünden gider.
    /// Avludaki yerler sahnedeki <see cref="YardPlaceArt"/> bileşenleridir; görselleri sahnede atanır.
    ///
    /// Giriş (F3-04) avlunun üstünde bir katmandır (<see cref="IntroStage"/>): sunucu giriş sürüyor dedikçe avlu karanlıkta,
    /// metin kutusu üstte; avlunun eylemleri kapalı, yalnızca sahnenin düğmesi açık.
    ///
    /// Sefer ekranları (F3-05): Sefer sekmesinde başlatma formu, kuyruklarda Yol Tütsüsü, üst şeritte seferin ilerlemesi. Dönüş
    /// raporu görülmemişse panel onu gösterir (iki düzende de); Crow'un "sen yokken" satırı raporun başındadır, balon susar.
    ///
    /// Örs (F3-06): Örs sekmesi ve avludaki Black Anvil aynı paneli açar. Reroll'un sonucu sunucudan gelir, Crow'un tepkisi
    /// sunucunun verdiği tonun bandıyla seçilir; eritmede örs bir an parlar. Ölüm kararındaki Erit de aynı onay ve parlamadan geçer.
    ///
    /// Boss (F3-08): Kuyu'daki kapıdan takım seçilir, oturumu sunucu açar (boss_seed). İnişte ataya ilk varışta yüzleşme (PC'de sahne,
    /// mobilde özet) ya da Redescent karşılaması, sonra savaş: PC'de elle, mobilde otomatik izlenir (<see cref="Control"/>, platforma
    /// göre). Savaşı Core oynar; bitince girdi kaydı gönderilir, sonucu sunucu verir. Ret ödülsüzdür, yeniden denenir.
    /// </summary>
    /// <summary>Hub'ın istemci katmanına gönderdiği bir eylem (testlerin sahte sunucusu için, <see cref="YardHub.Intercept"/>).</summary>
    public sealed class YardAction
    {
        public YardActionKind Kind { get; set; }

        public StartCommand Start { get; set; }

        public int Queue { get; set; }

        public Guid Hero { get; set; }

        public bool Bury { get; set; }

        /// <summary>Örs eylemlerinin eşyası (F3-06).</summary>
        public Guid Item { get; set; }

        /// <summary>Sahte sunucunun örs yanıtı (eritme ya da reroll kabul edilince doldurulur), gerçek yanıttaki <c>anvil</c> gibi.</summary>
        public AnvilView Anvil { get; set; }

        /// <summary>Boss kapısında seçilen takım ve kat (F3-08).</summary>
        public List<Guid> BossTeam { get; set; }

        public string Layer { get; set; }

        /// <summary>Boss oturumu: başlatmada sahte sunucu doldurur (gerçek yanıttaki <c>boss_session</c>); gönderimde gönderilen oturum.</summary>
        public BossSessionView BossSession { get; set; }

        /// <summary>Gönderilen girdi kaydı (BossSubmit).</summary>
        public BossPlay BossPlay { get; set; }

        /// <summary>Sahte sunucunun kararı (gerçek yanıttaki <c>boss_result</c>).</summary>
        public BossResultView BossResult { get; set; }
    }

    public enum YardActionKind
    {
        Start = 0,
        Incense = 1,
        CollectOrdinary = 2,
        CollectDeep = 3,
        DeathDecision = 4,
        Melt = 5,
        Reroll = 6,
        Unequip = 7,
        BossStart = 8,
        BossSubmit = 9,
    }

    [DisallowMultipleComponent]
    public sealed class YardHub : MonoBehaviour, IYardActions
    {
        public enum Layout
        {
            Portrait,
            Landscape,
        }

        public static readonly Vector2 PortraitReference = new Vector2(360, 640);
        public static readonly Vector2 LandscapeReference = new Vector2(640, 360);

        /// <summary>Giriş katmanında sayfa geçişinin süresi (saniye).</summary>
        public const float IntroFadeSeconds = IntroStage.FadeSeconds;

        /// <summary>Saniyede bir yeniden model kurulur (kalan süre); görünen bir şey değişmediyse çizilmez.</summary>
        private const float TickSeconds = 1f;

        private const float LandscapeYardWidth = 300;

        /// <summary>Balonun yazı boyu; alçak tonda küçülür (yer tutucu görsel fark, F3-09).</summary>
        private const int CrowFontSize = 12;

        private const int CrowLowFontSize = 10;

        /// <summary>Örsün bir an parlaması (saniye).</summary>
        public const float GlowSeconds = 1.2f;

        /// <summary>Otomatik savaşta iki sıra arası (sabit; oyuncuya hızlandırma ya da atlama yok).</summary>
        public const float BossAutoSeconds = 0.6f;

        [Tooltip("Yedi yerin (YardPlaceArt) bulunduğu kutu.")]
        [SerializeField] private RectTransform yard;

        [Tooltip("Aynanın dört yüzünün (MirrorFaceArt) bulunduğu kutu; ayna açılınca yalnızca durumun kademesi görünür.")]
        [SerializeField] private RectTransform mirrorFaces;

        private readonly Dictionary<YardPlace, YardPlaceArt> _places = new Dictionary<YardPlace, YardPlaceArt>();
        private readonly Dictionary<MirrorFaceTier, MirrorFaceArt> _faces = new Dictionary<MirrorFaceTier, MirrorFaceArt>();
        private readonly Dictionary<YardTab, Button> _tabs = new Dictionary<YardTab, Button>();

        private Func<YardInput> _source;
        private Action<Func<GameClient, CancellationToken, Task>> _run;
        private Action<IntroCommand> _introRun;
        private YardContent _content;
        private CrowVoice _voice;

        private CanvasScaler _scaler;
        private RectTransform _top;
        private Text _floor;
        private Text _embers;
        private Text _ledger;
        private RectTransform _strip;
        private Text _stripText;
        private RectTransform _crow;
        private Text _crowText;
        private RectTransform _status;
        private Text _statusText;
        private RectTransform _tabBar;
        private RectTransform _panel;
        private Text _panelTitle;
        private Button _close;
        private RectTransform _panelBody;
        private ScrollRect _scroll;
        private YardPanel _panelView;
        private IntroStage _intro;

        private Layout? _forced;
        private bool _dirty = true;
        private float _nextTick;
        private string _drawn;
        private bool _built;
        private Guid? _glowId;
        private float _glowStart = float.NegativeInfinity;
        private Color? _anvilColor;
        private ContentPack _pack;
        private BossControl? _forcedControl;
        private float _nextAuto;

        /// <summary>Gezinme durumu: seçili sekme, açık yer, seçili kahraman, kapıda değiştirme. Düzen değişince korunur.</summary>
        public YardNavigation Navigation { get; } = new YardNavigation();

        /// <summary>Girişin okuma durumu (sahnedeki sayfa); adım sunucudadır.</summary>
        public IntroFlow IntroFlow { get; private set; }

        /// <summary>
        /// Boss savaşını kim oynar: platforma göre (Windows/Editor elle, Android/iOS otomatik), ekran yönüne göre değil. Testler
        /// <see cref="ForceBossControl"/> ile iki yolu da koşar.
        /// </summary>
        public BossControl Control => _forcedControl ?? PlatformControl;

#if UNITY_ANDROID || UNITY_IOS
        public static BossControl PlatformControl => BossControl.Auto;
#else
        public static BossControl PlatformControl => BossControl.Manual;
#endif

        /// <summary>Otomatik savaşın adım aralığı (test dikişi; oyuncunun değiştirebileceği bir hız yok).</summary>
        public float BossAutoDelay { get; set; } = BossAutoSeconds;

        /// <summary>Dönüş raporu görünüyor mu (F3-05).</summary>
        public bool IsReportVisible => Model?.Report != null && IsPanelVisible;

        /// <summary>
        /// Test dikişi: verilirse sefer eylemleri istemci katmanına değil buraya gider (PlayMode'un sahte sunucusu). Dönüş değeri
        /// eylemin kabul edilip edilmediğidir; başlatma kabul edilince form boşalır, gerçek istemcideki gibi.
        /// </summary>
        public Func<YardAction, bool> Intercept { get; set; }

        /// <summary>Panelde adıyla bir düğme (testler ve ekran görüntüsü); yoksa null.</summary>
        public Button PanelButton(string name)
        {
            if (_panelBody == null)
            {
                return null;
            }

            foreach (var button in _panelBody.GetComponentsInChildren<Button>(true))
            {
                if (button.name == name)
                {
                    return button;
                }
            }

            return null;
        }

        /// <summary>Panelde adıyla bir öğe (testler: defterin sütunlarının yerleşimi); yoksa null.</summary>
        public RectTransform PanelRect(string name)
        {
            if (_panelBody == null)
            {
                return null;
            }

            foreach (var rect in _panelBody.GetComponentsInChildren<RectTransform>(true))
            {
                if (rect.name == name)
                {
                    return rect;
                }
            }

            return null;
        }

        /// <summary>Paneldeki bütün yazılar (testler).</summary>
        public IEnumerable<string> PanelTexts()
        {
            if (_panelBody == null)
            {
                yield break;
            }

            foreach (var text in _panelBody.GetComponentsInChildren<Text>(true))
            {
                yield return text.text;
            }
        }

        public string StripText => _stripText != null ? _stripText.text : null;

        /// <summary>Örs şu an parlıyor mu (eritmeden sonra <see cref="GlowSeconds"/> boyunca).</summary>
        public bool IsAnvilGlowing => _glowId != null && Time.unscaledTime - _glowStart < GlowSeconds;

        /// <summary>Son eritmenin parlaması başladı mı (kimliği); hiç eritme yoksa null.</summary>
        public Guid? LastGlow => _glowId;

        /// <summary>Paneli kaydırır (ekran görüntüsü): 1 en üst, 0 en alt. Bir sonraki çizime kadar kalır.</summary>
        public void ScrollPanelTo(float verticalNormalized)
        {
            Canvas.ForceUpdateCanvases();
            _scroll.verticalNormalizedPosition = verticalNormalized;
        }

        public Layout CurrentLayout { get; private set; }

        /// <summary>Son çizilen model (testler ve ekran görüntüsü için).</summary>
        public YardModel Model { get; private set; }

        public string PanelTitle => _panelTitle != null ? _panelTitle.text : null;

        /// <summary>Üst çubuğun defter sayacı (testler).</summary>
        public string TopLedgerText => _ledger != null ? _ledger.text : null;

        public Button CloseButton => _close;

        public bool IsPanelVisible => _panel != null && _panel.gameObject.activeSelf;

        public bool IsYardVisible => yard != null && yard.gameObject.activeInHierarchy;

        /// <summary>Crow'un balonu görünüyor mu (satır yoksa görünmez).</summary>
        public bool IsCrowVisible => _crow != null && _crow.gameObject.activeSelf;

        public Text CrowText => _crowText;

        public Image CrowBalloon => _crow != null ? _crow.GetComponent<Image>() : null;

        public YardPlaceArt PlaceArt(YardPlace place) => _places[place];

        public Button TabButton(YardTab tab) => _tabs[tab];

        public MirrorFaceArt Face(MirrorFaceTier tier) => _faces[tier];

        /// <summary>Giriş katmanı görünüyor mu.</summary>
        public bool IsIntroVisible => _intro != null && _intro.Visible;

        public string IntroTitle => _intro?.Title.text;

        public string IntroText => _intro?.Body.text;

        /// <summary>Ekrana dokunma (sayfayı ilerletir).</summary>
        public Button IntroTapArea => _intro?.TapArea;

        /// <summary>Sahnenin düğmesi (son sayfada).</summary>
        public Button IntroAction => _intro?.Action;

        public RectTransform IntroRoot => _intro?.Root;

        public float IntroAlpha => _intro != null ? _intro.Alpha : 1;

        /// <summary>
        /// Veri kaynağını değiştirir (testler: sabit durum). <paramref name="run"/> null ise eylemler yok sayılır. Crow'un sesi
        /// <paramref name="voice"/> ile verilir; null ise gömülü içerikle, yalnızca bellekte geçmişle yeni bir ses kurulur.
        /// Girişin düğmeleri <paramref name="intro"/>'ya gider (testler: sahte sunucu); null ise <paramref name="run"/> üstünden
        /// istemcinin uçlarına.
        /// </summary>
        public void UseSource(Func<YardInput> source, Action<Func<GameClient, CancellationToken, Task>> run = null, CrowVoice voice = null,
            Action<IntroCommand> intro = null)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _run = run ?? (_ => { });
            _pack = LoadPack(null);
            _voice = voice ?? new CrowVoice(_pack);
            _introRun = intro ?? RunIntro;
            MarkDirty();
        }

        /// <summary>Boss denetimini zorlar (testler); null: platforma göre.</summary>
        public void ForceBossControl(BossControl? control)
        {
            _forcedControl = control;
            Navigation.Boss.Control = Control;
            MarkDirty();
        }

        /// <summary>Düzeni zorlar (testler); null: ekran oranına göre.</summary>
        public void ForceLayout(Layout? layout)
        {
            _forced = layout;
            ApplyLayout();
        }

        /// <summary>Modeli hemen yeniden kurar ve çizer.</summary>
        public void Refresh()
        {
            _dirty = true;
            Redraw();
        }

        private void Awake()
        {
            IntroFlow = new IntroFlow((trigger, input) => _voice != null ? _voice.Speak(trigger, input) : null);
            IntroFlow.Changed += MarkDirty;
            Navigation.Boss.Control = Control;
            Build();
            Navigation.Changed += MarkDirty;
        }

        private void OnDestroy()
        {
            Navigation.Changed -= MarkDirty;
            IntroFlow.Changed -= MarkDirty;
        }

        private void Start()
        {
            if (_source == null)
            {
                UseOnlineSession();
            }

            ApplyLayout();
            Refresh();
        }

        private void Update()
        {
            var wanted = WantedLayout();
            if (wanted != CurrentLayout)
            {
                ApplyLayout();
            }

            if (Time.unscaledTime >= _nextTick)
            {
                _nextTick = Time.unscaledTime + TickSeconds;
                _dirty = true;
            }

            BossTick();
            Redraw();
            _intro?.Tick(Time.unscaledDeltaTime);
            AnimateGlow();
        }

        /// <summary>
        /// Otomatik savaşta sabit aralıkla bir sıra (Core'un otomatik oyuncusu); savaş bitince kayıt bir kez gönderilir (elle savaşta da).
        /// Eylem kapısı kapalıyken (ağ, istek sürüyor) gönderim bekler.
        /// </summary>
        private void BossTick()
        {
            var flow = Navigation.Boss;
            var battle = flow.Battle;
            if (flow.Step != BossStep.Battle || battle == null)
            {
                return;
            }

            if (!battle.IsOver)
            {
                if (battle.Control == BossControl.Auto && Time.unscaledTime >= _nextAuto)
                {
                    _nextAuto = Time.unscaledTime + BossAutoDelay;
                    battle.Auto();
                    Navigation.BattleChanged();
                }

                return;
            }

            if (!flow.SubmitFailed && Model != null && Model.Actions.Enabled)
            {
                SubmitBoss();
            }
        }

        /// <summary>Eritmeden sonra örs bir an parlar: paneldeki kızıl kutu ve avludaki Black Anvil sönerek normale döner.</summary>
        private void AnimateGlow()
        {
            if (_glowId == null)
            {
                return;
            }

            var t = Mathf.Clamp01((Time.unscaledTime - _glowStart) / GlowSeconds);
            var glow = _panelView?.Glow;
            if (glow != null)
            {
                var color = YardPanel.AnvilGlow;
                color.a = Mathf.Lerp(1f, 0.55f, t);
                glow.color = Color.Lerp(Palette.Gold, color, t);
            }

            var anvil = _places.TryGetValue(YardPlace.Anvil, out var art) ? art.Button.targetGraphic : null;
            if (anvil != null && _anvilColor is Color original)
            {
                anvil.color = Color.Lerp(YardPanel.AnvilGlow, original, t);
                if (t >= 1f)
                {
                    _anvilColor = null;
                }
            }
        }

        /// <summary>Yeni bir eritme çizildiyse parlamayı başlatır (her eritmede bir kez).</summary>
        private void StartGlow(Guid? id)
        {
            if (id == null || id == _glowId)
            {
                return;
            }

            _glowId = id;
            _glowStart = Time.unscaledTime;
            var anvil = _places.TryGetValue(YardPlace.Anvil, out var art) ? art.Button.targetGraphic : null;
            if (anvil != null && _anvilColor == null)
            {
                _anvilColor = anvil.color;
            }

            AnimateGlow();
        }

        private void MarkDirty() => _dirty = true;

        // ---- Veri ----

        private void UseOnlineSession()
        {
            var host = OnlineSession.Instance;
            _pack = LoadPack(host);
            _voice = new CrowVoice(_pack, host != null ? host.Barks : null, () =>
            {
                var session = OnlineSession.Instance;
                return session != null && session.Client != null ? session.Client.Auth.AccountId : null;
            });
            _source = () =>
            {
                var session = OnlineSession.Instance;
                return YardInput.From(session != null ? session.Client : null, Content(session), session != null && session.Busy);
            };
            _run = work =>
            {
                var session = OnlineSession.Instance;
                if (session != null)
                {
                    session.Run(c => work(c, session.Lifetime));
                }
            };
            _introRun = RunIntro;
        }

        private YardContent Content(OnlineSession session)
        {
            if (_content == null)
            {
                var pack = LoadPack(session);
                _content = pack != null ? YardContent.From(pack) : YardContent.Empty;
            }

            return _content;
        }

        /// <summary>İçerik (ContentPack: oturumunki ya da gömülü); yüklenemezse null: adlar boş, Crow sessiz.</summary>
        private static ContentPack LoadPack(OnlineSession session)
        {
            try
            {
                return session != null ? session.Pack : CoreSmokeTest.LoadContent();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Erlik] Avlu içeriği yüklenemedi: " + e.Message);
                return null;
            }
        }

        private void Redraw()
        {
            if (!_dirty || !_built || _source == null)
            {
                return;
            }

            _dirty = false;
            var input = _source();
            input.Crow = _voice != null ? _voice.Observe(input) : null;
            ChooseReportLine(input);
            var model = YardModels.Build(input, Navigation, IntroFlow);
            var signature = JsonConvert.SerializeObject(model) + "|" + Navigation.Tab + "|" + Navigation.OpenPlace;
            Model = model;
            if (signature == _drawn)
            {
                return;
            }

            _drawn = signature;
            Draw(model);
        }

        /// <summary>
        /// Görülmemiş raporun Crow satırı bir kez seçilir (<c>on_expedition_return</c>) ve rapora yazılır; rapor yeniden açılınca
        /// aynı satır görünür. Giriş sürerken rapor yok.
        /// </summary>
        private void ChooseReportLine(YardInput input)
        {
            var report = input.Reports?.Unseen;
            if (report == null || report.CrowChosen || _voice == null || input.State == null || IntroModels.InProgress(input.State))
            {
                return;
            }

            var line = _voice.SpeakReturn(report, input);
            input.Reports.SetCrow(report.Id, line?.Text, line != null && line.Low);
        }

        // ---- Eylemler ----

        void IYardActions.StartExpedition(StartCommand command)
        {
            if (command == null)
            {
                return;
            }

            if (Intercepted(new YardAction { Kind = YardActionKind.Start, Start = command }))
            {
                return;
            }

            var team = new List<Guid>(command.Team);
            Act(async (c, ct) =>
            {
                var response = command.Kind == StartKind.Deep
                    ? await c.StartDeepAsync(team, command.Layer, command.Truth, ct)
                    : await c.StartOrdinaryAsync(command.Queue, team, command.Layer, command.Minutes, ct);
                if (response.Ok)
                {
                    Navigation.ResetDraft();
                }
            });
        }

        void IYardActions.SelectKind(StartKind kind)
        {
            Navigation.SelectKind(kind);
            if (kind == StartKind.Deep && !Navigation.Draft.RiskAsked && _source != null && _voice != null)
            {
                // Risk satırı (Crow, on_deep_start_risk) derin seçilince bir kez; balon değişmez.
                Navigation.SetRisk(_voice.Speak(ExpeditionScreens.DeepRiskTrigger, _source()));
            }
        }

        void IYardActions.UseIncense(int queue)
        {
            if (!Intercepted(new YardAction { Kind = YardActionKind.Incense, Queue = queue }))
            {
                Act((c, ct) => c.UseIncenseAsync(queue, ct));
            }
        }

        /// <summary>Test dikişi: eylem sahte sunucuya gider; kabul edilen başlatma formu boşaltır.</summary>
        private bool Intercepted(YardAction action) => Intercepted(action, out _);

        private bool Intercepted(YardAction action, out bool accepted)
        {
            accepted = false;
            if (Intercept == null)
            {
                return false;
            }

            if (Model == null || !Model.Actions.Enabled)
            {
                return true;
            }

            accepted = Intercept(action);
            if (accepted && action.Kind == YardActionKind.Start)
            {
                Navigation.ResetDraft();
            }

            MarkDirty();
            return true;
        }

        void IYardActions.CloseReport(ReportModel report)
        {
            if (Navigation.Anvil.Melt?.Hero == true)
            {
                Navigation.ClearAnvilResult();
            }

            if (report.Fresh)
            {
                _source?.Invoke()?.Reports?.MarkSeen(report.Id);
            }

            Navigation.CloseReport();
            MarkDirty();
        }

        void IYardActions.CollectOrdinary(int queue)
        {
            if (!Intercepted(new YardAction { Kind = YardActionKind.CollectOrdinary, Queue = queue }))
            {
                Act((c, ct) => c.CollectOrdinaryAsync(queue, ct));
            }
        }

        void IYardActions.CollectDeep()
        {
            if (!Intercepted(new YardAction { Kind = YardActionKind.CollectDeep }))
            {
                Act((c, ct) => c.CollectDeepAsync(ct));
            }
        }

        void IYardActions.DecideDeath(Guid hero, bool bury)
        {
            var state = _source?.Invoke()?.State;
            var name = state != null ? YardModels.Names(state, new[] { hero }) : "?";
            if (Intercepted(new YardAction { Kind = YardActionKind.DeathDecision, Hero = hero, Bury = bury }, out var accepted))
            {
                if (accepted)
                {
                    OnDecided(hero, bury, name);
                }

                return;
            }

            Act(async (c, ct) =>
            {
                var response = await c.DecideDeathAsync(hero, bury, ct);
                if (response.Ok)
                {
                    OnDecided(hero, bury, name);
                }
            });
        }

        /// <summary>Karar kabul edildi: erit onayı kapanır; eritildiyse örs parlar (eşya eritmeyle aynı sonuç, kor yok).</summary>
        private void OnDecided(Guid hero, bool bury, string name)
        {
            if (!bury)
            {
                Navigation.ShowMelt(new MeltShown { Name = name, Hero = true });
            }
            else if (Navigation.Anvil.Hero == hero)
            {
                Navigation.CancelAnvil();
            }
        }

        // ---- Örs (F3-06) ----

        void IYardActions.Melt(Guid item)
        {
            var before = ItemOf(item);
            var action = new YardAction { Kind = YardActionKind.Melt, Item = item };
            if (Intercepted(action, out var accepted))
            {
                if (accepted)
                {
                    OnMelted(before, action.Anvil);
                }

                return;
            }

            Act(async (c, ct) =>
            {
                var response = await c.MeltAsync(item, ct);
                if (response.Ok)
                {
                    OnMelted(before, response.Value?.Anvil);
                }
            });
        }

        void IYardActions.Reroll(Guid item)
        {
            var before = ItemOf(item);
            var action = new YardAction { Kind = YardActionKind.Reroll, Item = item };
            if (Intercepted(action, out var accepted))
            {
                if (accepted)
                {
                    OnRerolled(item, before, action.Anvil);
                }

                return;
            }

            // Her dokunuş yeni bir istektir (istemci katmanı yeni request_id verir); sonuç sunucu seed'inden.
            Act(async (c, ct) =>
            {
                var response = await c.RerollAsync(item, ct);
                if (response.Ok)
                {
                    OnRerolled(item, before, response.Value?.Anvil);
                }
            });
        }

        void IYardActions.Unequip(Guid item)
        {
            if (!Intercepted(new YardAction { Kind = YardActionKind.Unequip, Item = item }))
            {
                Act((c, ct) => c.UnequipAsync(item, ct));
            }
        }

        private ItemView ItemOf(Guid item) => _source?.Invoke()?.State?.Inventory?.FirstOrDefault(i => i.Id == item);

        private void OnMelted(ItemView before, AnvilView anvil)
        {
            var input = _source?.Invoke();
            var content = input?.Content ?? YardContent.Empty;
            Navigation.ShowMelt(new MeltShown
            {
                Name = before != null ? ExpeditionScreens.Card(content, before).Name : "Eşya",
                Embers = anvil?.EmbersGained ?? 0,
                Page = anvil?.PageWritten,
                Crow = _voice != null && input != null ? _voice.SpeakMelt(input) : null,
            });
        }

        /// <summary>Reroll'un sonucu: Crow'un satırı sunucunun verdiği tonla (sayaç değil); eski ve yeni hal yan yana.</summary>
        private void OnRerolled(Guid item, ItemView before, AnvilView anvil)
        {
            var input = _source?.Invoke();
            Navigation.ShowReroll(new RerollShown
            {
                Item = item,
                Before = before,
                After = anvil?.Result,
                Spent = anvil?.EmbersSpent ?? 0,
                Crow = _voice != null && input != null ? _voice.SpeakReroll(anvil?.CrowTone, input) : null,
            });
        }

        // ---- Boss (F3-08) ----

        void IYardActions.OpenBoss()
        {
            var state = _source?.Invoke()?.State;
            if (state?.BossSession != null)
            {
                EnterBoss(state.BossSession);
                return;
            }

            Navigation.OpenBossGate(Model?.Well?.BossDoor?.Layer, state != null ? GameClient.IdleTeam(state) : null);
        }

        void IYardActions.StartBoss()
        {
            var flow = Navigation.Boss;
            var team = flow.Team.ToList();
            var layer = flow.Layer;
            var action = new YardAction { Kind = YardActionKind.BossStart, BossTeam = team, Layer = layer };
            if (Intercepted(action, out var accepted))
            {
                if (accepted && action.BossSession != null)
                {
                    EnterBoss(action.BossSession);
                }

                return;
            }

            Act(async (c, ct) =>
            {
                var response = await c.StartBossAsync(team, layer, ct);
                if (response.Ok && response.Value?.BossSession != null)
                {
                    EnterBoss(response.Value.BossSession);
                }
            });
        }

        /// <summary>
        /// Oturuma girer: aynı oturumun savaşı bellekteyse oradan sürer; değilse Core'da baştan kurulur (aynı seed, aynı savaş).
        /// Kurulamazsa (içerik farkı) hiçbir şey gönderilmez, neden gösterilir.
        /// </summary>
        private void EnterBoss(BossSessionView session)
        {
            var flow = Navigation.Boss;
            if (flow.Battle != null && flow.Battle.Session.Id == session.Id)
            {
                Navigation.EnterBoss(session, flow.Battle, null);
                return;
            }

            BossBattle battle = null;
            string error = null;
            try
            {
                battle = _pack != null ? BossBattle.Begin(_pack, session, Control) : null;
                error = battle == null ? "İçerik yüklenmedi." : null;
            }
            catch (BossSetupException e)
            {
                error = e.Message;
            }

            _nextAuto = Time.unscaledTime + BossAutoDelay;
            Navigation.EnterBoss(session, battle, error);
        }

        void IYardActions.Fight()
        {
            _nextAuto = Time.unscaledTime + BossAutoDelay;
            Navigation.Fight();
        }

        void IYardActions.BossAct(BattleActionModel action)
        {
            var battle = Navigation.Boss.Battle;
            if (action == null || Navigation.Boss.Step != BossStep.Battle || battle == null || battle.Control != BossControl.Manual)
            {
                return;
            }

            battle.Act(action.Input);
            Navigation.BattleChanged();
        }

        void IYardActions.ResubmitBoss() => SubmitBoss();

        void IYardActions.RetryBoss()
        {
            var state = _source?.Invoke()?.State;
            Navigation.OpenBossGate(Navigation.Boss.Layer, state != null ? GameClient.IdleTeam(state) : null);
        }

        /// <summary>Biten savaşın kaydı: Core'da sınanır, gönderilir; sonucu sunucu verir (ret: ödül yok, yeniden denenir).</summary>
        private void SubmitBoss()
        {
            var flow = Navigation.Boss;
            var session = flow.Session;
            BossPlay play;
            try
            {
                play = flow.Battle.Finish();
            }
            catch (BossSetupException e)
            {
                Navigation.EnterBoss(session, null, e.Message);
                return;
            }

            if (Model == null || !Model.Actions.Enabled)
            {
                Navigation.SubmitFailed();
                return;
            }

            Navigation.Submitting();
            var action = new YardAction { Kind = YardActionKind.BossSubmit, BossSession = session, BossPlay = play };
            if (Intercepted(action, out var accepted))
            {
                if (accepted && action.BossResult != null)
                {
                    OnBossResult(action.BossResult);
                }
                else
                {
                    Navigation.SubmitFailed();
                }

                return;
            }

            _run(async (c, ct) =>
            {
                var response = await c.SubmitBossAsync(session.Id, play, ct);
                if (response.Ok && response.Value?.BossResult != null)
                {
                    OnBossResult(response.Value.BossResult);
                }
                else
                {
                    Navigation.SubmitFailed();
                }

                MarkDirty();
            });
            MarkDirty();
        }

        private void OnBossResult(BossResultView result)
        {
            var input = _source?.Invoke();
            var trigger = result.Status == Values.Won ? BossScreens.WinTrigger : result.Status == Values.Lost ? BossScreens.LossTrigger : null;
            var crow = trigger != null && _voice != null && input != null ? _voice.Speak(trigger, input) : null;
            Navigation.ShowBossResult(result, crow);
        }

        void IYardActions.AcceptDoor(Guid doorHero) => Act((c, ct) => c.AcceptDoorAsync(doorHero, ct));

        void IYardActions.ReplaceWithDoor(Guid doorHero, Guid hero)
        {
            Navigation.CancelReplace();
            Act((c, ct) => c.ReplaceWithDoorAsync(doorHero, hero, ct));
        }

        void IYardActions.DeclineDoor(Guid doorHero) => Act((c, ct) => c.DeclineDoorAsync(doorHero, ct));

        // ---- Giriş ----

        /// <summary>Ekrana dokunmak sayfayı ilerletir; son sayfada sahnenin düğmesi beklenir.</summary>
        private void TapIntro()
        {
            var intro = Model?.Intro;
            if (intro != null && !intro.LastPage)
            {
                IntroFlow.Next();
                Redraw();
            }
        }

        /// <summary>Sahnenin düğmesi: niyet sunucuya gider; son sayfanın düğmesi yalnızca katmanı kapatır.</summary>
        private void ActIntro()
        {
            var intro = Model?.Intro;
            if (intro?.Action == null || !intro.Action.Enabled || intro.Command == null)
            {
                return;
            }

            if (intro.Command.Kind == IntroCommandKind.Close)
            {
                IntroFlow.Close();
                Redraw();
                return;
            }

            _introRun(intro.Command);
            MarkDirty();
        }

        private void RunIntro(IntroCommand command)
        {
            Func<GameClient, CancellationToken, Task> work;
            switch (command.Kind)
            {
                case IntroCommandKind.Intent:
                    work = (c, ct) => c.AdvanceIntroAsync(command.Intent, ct);
                    break;
                case IntroCommandKind.AcceptDoor:
                    work = (c, ct) => c.AcceptDoorAsync(command.Target, ct);
                    break;
                case IntroCommandKind.Melt:
                    work = (c, ct) => c.MeltAsync(command.Target, ct);
                    break;
                default:
                    return;
            }

            _run(async (c, ct) =>
            {
                await work(c, ct);
                MarkDirty();
            });
        }

        /// <summary>Eylem kapısı kapalıyken hiçbir istek gitmez (düğmeler zaten kapalı; bu ikinci emniyet).</summary>
        private void Act(Func<GameClient, CancellationToken, Task> work)
        {
            if (Model == null || !Model.Actions.Enabled)
            {
                return;
            }

            _run(async (c, ct) =>
            {
                await work(c, ct);
                MarkDirty();
            });
            MarkDirty();
        }

        // ---- Kurulum ----

        private void Build()
        {
            if (_built)
            {
                return;
            }

            var root = (RectTransform)transform;
            var canvas = Ui.Ensure<Canvas>(gameObject);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _scaler = Ui.Ensure<CanvasScaler>(gameObject);
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            _scaler.matchWidthOrHeight = 0.5f;
            Ui.Ensure<GraphicRaycaster>(gameObject);

            EnsureEventSystem();

            var background = Ui.Box("Background", root, Palette.Night);
            Ui.Fill(background);
            background.SetAsFirstSibling();

            _top = Ui.Box("Top Bar", root, Palette.Slate);
            _floor = Ui.Text("Floor", _top, "", 13, Palette.Bone, TextAnchor.MiddleLeft, FontStyle.Bold);
            Ui.Fill((RectTransform)_floor.transform, 8, 0, 0, 0);
            _embers = Ui.Text("Embers", _top, "", 13, Palette.Gold, TextAnchor.MiddleCenter);
            Ui.Fill((RectTransform)_embers.transform);
            _ledger = Ui.Text("Ledger", _top, "", 13, Palette.Bone, TextAnchor.MiddleRight);
            Ui.Fill((RectTransform)_ledger.transform, 0, 0, 8, 0);

            _strip = Ui.Box("Battle Strip", root, Palette.Sea);
            _stripText = Ui.Text("Text", _strip, "", 12, Palette.Bone, TextAnchor.MiddleLeft);
            Ui.Fill((RectTransform)_stripText.transform, 8, 2, 8, 2);

            _crow = Ui.Box("Crow", root, Palette.Steel);
            _crowText = Ui.Text("Text", _crow, "", CrowFontSize, Palette.Bone, TextAnchor.MiddleLeft, FontStyle.Italic);
            Ui.Fill((RectTransform)_crowText.transform, 8, 2, 8, 2);

            _status = Ui.Rect("Status", root);
            _statusText = Ui.Text("Text", _status, "", 11, Palette.Sand, TextAnchor.MiddleCenter);
            Ui.Fill((RectTransform)_statusText.transform);

            if (yard == null)
            {
                yard = Ui.Rect("Yard", root);
            }

            var yardBackground = Ui.Ensure<Image>(yard.gameObject);
            yardBackground.color = Palette.Pine;
            yardBackground.raycastTarget = false;
            BuildPlaces();

            _panel = Ui.Box("Panel", root, Palette.Slate);
            var header = Ui.Rect("Header", _panel);
            header.anchorMin = new Vector2(0, 1);
            header.anchorMax = new Vector2(1, 1);
            header.pivot = new Vector2(0.5f, 1);
            header.offsetMin = new Vector2(0, -34);
            header.offsetMax = Vector2.zero;
            _panelTitle = Ui.Text("Title", header, "", 15, Palette.Bone, TextAnchor.MiddleLeft, FontStyle.Bold);
            Ui.Fill((RectTransform)_panelTitle.transform, 10, 0, 90, 0);
            _close = Ui.Button("Close", header, "Avluya dön", true, Navigation.Close, Palette.Dusk, 12);
            var closeRect = (RectTransform)_close.transform;
            closeRect.anchorMin = new Vector2(1, 0);
            closeRect.anchorMax = new Vector2(1, 1);
            closeRect.pivot = new Vector2(1, 0.5f);
            closeRect.offsetMin = new Vector2(-86, 4);
            closeRect.offsetMax = new Vector2(-4, -4);
            var body = Ui.Rect("Body", _panel);
            Ui.Fill(body, 0, 34, 0, 0);
            _panelBody = Ui.ScrollList("List", body, out _scroll);
            Ui.Fill((RectTransform)_scroll.transform);
            _panelView = new YardPanel(_panelBody, Navigation, this, ShowFace);

            _tabBar = Ui.Box("Tabs", root, Palette.Night);
            var tabLayout = _tabBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            tabLayout.spacing = 2;
            tabLayout.padding = new RectOffset(2, 2, 2, 2);
            tabLayout.childControlWidth = true;
            tabLayout.childControlHeight = true;
            tabLayout.childForceExpandWidth = true;
            tabLayout.childForceExpandHeight = true;
            foreach (var tab in YardMap.Tabs)
            {
                var captured = tab;
                _tabs[tab] = Ui.Button("Tab " + tab, _tabBar, YardMap.TitleOf(tab), true, () => Navigation.Select(captured), Palette.Steel, 13);
            }

            BuildFaces();
            _intro = new IntroStage(root, TapIntro, ActIntro);
            _built = true;
        }

        /// <summary>Sahnedeki yerleri toplar; eksik olan varsa yer tutucu kutusunu kurar (görsel yolu yok, yalnızca renk).</summary>
        private void BuildPlaces()
        {
            foreach (var art in yard.GetComponentsInChildren<YardPlaceArt>(true))
            {
                _places[art.Place] = art;
            }

            foreach (var place in YardMap.Places)
            {
                if (!_places.ContainsKey(place))
                {
                    var rect = Ui.Rect(YardMap.TitleOf(place), yard);
                    var art = rect.gameObject.AddComponent<YardPlaceArt>();
                    art.Configure(place, DefaultColor(place));
                    var at = DefaultPosition(place);
                    Ui.PlaceRelative(rect, at.x, at.y, 0.28f, 0.2f);
                    _places[place] = art;
                }

                var captured = place;
                var placeArt = _places[place];
                placeArt.Build(Ui.Font);
                placeArt.Button.onClick.RemoveAllListeners();
                placeArt.Button.onClick.AddListener(() => Navigation.Open(captured));
                placeArt.SetLabel(YardMap.TitleOf(place));
            }
        }

        private void BuildFaces()
        {
            if (mirrorFaces == null)
            {
                mirrorFaces = Ui.Rect("Mirror Faces", transform);
            }

            foreach (var face in mirrorFaces.GetComponentsInChildren<MirrorFaceArt>(true))
            {
                _faces[face.Tier] = face;
            }

            foreach (MirrorFaceTier tier in Enum.GetValues(typeof(MirrorFaceTier)))
            {
                if (!_faces.ContainsKey(tier))
                {
                    var rect = Ui.Rect(tier.ToString(), mirrorFaces);
                    var art = rect.gameObject.AddComponent<MirrorFaceArt>();
                    art.Configure(tier, DefaultFace(tier));
                    _faces[tier] = art;
                }

                _faces[tier].Build();
            }

            ParkFaces();
        }

        /// <summary>Yüzler panelin dışında, gizli bekler; ayna açılınca biri panele taşınır.</summary>
        private void ParkFaces()
        {
            mirrorFaces.SetParent(transform, false);
            mirrorFaces.gameObject.SetActive(false);
            foreach (var face in _faces.Values)
            {
                var rect = (RectTransform)face.transform;
                rect.SetParent(mirrorFaces, false);
                face.gameObject.SetActive(false);
            }
        }

        private RectTransform ShowFace(MirrorFaceTier? tier)
        {
            if (tier == null)
            {
                return null;
            }

            var face = (RectTransform)_faces[tier.Value].transform;
            return face;
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null)
            {
                return;
            }

            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            DontDestroyOnLoad(go);
        }

        // ---- Düzen ----

        private Layout WantedLayout() => _forced ?? (Screen.width > Screen.height ? Layout.Landscape : Layout.Portrait);

        private void ApplyLayout()
        {
            if (!_built)
            {
                return;
            }

            CurrentLayout = WantedLayout();
            var reference = CurrentLayout == Layout.Portrait ? PortraitReference : LandscapeReference;
            _scaler.referenceResolution = reference;
            if (CurrentLayout == Layout.Portrait)
            {
                Ui.Place(_top, reference, 0, 0, 360, 34);
                Ui.Place(_strip, reference, 0, 34, 360, 44);
                Ui.Place(_crow, reference, 6, 82, 348, 34);
                Ui.Place(_status, reference, 0, 118, 360, 18);
                Ui.Place(_panel, reference, 0, 136, 360, 452);
                Ui.Place(yard, reference, 0, 136, 360, 452);
                Ui.Place(_tabBar, reference, 0, 588, 360, 52);
            }
            else
            {
                Ui.Place(_top, reference, 0, 0, 640, 30);
                Ui.Place(_strip, reference, 0, 30, 640, 30);
                Ui.Place(_crow, reference, 6, 62, 628, 26);
                Ui.Place(_status, reference, 0, 88, 640, 16);
                Ui.Place(yard, reference, 0, 104, LandscapeYardWidth, 256);
                Ui.Place(_tabBar, reference, LandscapeYardWidth, 104, 640 - LandscapeYardWidth, 36);
                Ui.Place(_panel, reference, LandscapeYardWidth, 140, 640 - LandscapeYardWidth, 220);
            }

            _tabBar.SetAsLastSibling();
            _intro.Layout(CurrentLayout, reference);
            _drawn = null;
            Refresh();
        }

        // ---- Çizim ----

        private void Draw(YardModel model)
        {
            _floor.text = model.Top.Floor;
            _embers.text = model.Top.Embers;
            _ledger.text = model.Top.Ledger;
            _stripText.text = model.Strip;
            // Satır yoksa balon hiç görünmez; alçak tonda sönük ve küçük (yer tutucu görsel fark, F3-09).
            _crow.gameObject.SetActive(model.Crow != null);
            _crowText.text = model.Crow ?? "";
            _crowText.fontSize = model.CrowLow ? CrowLowFontSize : CrowFontSize;
            _crowText.color = model.CrowLow ? Palette.Mist : Palette.Bone;
            _crow.GetComponent<Image>().color = model.CrowLow ? Palette.Slate : Palette.Steel;
            _statusText.text = model.Status ?? "";

            foreach (var place in model.Places)
            {
                _places[place.Id].SetLabel(place.Label);
            }

            foreach (var pair in _tabs)
            {
                var image = (Image)pair.Value.targetGraphic;
                var selected = pair.Key == Navigation.Tab;
                image.color = selected ? Palette.Deep : Palette.Steel;
                pair.Value.GetComponentInChildren<Text>().fontStyle = selected ? FontStyle.Bold : FontStyle.Normal;
            }

            var open = Navigation.OpenPlace;
            // Giriş sürerken dikeyde de avlu görünür (karanlıkta); panel katmanın altında kalmaz. Dönüş raporu panelde açılır.
            var report = model.Report != null && model.Intro == null;
            var yardOnly = CurrentLayout == Layout.Portrait && !report && (open == null || model.Intro != null);
            yard.gameObject.SetActive(CurrentLayout == Layout.Landscape || yardOnly);
            _panel.gameObject.SetActive(!yardOnly);
            _close.gameObject.SetActive(open != null && !report);
            _panelTitle.text = report ? "Dönüş raporu" : open != null ? YardMap.TitleOf(open.Value) : YardMap.TitleOf(YardTab.Yard);

            ParkFaces();
            Ui.Clear(_panelBody);
            _panelView.Landscape = CurrentLayout == Layout.Landscape;
            _panelView.Draw(model, open);
            StartGlow(_panelView.GlowId);
            _scroll.verticalNormalizedPosition = 1;
            _intro.Draw(model.Intro, (RectTransform)_places[YardPlace.Anvil].transform);
        }

        // ---- Yer tutucu renkler ve yerler (sahnede yoksa) ----

        internal static Color DefaultColor(YardPlace place)
        {
            switch (place)
            {
                case YardPlace.Well: return Palette.Deep;
                case YardPlace.Anvil: return Palette.Dusk;
                case YardPlace.Ledger: return Palette.Leather;
                case YardPlace.Mirror: return Palette.Silver;
                case YardPlace.Lodge: return Palette.Moss;
                case YardPlace.Graveyard: return Palette.Soot;
                default: return Palette.Sand;
            }
        }

        internal static Vector2 DefaultPosition(YardPlace place)
        {
            switch (place)
            {
                case YardPlace.Mirror: return new Vector2(0.2f, 0.15f);
                case YardPlace.Lodge: return new Vector2(0.5f, 0.15f);
                case YardPlace.Graveyard: return new Vector2(0.8f, 0.15f);
                case YardPlace.Anvil: return new Vector2(0.2f, 0.5f);
                case YardPlace.Well: return new Vector2(0.5f, 0.5f);
                case YardPlace.Ledger: return new Vector2(0.8f, 0.5f);
                default: return new Vector2(0.5f, 0.85f);
            }
        }

        internal static Color DefaultFace(MirrorFaceTier tier)
        {
            switch (tier)
            {
                case MirrorFaceTier.OwnFace: return Palette.Bone;
                case MirrorFaceTier.AnvilSoot: return Palette.Steel;
                case MirrorFaceTier.FathersLines: return Palette.Rust;
                default: return Palette.Plum;
            }
        }
    }
}
