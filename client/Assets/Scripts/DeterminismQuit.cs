using UnityEngine;

namespace ErlikBorcu.Client
{
    /// <summary>Başsız determinizm koşusundan sonra oyuncuyu ilk karede verilen çıkış koduyla kapatır.</summary>
    public sealed class DeterminismQuit : MonoBehaviour
    {
        public int ExitCode { get; set; }

        private void Update()
        {
            enabled = false;
            Application.Quit(ExitCode);
        }
    }
}
