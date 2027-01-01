using ErlikBorcu.Client.Screens;
using UnityEngine;
using UnityEngine.UI;

namespace ErlikBorcu.Client.Yard
{
    /// <summary>
    /// Aynadaki yüzün bir kademesi (<c>mirror_face</c>: own_face, anvil_soot, fathers_lines, unknown_face). Sahnede dört
    /// tanesi durur; ayna açılınca yalnızca durumun kademesi görünür. Sayı yoktur. Görsel bu bileşenin <see cref="sprite"/>
    /// alanıdır (F3-09); boşsa yer tutucu renkli kutu.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MirrorFaceArt : MonoBehaviour
    {
        [SerializeField] private MirrorFaceTier tier;

        [Tooltip("Bu kademenin yüz görseli (F3-09). Boşsa yer tutucu kutu.")]
        [SerializeField] private Sprite sprite;

        [SerializeField] private Color placeholder = new Color(0.92f, 0.83f, 0.67f, 1f);

        private Image _image;

        public MirrorFaceTier Tier => tier;

        public Sprite Sprite
        {
            get => sprite;
            set
            {
                sprite = value;
                Apply();
            }
        }

        /// <summary>Görüntüyü kurar; yazı yok, kademenin açıklaması panelde yüzün altında.</summary>
        public void Build()
        {
            _image = ArtBox.Image(gameObject);
            Apply();
        }

        /// <summary>Sahnede olmayan kademe için kodla kurulan yer tutucu (yalnızca renk; görsel yolu yok).</summary>
        internal void Configure(MirrorFaceTier id, Color color)
        {
            tier = id;
            placeholder = color;
            Apply();
        }

        private void Apply()
        {
            if (_image != null)
            {
                ArtBox.Apply(_image, sprite, placeholder);
                _image.raycastTarget = false;
            }
        }

        private void OnValidate() => Apply();
    }
}
