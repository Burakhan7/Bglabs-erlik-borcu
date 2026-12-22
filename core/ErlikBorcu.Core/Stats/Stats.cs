using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Numerics;

namespace ErlikBorcu.Core.Stats
{
    /// <summary>
    /// Stat türleri. F0-06 tablolarındaki affix rolleri: hasar → Damage, dayaniklilik → Toughness, hiz → Speed.
    /// Kesin liste F1-04'te belirlenir. Sayısal değerler kayıtlı veride kullanılabilir: değiştirilmez, yeni
    /// stat sona eklenir.
    /// </summary>
    public enum StatType
    {
        Damage = 0,
        Toughness = 1,
        Speed = 2,
    }

    /// <summary>Değiştirici türü; uygulanma sırası da budur: önce Flat, sonra Percent, sonra Multiplier.</summary>
    public enum ModifierKind
    {
        /// <summary>Düz ekleme: değer stata eklenir.</summary>
        Flat = 0,

        /// <summary>Yüzde: değer kesir olarak verilir (0.15 = %15). Bütün yüzdeler toplanıp bir kez uygulanır.</summary>
        Percent = 1,

        /// <summary>Çarpan: değer çarpandır (1.2 = ×1.2). Çarpanlar tek tek, sırayla uygulanır.</summary>
        Multiplier = 2,
    }

    /// <summary>Bir stata uygulanan tek değiştirici.</summary>
    public readonly struct StatModifier : IEquatable<StatModifier>
    {
        public StatModifier(StatType stat, ModifierKind kind, Fixed value)
        {
            Stat = stat;
            Kind = kind;
            Value = value;
        }

        public StatType Stat { get; }

        public ModifierKind Kind { get; }

        public Fixed Value { get; }

        public static StatModifier Flat(StatType stat, Fixed amount) => new StatModifier(stat, ModifierKind.Flat, amount);

        /// <param name="fraction">Kesir: 0.15 = %15. Yüzde puanından: <c>Fixed.FromPercent(15)</c>.</param>
        public static StatModifier Percent(StatType stat, Fixed fraction) => new StatModifier(stat, ModifierKind.Percent, fraction);

        /// <param name="factor">Çarpan: 1.2 = ×1.2.</param>
        public static StatModifier Multiplier(StatType stat, Fixed factor) => new StatModifier(stat, ModifierKind.Multiplier, factor);

        public bool Equals(StatModifier other) => Stat == other.Stat && Kind == other.Kind && Value == other.Value;

        public override bool Equals(object? obj) => obj is StatModifier other && Equals(other);

        public override int GetHashCode() => ((int)Stat * 31 + (int)Kind) * 31 + Value.GetHashCode();

        public override string ToString() => $"{Stat} {Kind} {Value}";
    }

    /// <summary>
    /// Stat hesabı. Sıra sabittir ve değiştiricilerin geliş sırasından bağımsızdır:
    /// <list type="number">
    /// <item>sonuç = taban + bütün Flat'lerin toplamı (kesin);</item>
    /// <item>sonuç = sonuç × (1 + bütün Percent'lerin toplamı), bir kez, yuvarlanarak;</item>
    /// <item>her Multiplier için sonuç = sonuç × çarpan, her adımda yuvarlanarak.</item>
    /// </list>
    /// Yuvarlama <see cref="Fixed"/>'in tek kuralıdır (yarımda sıfırdan uzağa). Her adımda yuvarlandığı için
    /// çarpanların sırası sonucu değiştirebilirdi; bu yüzden çarpanlar her zaman ham değere göre küçükten
    /// büyüğe sıralanıp uygulanır. Toplamlar da aynı sırayla yapılır, böylece taşma olursa da geliş sırasından
    /// bağımsız olur. Sonuç kırpılmaz: negatif ya da sıfır olabilir (sınırlar stati kullanan kurala aittir).
    /// </summary>
    public static class StatCalculator
    {
        /// <summary><paramref name="stat"/> için sonuç; listedeki başka statlara ait değiştiriciler yok sayılır.</summary>
        public static Fixed Compute(StatType stat, Fixed baseValue, IEnumerable<StatModifier> modifiers)
        {
            if (modifiers == null)
            {
                throw new ArgumentNullException(nameof(modifiers));
            }

            var flats = new List<Fixed>();
            var percents = new List<Fixed>();
            var multipliers = new List<Fixed>();
            foreach (var modifier in modifiers)
            {
                if (modifier.Stat != stat)
                {
                    continue;
                }

                switch (modifier.Kind)
                {
                    case ModifierKind.Flat:
                        flats.Add(modifier.Value);
                        break;
                    case ModifierKind.Percent:
                        percents.Add(modifier.Value);
                        break;
                    case ModifierKind.Multiplier:
                        multipliers.Add(modifier.Value);
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(modifiers), modifier.Kind, "Bilinmeyen değiştirici türü.");
                }
            }

            flats.Sort();
            percents.Sort();
            multipliers.Sort();

            var value = baseValue;
            foreach (var flat in flats)
            {
                value += flat;
            }

            if (percents.Count > 0)
            {
                var percentTotal = Fixed.Zero;
                foreach (var percent in percents)
                {
                    percentTotal += percent;
                }

                value *= Fixed.One + percentTotal;
            }

            foreach (var multiplier in multipliers)
            {
                value *= multiplier;
            }

            return value;
        }
    }
}
