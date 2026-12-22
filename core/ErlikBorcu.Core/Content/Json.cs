using System;
using System.Collections.Generic;
using System.Text;

namespace ErlikBorcu.Core.Content
{
    internal enum JsonKind
    {
        Object,
        Array,
        String,
        Integer,
        True,
        False,
        Null,
    }

    /// <summary>Ayrıştırılmış JSON değeri. Nesne üyeleri yazıldıkları sırayla tutulur.</summary>
    internal sealed class JsonValue
    {
        private readonly Dictionary<string, JsonValue>? _lookup;

        private JsonValue(JsonKind kind, int line, int column, string? text = null, long integer = 0,
            List<JsonValue>? items = null, List<KeyValuePair<string, JsonValue>>? members = null)
        {
            Kind = kind;
            Line = line;
            Column = column;
            Text = text;
            Integer = integer;
            Items = items;
            Members = members;
            if (members != null)
            {
                _lookup = new Dictionary<string, JsonValue>(StringComparer.Ordinal);
                foreach (var member in members)
                {
                    _lookup.Add(member.Key, member.Value);
                }
            }
        }

        public JsonKind Kind { get; }

        public int Line { get; }

        public int Column { get; }

        public string? Text { get; }

        public long Integer { get; }

        public List<JsonValue>? Items { get; }

        public List<KeyValuePair<string, JsonValue>>? Members { get; }

        public bool TryGet(string key, out JsonValue value)
        {
            if (_lookup != null && _lookup.TryGetValue(key, out var found))
            {
                value = found;
                return true;
            }

            value = null!;
            return false;
        }

        public string Where => $"{Line}:{Column}";

        internal static JsonValue Object(int line, int column, List<KeyValuePair<string, JsonValue>> members) =>
            new JsonValue(JsonKind.Object, line, column, members: members);

        internal static JsonValue Array(int line, int column, List<JsonValue> items) =>
            new JsonValue(JsonKind.Array, line, column, items: items);

        internal static JsonValue String(int line, int column, string text) =>
            new JsonValue(JsonKind.String, line, column, text: text);

        internal static JsonValue Number(int line, int column, long value) =>
            new JsonValue(JsonKind.Integer, line, column, integer: value);

        internal static JsonValue Literal(JsonKind kind, int line, int column) => new JsonValue(kind, line, column);
    }

    /// <summary>
    /// Elle yazılmış, yansımasız JSON okuyucu (RFC 8259). IL2CPP'de kod kırpma ya da yansıma sorunu çıkarmaz ve
    /// Core'a dış bağımlılık eklemez. Sayılar yalnızca tamsayıdır: kesir ya da üs içeren sayı hatadır (Core'da
    /// kayan nokta yok). Yinelenen anahtar hatadır.
    /// </summary>
    internal sealed class JsonReader
    {
        private const int MaxDepth = 64;

        private readonly string _s;
        private int _pos;
        private int _line = 1;
        private int _lineStart;

        private JsonReader(string text)
        {
            _s = text;
        }

        public static JsonValue Parse(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            var reader = new JsonReader(text);
            if (reader._s.Length > 0 && reader._s[0] == '\uFEFF')
            {
                reader._pos = 1;
                reader._lineStart = 1;
            }

            reader.SkipWhitespace();
            var value = reader.ReadValue(0);
            reader.SkipWhitespace();
            if (reader._pos != reader._s.Length)
            {
                throw reader.Error("değerden sonra fazladan içerik");
            }

            return value;
        }

        private int Column => _pos - _lineStart + 1;

        private ContentPackException Error(string message) =>
            new ContentPackException($"JSON {_line}:{Column}: {message}.");

        private JsonValue ReadValue(int depth)
        {
            if (depth > MaxDepth)
            {
                throw Error("iç içe geçme çok derin");
            }

            if (_pos >= _s.Length)
            {
                throw Error("beklenmeyen dosya sonu");
            }

            var c = _s[_pos];
            switch (c)
            {
                case '{':
                    return ReadObject(depth);
                case '[':
                    return ReadArray(depth);
                case '"':
                {
                    int line = _line, column = Column;
                    return JsonValue.String(line, column, ReadString());
                }

                case 't':
                    return ReadLiteral("true", JsonKind.True);
                case 'f':
                    return ReadLiteral("false", JsonKind.False);
                case 'n':
                    return ReadLiteral("null", JsonKind.Null);
                default:
                    if (c == '-' || (c >= '0' && c <= '9'))
                    {
                        return ReadNumber();
                    }

                    throw Error($"beklenmeyen karakter '{c}'");
            }
        }

        private JsonValue ReadObject(int depth)
        {
            int line = _line, column = Column;
            _pos++; // {
            var members = new List<KeyValuePair<string, JsonValue>>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            SkipWhitespace();
            if (Peek() == '}')
            {
                _pos++;
                return JsonValue.Object(line, column, members);
            }

            while (true)
            {
                SkipWhitespace();
                if (Peek() != '"')
                {
                    throw Error("anahtar bekleniyordu");
                }

                var key = ReadString();
                if (!seen.Add(key))
                {
                    throw Error($"yinelenen anahtar \"{key}\"");
                }

                SkipWhitespace();
                Expect(':');
                SkipWhitespace();
                members.Add(new KeyValuePair<string, JsonValue>(key, ReadValue(depth + 1)));
                SkipWhitespace();
                var next = Peek();
                _pos++;
                if (next == '}')
                {
                    return JsonValue.Object(line, column, members);
                }

                if (next != ',')
                {
                    _pos--;
                    throw Error("',' ya da '}' bekleniyordu");
                }
            }
        }

