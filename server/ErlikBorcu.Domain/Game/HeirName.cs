using System.Globalization;
using System.Text;

namespace ErlikBorcu.Domain.Game;

/// <summary>
/// Mirasçının adı (ilk kuşağı açan istekte istemciden gelir; Night of Inheritance ekranı F3'te). Kurallar:
/// NFC'ye çevrilir; 2-20 harf uzunluğunda (metin öğesi); harf ve birleşik işaretler, kelimeler arasında tek boşluk,
/// kelime içinde kesme işareti (' ya da ’) ve tire. Rakam, simge, baştaki ya da sondaki boşluk yok.
/// </summary>
public sealed record HeirName
{
    public const int MinLength = 2;
    public const int MaxLength = 20;

    private HeirName(string value) => Value = value;

    public string Value { get; }

    public static bool TryCreate(string? text, out HeirName? name)
    {
        name = null;
        if (string.IsNullOrEmpty(text) || text.Length > 4 * MaxLength)
        {
            return false;
        }

        var value = text.Normalize(NormalizationForm.FormC);
        var length = new StringInfo(value).LengthInTextElements;
        if (length < MinLength || length > MaxLength)
        {
            return false;
        }

        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            var isLetter = char.IsLetter(c) || category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
            if (isLetter)
            {
                continue;
            }

            // Ayraçlar yalnızca iki harfin arasında.
            var between = i > 0 && i < value.Length - 1 && char.IsLetter(value[i - 1]) && char.IsLetter(value[i + 1]);
            if (!between || (c != ' ' && c != '\'' && c != '’' && c != '-'))
            {
                return false;
            }
        }

        name = new HeirName(value);
        return true;
    }

    public override string ToString() => Value;
}
