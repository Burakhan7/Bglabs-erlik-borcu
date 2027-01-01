namespace ErlikBorcu.Application;

/// <summary>
/// Giriş (F3-04) ayarı, bölüm <c>Intro</c>. <see cref="Enabled"/> varsayılan olarak açıktır: yeni hesabın ilk kuşağı
/// girişle (boş kadro, adım death) açılır. Kapalıyken yeni kuşak girişsiz açılır (giriş bitmiş, temel kadro içerikten),
/// F3-04'ten önceki hesaplar gibi. Kapatmak yalnızca test sunucusunun işidir (giriş dışını sınayan testler hesabı hazır
/// kadroyla açar); staging ve üretimde ayar verilmez.
/// </summary>
public sealed class IntroOptions
{
    public const string Section = "Intro";

    public bool Enabled { get; set; } = true;
}
