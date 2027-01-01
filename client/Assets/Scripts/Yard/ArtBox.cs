using UnityEngine;
using UnityEngine.UI;

namespace ErlikBorcu.Client.Yard
{
    /// <summary>
    /// Sahnedeki değiştirilebilir görselin ortak işi: sprite atanmışsa onu, atanmamışsa yer tutucu renkli kutuyu ve adını
    /// gösterir. Sprite koddan yüklenmez; sahnede bileşenin alanına atanır (F3-09).
    /// </summary>
    internal static class ArtBox
    {
        public static Image Image(GameObject owner)
        {
            return Ui.Ensure<Image>(owner);
        }

        public static void Apply(Image image, Sprite sprite, Color placeholder)
        {
            image.sprite = sprite;
            image.color = sprite != null ? Color.white : placeholder;
            image.preserveAspect = sprite != null;
            image.raycastTarget = true;
        }

        /// <summary>Kutunun adı (alt kenarda); yoksa kurulur.</summary>
        public static Text Label(GameObject owner, Font font, Color background)
        {
            var existing = owner.transform.Find("Label");
            if (existing != null)
            {
                return existing.GetComponent<Text>();
            }

            var go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(owner.transform, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(4, 2);
            rect.offsetMax = new Vector2(-4, -2);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = 13;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Palette.TextOn(background);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.raycastTarget = false;
            return text;
        }
    }
}
