using System;

namespace ErlikBorcu.Core.Anvil
{
    /// <summary>
    /// Bir kuşak boyunca yapılan toplam reroll (kanon: generation_stats). Değişmezdir; her reroll yeni bir
    /// örnek döner. Yeni kuşak <see cref="Empty"/> ile başlar.
    ///
    /// <para>Kanon (Kuşak Değişimi, eski Erlik tablosu): kuşak boyunca 500'den fazla reroll yapan Erlik,
    /// Kat 4'e iner. Burada yalnızca sorgu var; eski Erlik'in katını seçen mantık ileride.</para>
    /// </summary>
    public sealed class GenerationRerolls : IEquatable<GenerationRerolls>
    {
        /// <summary>Kanondaki sınır: bunu aşan kuşak (501. reroll ve sonrası) Kat 4'e iner.</summary>
        public const long FatesmithThreshold = 500;

        public static readonly GenerationRerolls Empty = new GenerationRerolls(0);

        private GenerationRerolls(long total)
        {
            Total = total;
        }

        public long Total { get; }

        /// <summary>Toplam 500'ü aştı mı (eski Erlik Kat 4'e, Kader Demircisi'nin katına iner).</summary>
        public bool ExceedsFatesmithThreshold => Total > FatesmithThreshold;

        /// <summary>Kayıtlı bir sayıdan (sunucudaki generation_stats) kurar.</summary>
        public static GenerationRerolls FromTotal(long total)
        {
            if (total < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(total), "Reroll sayısı negatif olamaz.");
            }

            return total == 0 ? Empty : new GenerationRerolls(total);
        }

        /// <summary>Bir reroll'u sayar.</summary>
        public GenerationRerolls Record(RerollResult reroll)
        {
            if (reroll == null)
            {
                throw new ArgumentNullException(nameof(reroll));
            }

            return new GenerationRerolls(checked(Total + 1));
        }

        public bool Equals(GenerationRerolls? other) => other != null && Total == other.Total;

        public override bool Equals(object? obj) => Equals(obj as GenerationRerolls);

        public override int GetHashCode() => Total.GetHashCode();

        public override string ToString() => $"GenerationRerolls({Total})";
    }
}
