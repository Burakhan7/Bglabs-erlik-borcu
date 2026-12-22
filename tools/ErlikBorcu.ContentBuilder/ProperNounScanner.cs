using System.Text;
using System.Text.RegularExpressions;

namespace ErlikBorcu.ContentBuilder;

/// <summary>
/// Metinde sözlükte olmayan özel ad adaylarını bulur.
///
/// 1. Sözlük terimleri ve muaf sözcükler metinden silinir (en uzunu önce; "Goldblack’s" gibi ekli biçimler de).
/// 2. Kalan sözcüklerden büyük harfle başlayanlar aday olur; ancak cümle başındaki sözcük aday sayılmaz,
///    çünkü Türkçede cümle başı büyük harfle yazılır. Üç istisna, cümle başında da aday sayılır: kesme
///    işaretiyle ek almışsa ("Ötüken’de"), ardından sayı geliyorsa ("Kat 1’in") ya da çok sözcüklü bir
///    sözlük teriminin parçasıysa ("Sage", "Crow").
/// 3. Yan yana adaylar tek öbek olarak raporlanır.
/// </summary>
public sealed class ProperNounScanner
{
    private const char Mask = '\u0001';
    private static readonly Regex Placeholder = new(@"\{[^}]*\}", RegexOptions.CultureInvariant);

    private readonly string[] _known;
    private readonly HashSet<string> _termParts;

    public ProperNounScanner(IEnumerable<string> glossaryTerms, IEnumerable<string> exemptions)
    {
        var terms = glossaryTerms.Where(t => t.Length > 0).Distinct().ToArray();
        _known = terms.Concat(exemptions.Where(e => e.Length > 0))
            .Distinct()
            .OrderByDescending(t => t.Length)
            .ToArray();
        _termParts = terms
            .SelectMany(t => t.Split(' '))
            .Where(w => w.Length > 1 && char.IsUpper(w[0]))
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>"Eski Türkçe adı: X." notunu tanımın sonundan çıkarır; X denetlenmez.</summary>
    public static string StripOldNameNote(string definition) =>
        Regex.Replace(definition, @"\s*Eski Türkçe adı:[^.]*\.\s*$", "", RegexOptions.CultureInvariant);

    public List<string> FindUnknown(string text)
    {
        var buffer = new StringBuilder(Placeholder.Replace(text, m => new string(Mask, m.Length)));
        foreach (var term in _known)
        {
            MaskAll(buffer, term);
            // Cümle başında "the" büyük harfle yazılabilir: "The Black Crow".
            if (char.IsLower(term[0]))
            {
                MaskAll(buffer, char.ToUpperInvariant(term[0]) + term[1..]);
            }
        }

        var s = buffer.ToString();
        var found = new List<string>();
        var phrase = new List<string>();
        var phraseEnd = -1;
        var i = 0;
        while (i < s.Length)
        {
            if (!char.IsLetter(s[i]))
            {
                i++;
                continue;
            }

            var start = i;
            while (i < s.Length && (char.IsLetter(s[i]) || (s[i] == '-' && i + 1 < s.Length && char.IsLetter(s[i + 1]))))
            {
                i++;
            }

            var word = s[start..i];
            var afterApostrophe = start > 0 && IsApostrophe(s[start - 1]);
            if (afterApostrophe || !char.IsUpper(word[0]))
            {
                Flush();
                continue;
            }

            var hasSuffix = i + 1 < s.Length && IsApostrophe(s[i]) && char.IsLetter(s[i + 1]);
            var numbered = i + 1 < s.Length && s[i] == ' ' && char.IsDigit(s[i + 1]);
            var candidate = !IsSentenceStart(s, start) || hasSuffix || numbered || _termParts.Contains(word);
            if (!candidate)
            {
                Flush();
                continue;
            }

            if (phrase.Count > 0 && (start - phraseEnd != 1 || s[phraseEnd] != ' '))
            {
                Flush();
            }

            phrase.Add(word);
            phraseEnd = i;
        }

        Flush();
        return found;

        void Flush()
        {
            if (phrase.Count > 0)
            {
                found.Add(string.Join(" ", phrase));
                phrase.Clear();
            }
        }
    }

    private static bool IsApostrophe(char c) => c is '\'' or '’';

    private static bool IsSentenceStart(string s, int index)
    {
        for (var j = index - 1; j >= 0; j--)
        {
            var c = s[j];
            if (c is ' ' or '\t' or '"' or '“' or '”' or '«' or '(')
            {
                continue;
            }

            return c is '.' or '!' or '?' or '…' or '\n';
        }

        return true;
    }

    private static void MaskAll(StringBuilder buffer, string term)
    {
        var s = buffer.ToString();
        var from = 0;
        while ((from = s.IndexOf(term, from, StringComparison.Ordinal)) >= 0)
        {
            var end = from + term.Length;
            var before = from == 0 || !char.IsLetterOrDigit(s[from - 1]);
            var after = end == s.Length || !char.IsLetterOrDigit(s[end]);
            if (before && after)
            {
                for (var k = from; k < end; k++)
                {
                    buffer[k] = Mask;
                }
            }

            from = end;
        }
    }
}
