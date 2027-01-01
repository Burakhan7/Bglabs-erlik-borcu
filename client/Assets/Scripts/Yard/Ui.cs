using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ErlikBorcu.Client.Yard
{
    /// <summary>Koddan kurulan arayüz parçaları (uGUI, yerleşik yazı tipi). Görsel yok; yalnızca kutu, yazı, düğme.</summary>
    internal static class Ui
    {
        private static Font _font;

        public static Font Font => _font != null ? _font : _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Box(string name, Transform parent, Color color)
        {
            var rect = Rect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }

        public static void Fill(RectTransform rect, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        /// <summary>Referans çözünürlükteki bir dikdörtgen (x, y sol üstten), oransal çapa olarak: ekran oranı değişse de oturur.</summary>
        public static void Place(RectTransform rect, Vector2 reference, float x, float y, float width, float height)
        {
            rect.anchorMin = new Vector2(x / reference.x, 1f - (y + height) / reference.y);
            rect.anchorMax = new Vector2((x + width) / reference.x, 1f - y / reference.y);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>Üst kutudaki oransal yer (0-1, sol üstten); merkez ve boyut.</summary>
        public static void PlaceRelative(RectTransform rect, float centerX, float centerY, float width, float height)
        {
            rect.anchorMin = new Vector2(centerX - width / 2, 1f - centerY - height / 2);
            rect.anchorMax = new Vector2(centerX + width / 2, 1f - centerY + height / 2);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        public static Text Text(string name, Transform parent, string content, int size, Color color, TextAnchor anchor = TextAnchor.UpperLeft,
            FontStyle style = FontStyle.Normal)
        {
            var rect = Rect(name, parent);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = Font;
            text.text = content ?? "";
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        public static Button Button(string name, Transform parent, string label, bool enabled, UnityAction onClick, Color background, int size = 13)
        {
            var rect = Box(name, parent, background);
            var image = rect.GetComponent<Image>();
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.interactable = enabled;
            var colors = button.colors;
            // Kapalı düğme açıkça sönük: zemin koyulaşır, yazı soluklaşır (renk kodu ya da uyarı işareti yok).
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.45f);
            button.colors = colors;
            if (onClick != null)
            {
                button.onClick.AddListener(onClick);
            }

            var text = Text("Label", rect, label, size, enabled ? Palette.TextOn(background) : Palette.Mist, TextAnchor.MiddleCenter);
            Fill((RectTransform)text.transform, 6, 2, 6, 2);
            return button;
        }

        /// <summary>Bileşen varsa onu, yoksa yenisini verir. (Unity'nin sahte null'ı yüzünden <c>??</c> kullanılmaz.)</summary>
        public static T Ensure<T>(GameObject owner)
            where T : Component
        {
            var existing = owner.GetComponent<T>();
            return existing != null ? existing : owner.AddComponent<T>();
        }

        /// <summary>Dikey listede sabit yükseklik.</summary>
        public static T Height<T>(T component, float height)
            where T : Component
        {
            var element = Ensure<LayoutElement>(component.gameObject);
            element.minHeight = height;
            element.preferredHeight = height;
            return component;
        }

        /// <summary>Kaydırılan dikey liste: görünüm alanı + içerik (dikey yerleşim, içeriğe göre büyür).</summary>
        public static RectTransform ScrollList(string name, Transform parent, out ScrollRect scroll)
        {
            var root = Rect(name, parent);
            scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 24;
            var viewport = Rect("Viewport", root);
            Fill(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            var hit = viewport.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            var content = Rect("Content", viewport);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6;
            layout.padding = new RectOffset(10, 10, 8, 12);
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewport;
            scroll.content = content;
            return content;
        }

        public static void Clear(Transform parent)
        {
            for (var i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                // Destroy kare sonunu bekler; ayrılmazsa aynı karede yeniden çizilen panelde eski çocuklar da bulunur.
                child.transform.SetParent(null, false);
                UnityEngine.Object.Destroy(child);
            }
        }
    }
}
