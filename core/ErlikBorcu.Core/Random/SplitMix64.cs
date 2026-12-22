namespace ErlikBorcu.Core.Random
{
    /// <summary>
    /// SplitMix64 (Steele, Lea, Flood 2014). Üreteç olarak değil, karıştırıcı olarak kullanılır:
    /// tohumdan xorshift128+ durumunu türetmek ve alt seed'leri üst seed'den türetmek için.
    /// </summary>
    public static class SplitMix64
    {
        /// <summary>Altın oran sabiti; SplitMix64'ün her adımda duruma eklediği değer.</summary>
        public const ulong Gamma = 0x9E3779B97F4A7C15UL;

        /// <summary>
        /// Durum <paramref name="state"/> iken SplitMix64'ün vereceği çıktı. Birebir (bijektif) bir
        /// eşlemedir: farklı girdi her zaman farklı çıktı verir.
        /// </summary>
        public static ulong Mix(ulong state)
        {
            unchecked
            {
                ulong z = state + Gamma;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>Durumu ilerletip sonraki çıktıyı verir.</summary>
        public static ulong Next(ref ulong state)
        {
            ulong value = Mix(state);
            unchecked
            {
                state += Gamma;
            }

            return value;
        }
    }
}