        private JsonValue ReadArray(int depth)
        {
            int line = _line, column = Column;
            _pos++; // [
            var items = new List<JsonValue>();
            SkipWhitespace();
            if (Peek() == ']')
            {
                _pos++;
                return JsonValue.Array(line, column, items);
            }

            while (true)
            {
                SkipWhitespace();
                items.Add(ReadValue(depth + 1));
                SkipWhitespace();
                var next = Peek();
                _pos++;
                if (next == ']')
                {
                    return JsonValue.Array(line, column, items);
                }

                if (next != ',')
                {
                    _pos--;
                    throw Error("',' ya da ']' bekleniyordu");
                }
            }
        }

        private string ReadString()
        {
            _pos++; // "
            var sb = new StringBuilder();
            while (true)
            {
                if (_pos >= _s.Length)
                {
                    throw Error("kapanmamış metin");
                }

                var c = _s[_pos++];
                if (c == '"')
                {
                    return sb.ToString();
                }

                if (c < 0x20)
                {
                    _pos--;
                    throw Error("metinde kaçışsız denetim karakteri");
                }

                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }

                if (_pos >= _s.Length)
                {
                    throw Error("kapanmamış metin");
                }

                var e = _s[_pos++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        var unit = ReadHex4();
                        if (char.IsHighSurrogate(unit))
                        {
                            if (_pos + 1 < _s.Length && _s[_pos] == '\\' && _s[_pos + 1] == 'u')
                            {
                                _pos += 2;
                                var low = ReadHex4();
                                if (!char.IsLowSurrogate(low))
                                {
                                    throw Error("geçersiz UTF-16 vekil çifti");
                                }

                                sb.Append(unit).Append(low);
                                break;
                            }

                            throw Error("eşsiz UTF-16 vekili");
                        }

                        if (char.IsLowSurrogate(unit))
                        {
                            throw Error("eşsiz UTF-16 vekili");
                        }

                        sb.Append(unit);
                        break;
                    default:
                        _pos--;
                        throw Error($"geçersiz kaçış '\\{e}'");
                }
            }
        }

        private char ReadHex4()
        {
            if (_pos + 4 > _s.Length)
            {
                throw Error("eksik \\u kaçışı");
            }

            var value = 0;
            for (var i = 0; i < 4; i++)
            {
                var h = _s[_pos++];
                int digit;
                if (h >= '0' && h <= '9')
                {
                    digit = h - '0';
                }
                else if (h >= 'a' && h <= 'f')
                {
                    digit = h - 'a' + 10;
                }
                else if (h >= 'A' && h <= 'F')
                {
                    digit = h - 'A' + 10;
                }
                else
                {
                    _pos--;
                    throw Error("geçersiz \\u kaçışı");
                }

                value = (value << 4) | digit;
            }

            return (char)value;
        }

        private JsonValue ReadNumber()
        {
            int line = _line, column = Column;
            var negative = false;
            if (_s[_pos] == '-')
            {
                negative = true;
                _pos++;
            }

            if (_pos >= _s.Length || _s[_pos] < '0' || _s[_pos] > '9')
            {
                throw Error("sayı bekleniyordu");
            }

            if (_s[_pos] == '0' && _pos + 1 < _s.Length && _s[_pos + 1] >= '0' && _s[_pos + 1] <= '9')
            {
                throw Error("sayıda baştaki sıfır");
            }

            // Büyüklük negatif tarafta biriktirilir: long.MinValue de okunabilir.
            long value = 0;
            while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9')
            {
                var digit = _s[_pos] - '0';
                if (value < (long.MinValue + digit) / 10)
                {
                    throw Error("sayı 64 bite sığmıyor");
                }

                value = value * 10 - digit;
                _pos++;
            }

            if (_pos < _s.Length && (_s[_pos] == '.' || _s[_pos] == 'e' || _s[_pos] == 'E'))
            {
                throw Error("kesirli sayılar desteklenmez");
            }

            if (!negative)
            {
                if (value == long.MinValue)
                {
                    throw Error("sayı 64 bite sığmıyor");
                }

                value = -value;
            }

            return JsonValue.Number(line, column, value);
        }

        private JsonValue ReadLiteral(string word, JsonKind kind)
        {
            int line = _line, column = Column;
            if (string.CompareOrdinal(_s, _pos, word, 0, word.Length) != 0)
            {
                throw Error($"beklenmeyen karakter '{_s[_pos]}'");
            }

            _pos += word.Length;
            return JsonValue.Literal(kind, line, column);
        }

        private char Peek()
        {
            if (_pos >= _s.Length)
            {
                throw Error("beklenmeyen dosya sonu");
            }

            return _s[_pos];
        }

        private void Expect(char c)
        {
            if (Peek() != c)
            {
                throw Error($"'{c}' bekleniyordu");
            }

            _pos++;
        }

        private void SkipWhitespace()
        {
            while (_pos < _s.Length)
            {
                var c = _s[_pos];
                if (c == '\n')
                {
                    _pos++;
                    _line++;
                    _lineStart = _pos;
                }
                else if (c == ' ' || c == '\t' || c == '\r')
                {
                    _pos++;
                }
                else
                {
                    return;
                }
            }
        }
    }
}
