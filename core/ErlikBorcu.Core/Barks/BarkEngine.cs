using System;
using System.Collections.Generic;
using System.Text;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Hashing;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Barks
{
    /// <summary>Balonun tonu. Metin aynıdır; dördüncü kademede ("Master", daha alçak sesle) balon sönük gösterilir.</summary>
    public enum BarkTone
    {
        Normal = 0,
        Low = 1,
    }

    /// <summary>
    /// Seçimin bağlamı: Crow'un hitabı (Karalıktan gelen tek bilgi; sayı yok), koşulların baktığı olgular
    /// (<see cref="BarkConditions.FactKeys"/>) ve sunucu saatiyle şimdi.
    /// </summary>
    public sealed class BarkContext
    {
        public BarkContext(CrowAddress address, IReadOnlyDictionary<string, long>? facts, long nowSeconds)
        {
            Address = address;
            Facts = facts ?? new Dictionary<string, long>();
            NowSeconds = nowSeconds;
        }

        public CrowAddress Address { get; }

        public IReadOnlyDictionary<string, long> Facts { get; }

        /// <summary>Sunucu saatiyle Unix saniyesi (bekleme süresi için). Cihaz saati verilmez.</summary>
        public long NowSeconds { get; }
    }

    /// <summary>Seçimin sonucu: satır ya da sessizlik, ton ve yeni geçmiş.</summary>
    public sealed class BarkResult
    {
        internal BarkResult(Bark? line, BarkTone tone, BarkHistory history)
        {
            Line = line;
            Tone = tone;
            History = history;
        }

        /// <summary>null = sessiz: balon görünmez.</summary>
        public Bark? Line { get; }

        public bool IsSilent => Line == null;

        public BarkTone Tone { get; }

        /// <summary>Bu tetiklenmeden sonraki geçmiş (sessiz kalınsa da tetiklenme sayılır).</summary>
        public BarkHistory History { get; }
    }

    /// <summary>
    /// Replik motoru (F3-03). Saf fonksiyondur: aynı satırlar, bağlam, geçmiş ve seed her platformda aynı satırı verir.
    /// <para>Seçim sırası:</para>
    /// <list type="number">
    ///   <item>konuşan ve tetikleyici eşleşir; satış etiketli satır hiçbir zaman verilmez (kural 16);</item>
    ///   <item>hitap eşleşir (hitabı olmayan satır her hitaba uyar);</item>
    ///   <item>koşulların hepsi tutar;</item>
    ///   <item>bekleme süresindekiler çıkar (tetiklenme sayısı ve sunucu saatiyle süre);</item>
    ///   <item>kalanlar arasından ağırlıklı seçim. Aday yoksa sessiz: başka hitabın satırı ya da uydurma satır verilmez.</item>
    /// </list>
    /// <para>Rastgelelik: <c>seçim = H(bark_seed, PICK, tetikleyici_hash, tetiklenme_no)</c>. bark_seed kuşağın günlük yaprağıdır
    /// (<see cref="GenSeed.Bark"/>, sunucu /sync'te verir); tetiklenme_no geçmişten gelir.</para>
    /// </summary>
    public static class BarkEngine
    {
        /// <summary>the Black Crow (sözlük). Şimdilik tek konuşan.</summary>
        public static readonly GlossaryId Crow = new GlossaryId("soz_0003");

        public static BarkAddress AddressOf(CrowAddress address) => address switch
        {
            CrowAddress.Er => BarkAddress.Er,
            CrowAddress.Erlik => BarkAddress.Erlik,
            CrowAddress.Master => BarkAddress.Master,
            CrowAddress.MasterLowVoice => BarkAddress.Master,
            _ => throw new ArgumentOutOfRangeException(nameof(address)),
        };

        public static BarkTone ToneOf(CrowAddress address) => address == CrowAddress.MasterLowVoice ? BarkTone.Low : BarkTone.Normal;

        /// <summary>Crow'un satırını seçer.</summary>
        public static BarkResult SelectCrow(ContentPack pack, string trigger, BarkContext context, BarkHistory history, BarkSeed seed)
        {
            if (pack == null)
            {
                throw new ArgumentNullException(nameof(pack));
            }

            return Select(pack.Barks, Crow, trigger, context, history, seed);
        }

        public static BarkResult Select(IEnumerable<Bark> lines, GlossaryId speaker, string trigger, BarkContext context, BarkHistory history,
            BarkSeed seed)
        {
            if (string.IsNullOrEmpty(trigger))
            {
                throw new ArgumentException("Tetikleyici boş.", nameof(trigger));
            }

            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            history ??= BarkHistory.Empty;
            var fire = history.FiresOf(trigger);
            var candidates = Candidates(lines, speaker, trigger, context, history);
            var tone = ToneOf(context.Address);
            var line = Pick(candidates, seed, trigger, fire);
            return new BarkResult(line, tone, history.After(trigger, line, context.NowSeconds));
        }

        /// <summary>Seçimin 1-4. adımlarından geçen satırlar, kimlik sırasıyla (ağırlığı 0 olanlar dahil).</summary>
        public static IReadOnlyList<Bark> Candidates(IEnumerable<Bark> lines, GlossaryId speaker, string trigger, BarkContext context,
            BarkHistory history)
        {
            if (lines == null)
            {
                throw new ArgumentNullException(nameof(lines));
            }

            history ??= BarkHistory.Empty;
            var address = AddressOf(context.Address);
            var fire = history.FiresOf(trigger);
            var result = new List<Bark>();
            foreach (var line in lines)
            {
                if (line.Speaker.Id != speaker || !string.Equals(line.Trigger, trigger, StringComparison.Ordinal) || line.IsSales)
                {
                    continue;
                }

                if (!line.Conditions.MatchesAddress(address) || !line.Conditions.MatchesFacts(context.Facts))
                {
                    continue;
                }

                if (history.Shown.TryGetValue(line.Id, out var shown) &&
                    (fire - shown.TriggerIndex <= line.CooldownTriggers || context.NowSeconds - shown.AtSeconds < line.CooldownSeconds))
                {
                    continue;
                }

                result.Add(line);
            }

            result.Sort((a, b) => a.Id.CompareTo(b.Id));
            return result;
        }

        /// <summary>Bu tetiklenmenin rastgele üreteci.</summary>
        public static XorShift128Plus RandomFor(BarkSeed seed, string trigger, long fire) =>
            new XorShift128Plus(SeedHash.H(seed.Value, SeedTag.Pick, TriggerKey(trigger), (ulong)fire));

        /// <summary>Tetikleyici adının sabit 64 bitlik anahtarı: UTF-8 SHA-256'nın ilk 8 baytı (büyük uçtan).</summary>
        public static ulong TriggerKey(string trigger)
        {
            var hash = Sha256.Hash(Encoding.UTF8.GetBytes(trigger));
            ulong key = 0;
            for (var i = 0; i < 8; i++)
            {
                key = (key << 8) | hash[i];
            }

            return key;
        }

        private static Bark? Pick(IReadOnlyList<Bark> candidates, BarkSeed seed, string trigger, long fire)
        {
            long total = 0;
            foreach (var line in candidates)
            {
                total += line.Weight;
            }

            if (total <= 0)
            {
                return null;
            }

            if (total > int.MaxValue)
            {
                throw new InvalidOperationException("Adayların toplam ağırlığı çok büyük: " + total);
            }

            var roll = RandomFor(seed, trigger, fire).NextInt((int)total);
            foreach (var line in candidates)
            {
                if (roll < line.Weight)
                {
                    return line;
                }

                roll -= line.Weight;
            }

            throw new InvalidOperationException("Ağırlıklı seçim sonuç vermedi.");
        }
    }
}
