using System;
using System.Collections.Generic;
using System.Globalization;

namespace ErlikBorcu.Core.Barks
{
    /// <summary>Satırın hitabı (<c>kosul</c>'daki <c>hitap==…</c>). Hitabı olmayan satır her hitaba uyar ("any").</summary>
    public enum BarkAddress
    {
        Er = 0,
        Erlik = 1,
        Master = 2,
    }

    public enum BarkOperator
    {
        Equal = 0,
        NotEqual = 1,
        GreaterOrEqual = 2,
        LessOrEqual = 3,
        Greater = 4,
        Less = 5,
    }

    /// <summary>Koşulun bir parçası: <c>anahtar işlem tamsayı</c> (ör. <c>reroll_sayisi&gt;=3</c>).</summary>
    public sealed class BarkClause
    {
        internal BarkClause(string key, BarkOperator op, long value)
        {
            Key = key;
            Operator = op;
            Value = value;
        }

        public string Key { get; }

        public BarkOperator Operator { get; }

        public long Value { get; }

        /// <summary>Bağlamda anahtar yoksa koşul tutmaz (satır aday olmaz).</summary>
        public bool Holds(IReadOnlyDictionary<string, long> facts)
        {
            if (facts == null || !facts.TryGetValue(Key, out var actual))
            {
                return false;
            }

            return Operator switch
            {
                BarkOperator.Equal => actual == Value,
                BarkOperator.NotEqual => actual != Value,
                BarkOperator.GreaterOrEqual => actual >= Value,
                BarkOperator.LessOrEqual => actual <= Value,
                BarkOperator.Greater => actual > Value,
                BarkOperator.Less => actual < Value,
                _ => false,
            };
        }
    }

    /// <summary>
    /// Bir satırın <c>kosul</c> sütunu, ayrıştırılmış hali: hitap (yoksa her hitap) ve bağlam koşulları (hepsi tutmalı).
    /// Karalık sayısı koşul olamaz; bilinen anahtarlar <see cref="BarkConditions.FactKeys"/>'tedir.
    /// </summary>
    public sealed class BarkCondition
    {
        internal BarkCondition(BarkAddress? address, IReadOnlyList<BarkClause> clauses)
        {
            Address = address;
            Clauses = clauses;
        }

        /// <summary>Her zaman tutan koşul (boş <c>kosul</c>).</summary>
        public static BarkCondition Always { get; } = new BarkCondition(null, Array.Empty<BarkClause>());

        /// <summary>null = her hitaba uyar.</summary>
        public BarkAddress? Address { get; }

        public IReadOnlyList<BarkClause> Clauses { get; }

        public bool MatchesAddress(BarkAddress address) => Address == null || Address == address;

        public bool MatchesFacts(IReadOnlyDictionary<string, long> facts)
        {
            foreach (var clause in Clauses)
            {
                if (!clause.Holds(facts))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// <c>kosul</c> sözdizimi: <c>&amp;</c> ile ayrılmış parçalar; her parça <c>anahtar işlem değer</c>. İşlemler <c>==</c>,
    /// <c>!=</c>, <c>&gt;=</c>, <c>&lt;=</c>, <c>&gt;</c>, <c>&lt;</c>. Hitap yalnızca <c>hitap==er|erlik|master</c> biçimindedir
    /// ve en fazla bir kez geçer; diğer anahtarlar tamsayıyla karşılaştırılır. Boşluklar yok sayılır.
    /// Örnek: <c>hitap==erlik &amp; reroll_sayisi&gt;=3</c>.
    /// </summary>
    public static class BarkConditions
    {
        public const string AddressKey = "hitap";

        /// <summary>Katın sırası (1-9).</summary>
        public const string Layer = "kat";

        /// <summary>Derin sefer mi: 1 ya da 0.</summary>
        public const string Deep = "derin";

        /// <summary>Eşyanın bu kuşaktaki reroll sayısı.</summary>
        public const string Rerolls = "reroll_sayisi";

        /// <summary>Dönen takımda yaralı kahraman sayısı.</summary>
        public const string Wounded = "yarali_sayisi";

        /// <summary>Dönmeyen (düşen) kahraman sayısı.</summary>
        public const string Fallen = "olu_sayisi";

        /// <summary>Kuşağın kaçıncı inişi (1 = ilk).</summary>
        public const string Descents = "inis_sayisi";

        /// <summary>Koşullarda kullanılabilen bağlam anahtarları. Yeni anahtar buraya ve bağlamı kuran koda eklenir.</summary>
        // Sıra önemli: statik alanlar yazıldıkları sırayla kurulur.
        private static readonly string[] Keys = { Layer, Deep, Rerolls, Wounded, Fallen, Descents };

        public static readonly IReadOnlyList<string> FactKeys = Array.AsReadOnly(Keys);

        private static readonly string[] Operators = { "==", "!=", ">=", "<=", ">", "<" };

        /// <summary>Ayrıştırır; sözdizimi ya da anahtar yanlışsa <see cref="FormatException"/> (mesajı içerik hatasıdır).</summary>
        public static BarkCondition Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return BarkCondition.Always;
            }

            BarkAddress? address = null;
            var clauses = new List<BarkClause>();
            foreach (var raw in text!.Split('&'))
            {
                var part = raw.Replace(" ", string.Empty);
                if (part.Length == 0)
                {
                    throw new FormatException("boş koşul parçası");
                }

                var (key, op, value) = Split(part);
                if (key == AddressKey)
                {
                    if (op != BarkOperator.Equal)
                    {
                        throw new FormatException("hitap yalnızca == ile seçilir: " + part);
                    }

                    if (address != null)
                    {
                        throw new FormatException("hitap bir kez yazılır: " + text);
                    }

                    address = AddressOf(value) ?? throw new FormatException("bilinmeyen hitap \"" + value + "\" (er, erlik, master)");
                    continue;
                }

                if (Array.IndexOf(Keys, key) < 0)
                {
                    throw new FormatException("bilinmeyen koşul anahtarı \"" + key + "\" (" + AddressKey + ", " + string.Join(", ", FactKeys) + ")");
                }

                if (!long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
                {
                    throw new FormatException(key + " tamsayıyla karşılaştırılır: " + part);
                }

                clauses.Add(new BarkClause(key, op, number));
            }

            return new BarkCondition(address, clauses.AsReadOnly());
        }

        /// <summary>"er", "erlik", "master"; başka değer null.</summary>
        public static BarkAddress? AddressOf(string? value) => value switch
        {
            "er" => BarkAddress.Er,
            "erlik" => BarkAddress.Erlik,
            "master" => BarkAddress.Master,
            _ => null,
        };

        private static (string Key, BarkOperator Op, string Value) Split(string part)
        {
            foreach (var symbol in Operators)
            {
                var at = part.IndexOf(symbol, StringComparison.Ordinal);
                if (at > 0 && at + symbol.Length < part.Length)
                {
                    var op = symbol switch
                    {
                        "==" => BarkOperator.Equal,
                        "!=" => BarkOperator.NotEqual,
                        ">=" => BarkOperator.GreaterOrEqual,
                        "<=" => BarkOperator.LessOrEqual,
                        ">" => BarkOperator.Greater,
                        _ => BarkOperator.Less,
                    };
                    return (part.Substring(0, at), op, part.Substring(at + symbol.Length));
                }
            }

            throw new FormatException("koşul \"anahtar işlem değer\" biçiminde değil: " + part);
        }
    }
}
