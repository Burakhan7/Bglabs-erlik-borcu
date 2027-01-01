using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Online;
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
    /// </summary>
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

        /// <summary>Gezinme durumu: seçili sekme, açık yer, seçili kahraman, kapıda değiştirme. Düzen değişince korunur.</summary>
        public YardNavigation Navigation { get; } = new YardNavigation();

        /// <summary>Girişin okuma durumu (sahnedeki sayfa); adım sunucudadır.</summary>
        public IntroFlow IntroFlow { get; private set; }

        public Layout CurrentLayout { get; private set; }

        /// <summary>Son çizilen model (testler ve ekran görüntüsü için).</summary>
        public YardModel Model { get; private set; }

        public string PanelTitle => _panelTitle != null ? _panelTitle.text : null;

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
            _voice = voice ?? new CrowVoice(LoadPack(null));
            _introRun = intro ?? RunIntro;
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

            Redraw();
            _intro?.Tick(Time.unscaledDeltaTime);
        }

        private void MarkDirty() => _dirty = true;

        // ---- Veri ----

        private void UseOnlineSession()
        {
            var host = OnlineSession.Instance;
            _voice = new CrowVoice(LoadPack(host), host != null ? host.Barks : null, () =>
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

        // ---- Eylemler ----

        void IYardActions.StartOrdinary(QueueModel queue)
        {
            var team = new List<Guid>(queue.StartTeam ?? Array.Empty<Guid>());
            var layer = queue.StartLayer;
            var index = queue.Index;
            Act((c, ct) => c.StartOrdinaryAsync(index, team, layer, YardModels.DebugExpeditionMinutes, ct));
        }

        void IYardActions.CollectOrdinary(int queue) => Act((c, ct) => c.CollectOrdinaryAsync(queue, ct));

        void IYardActions.CollectDeep() => Act((c, ct) => c.CollectDeepAsync(ct));

        void IYardActions.DecideDeath(Guid hero, bool bury) => Act((c, ct) => c.DecideDeathAsync(hero, bury, ct));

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
            // Giriş sürerken dikeyde de avlu görünür (karanlıkta); panel katmanın altında kalmaz.
            var yardOnly = CurrentLayout == Layout.Portrait && (open == null || model.Intro != null);
            yard.gameObject.SetActive(CurrentLayout == Layout.Landscape || yardOnly);
            _panel.gameObject.SetActive(!yardOnly);
            _close.gameObject.SetActive(open != null);
            _panelTitle.text = open != null ? YardMap.TitleOf(open.Value) : YardMap.TitleOf(YardTab.Yard);

            ParkFaces();
            Ui.Clear(_panelBody);
            _panelView.Draw(model, open);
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
