using ErlikBorcu.Client.Screens;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ErlikBorcu.Client.Yard
{
    /// <summary>
    /// Giriş katmanı (F3-04): avlunun üstünde, ayrı sahne değil. Avlu gece karanlığına gömülür (örtü); tek ışık örsün kızıllığı
    /// (Black Anvil yerinin üstünde). Üstte (dikey) ya da sağda (yatay) metin kutusu: başlık, anlatı, yanında gösterilen şey, dokunma ipucu ya da sahnenin
    /// düğmesi. Ekrana dokunmak sayfayı ilerletir; sayfa ya da sahne değişince metin kısa bir geçişle belirir. Görseller yer
    /// tutucudur (F3-09 değiştirir): renkli kutular ve yazı.
    /// </summary>
    internal sealed class IntroStage
    {
        /// <summary>Geçişin süresi (saniye).</summary>
        public const float FadeSeconds = 0.25f;

        private static readonly Color Veil = new Color(0.03f, 0.02f, 0.06f, 0.88f);
        private static readonly Color Ember = new Color(0.78f, 0.22f, 0.16f, 0.95f);

        private readonly RectTransform _root;
        private readonly Button _tapArea;
        private readonly RectTransform _glow;
        private readonly RectTransform _box;
        private readonly CanvasGroup _group;
        private readonly Text _title;
        private readonly Text _text;
        private readonly Text _card;
        private readonly Text _crow;
        private readonly Text _paid;
        private readonly Text _hint;
        private readonly Button _action;
        private readonly Text _actionLabel;
        private readonly Text _reason;

        private string _key;

        public IntroStage(Transform parent, UnityAction tap, UnityAction act)
        {
            _root = Ui.Rect("Intro", parent);
            Ui.Fill(_root);

            var veil = Ui.Box("Night", _root, Veil);
            Ui.Fill(veil);
            var image = veil.GetComponent<Image>();
            image.raycastTarget = true;
            _tapArea = veil.gameObject.AddComponent<Button>();
            _tapArea.targetGraphic = image;
            _tapArea.transition = Selectable.Transition.None;
            _tapArea.onClick.AddListener(tap);

            _glow = Ui.Box("Anvil Glow", _root, Ember);
            _glow.anchorMin = new Vector2(0.5f, 0.5f);
            _glow.anchorMax = new Vector2(0.5f, 0.5f);
            var glowLabel = Ui.Text("Label", _glow, YardMap.TitleOf(YardPlace.Anvil), 12, Palette.Bone, TextAnchor.MiddleCenter, FontStyle.Italic);
            Ui.Fill((RectTransform)glowLabel.transform);

            _box = Ui.Box("Text Box", _root, Palette.Slate);
            _group = _box.gameObject.AddComponent<CanvasGroup>();
            var layout = _box.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 8;
            layout.padding = new RectOffset(14, 14, 12, 12);
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;

            _title = Ui.Text("Title", _box, "", 12, Palette.Sand, TextAnchor.UpperLeft, FontStyle.Bold);
            _text = Ui.Text("Text", _box, "", 15, Palette.Bone);
            _card = Ui.Text("Card", _box, "", 12, Palette.Silver);
            _paid = Ui.Text("Paid", _box, "", 11, Palette.Mist);
            _crow = Ui.Text("Crow", _box, "", 13, Palette.Bone, TextAnchor.UpperLeft, FontStyle.Italic);
            _hint = Ui.Text("Hint", _box, "", 11, Palette.Mist, TextAnchor.MiddleCenter);
            _action = Ui.Button("Action", _box, "", true, act, Palette.Rust, 14);
            Ui.Height(_action, 38);
            _actionLabel = _action.GetComponentInChildren<Text>();
            _reason = Ui.Text("Reason", _box, "", 10, Palette.Mist, TextAnchor.MiddleCenter);

            _root.gameObject.SetActive(false);
        }

        public bool Visible => _root.gameObject.activeSelf;

        public Button TapArea => _tapArea;

        public Button Action => _action;

        public Text Title => _title;

        public Text Body => _text;

        public RectTransform Root => _root;

        /// <summary>Metin kutusunun saydamlığı (geçiş sürerken 1'in altında).</summary>
        public float Alpha => _group.alpha;

        public void Layout(YardHub.Layout layout, Vector2 reference)
        {
            // Dikeyde kutu üstte: avlunun alt yarısı (örs, kuyu, defter, kapı) karanlıkta görünür kalır.
            if (layout == YardHub.Layout.Portrait)
            {
                Ui.Place(_box, reference, 12, 40, 336, 272);
            }
            else
            {
                Ui.Place(_box, reference, 300, 16, 328, 328);
            }

            _root.SetAsLastSibling();
        }

        /// <param name="anvil">Black Anvil yeri: kızıllık tam onun üstüne oturur.</param>
        public void Draw(IntroModel model, RectTransform anvil)
        {
            _root.gameObject.SetActive(model != null);
            if (model == null)
            {
                _key = null;
                return;
            }

            _root.SetAsLastSibling();
            Cover(anvil);
            _title.text = model.Title + "  ·  " + (model.Page + 1) + "/" + model.Pages;
            Show(_text, model.Text);
            Show(_card, model.Card);
            Show(_paid, model.Paid != null ? string.Join("\n", model.Paid) : null);
            Show(_crow, model.Crow);
            Show(_hint, model.Hint);
            _action.gameObject.SetActive(model.Action != null);
            if (model.Action != null)
            {
                _action.interactable = model.Action.Enabled;
                _actionLabel.text = model.Action.Label;
                _actionLabel.color = model.Action.Enabled ? Palette.TextOn(Palette.Rust) : Palette.Mist;
            }

            Show(_reason, model.Action?.Reason);
            if (model.Key != _key)
            {
                _key = model.Key;
                _group.alpha = 0;
            }
        }

        /// <summary>Kızıllığı yerin dünya köşelerine oturtur (yer başka bir kutunun içinde, oransal çapalı).</summary>
        private void Cover(RectTransform place)
        {
            if (place == null || !place.gameObject.activeInHierarchy)
            {
                _glow.gameObject.SetActive(false);
                return;
            }

            _glow.gameObject.SetActive(true);
            var corners = new Vector3[4];
            place.GetWorldCorners(corners);
            Vector2 min = _root.InverseTransformPoint(corners[0]);
            Vector2 max = _root.InverseTransformPoint(corners[2]);
            _glow.sizeDelta = max - min;
            _glow.anchoredPosition = (min + max) / 2 - _root.rect.center;
        }

        /// <summary>Geçiş: metin kutusu kısa sürede belirir.</summary>
        public void Tick(float deltaSeconds)
        {
            if (_group.alpha < 1)
            {
                _group.alpha = Mathf.Min(1, _group.alpha + deltaSeconds / FadeSeconds);
            }
        }

        private static void Show(Text text, string content)
        {
            text.gameObject.SetActive(!string.IsNullOrEmpty(content));
            text.text = content ?? "";
        }
    }
}
