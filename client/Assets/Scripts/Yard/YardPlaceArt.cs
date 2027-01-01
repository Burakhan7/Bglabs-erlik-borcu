using ErlikBorcu.Client.Screens;
using UnityEngine;
using UnityEngine.UI;

namespace ErlikBorcu.Client.Yard
{
    /// <summary>
    /// Avludaki bir yer (Kuyu, Black Anvil, Ledger of Debt, Ayna, Konak, Mezarlık, Kapı). Sahnede durur; görseli bu bileşenin
    /// <see cref="sprite"/> alanıdır. F3-09'da gerçek sprite aynı adlı nesnenin bu alanına atanır. Atanmamışsa yer tutucu
    /// renkli kutu ve adı görünür. Dokununca yerin paneli açılır (<see cref="YardHub"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class YardPlaceArt : MonoBehaviour
    {
        [SerializeField] private YardPlace place;

        [Tooltip("Yerin görseli (F3-09). Boşsa yer tutucu kutu.")]
        [SerializeField] private Sprite sprite;

        [Tooltip("Sprite yokken kutunun rengi (Endesga 32).")]
        [SerializeField] private Color placeholder = new Color(0.35f, 0.41f, 0.53f, 1f);

        private Image _image;
        private Text _label;

        public YardPlace Place => place;

        public Button Button { get; private set; }

        public string Label => _label != null ? _label.text : null;

        public Sprite Sprite
        {
            get => sprite;
            set
            {
                sprite = value;
                Apply();
            }
        }

        /// <summary>Görüntü, düğme ve ad; hub açılışta bir kez çağırır.</summary>
        public void Build(Font font)
        {
            _image = ArtBox.Image(gameObject);
            Button = Ui.Ensure<Button>(gameObject);
            Button.targetGraphic = _image;
            _label = ArtBox.Label(gameObject, font, placeholder);
            Apply();
        }

        /// <summary>Sahnede olmayan yer için kodla kurulan yer tutucu (yalnızca renk; görsel yolu yok).</summary>
        internal void Configure(YardPlace id, Color color)
        {
            place = id;
            placeholder = color;
            Apply();
        }

        public void SetLabel(string text)
        {
            if (_label != null)
            {
                _label.text = text;
            }
        }

        private void Apply()
        {
            if (_image != null)
            {
                ArtBox.Apply(_image, sprite, placeholder);
            }
        }

        private void OnValidate() => Apply();
    }
}
