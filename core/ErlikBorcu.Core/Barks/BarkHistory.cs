using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;

namespace ErlikBorcu.Core.Barks
{
    /// <summary>Bir satırın en son ne zaman gösterildiği.</summary>
    public readonly struct BarkShown : IEquatable<BarkShown>
    {
        public BarkShown(long triggerIndex, long atSeconds)
        {
            TriggerIndex = triggerIndex;
            AtSeconds = atSeconds;
        }

        /// <summary>Kendi tetikleyicisinin kaçıncı tetiklenmesinde gösterildi (0'dan).</summary>
        public long TriggerIndex { get; }

        /// <summary>Gösterildiği an, sunucu saatiyle Unix saniyesi.</summary>
        public long AtSeconds { get; }

        public bool Equals(BarkShown other) => TriggerIndex == other.TriggerIndex && AtSeconds == other.AtSeconds;

        public override bool Equals(object? obj) => obj is BarkShown other && Equals(other);

        public override int GetHashCode() => unchecked((TriggerIndex.GetHashCode() * 397) ^ AtSeconds.GetHashCode());
    }

    /// <summary>
    /// Replik geçmişi: her tetikleyicinin kaç kez tetiklendiği ve her satırın en son gösterilişi. Değişmezdir; her seçim yeni
    /// geçmiş verir. İstemci önbelleğinde saklanır (<see cref="Triggers"/> ve <see cref="Shown"/> ile yazılır, kurucuyla geri
    /// kurulur). Aynı geçmiş ve aynı seed aynı satırı verir.
    /// </summary>
    public sealed class BarkHistory
    {
        private readonly Dictionary<string, long> _triggers;
        private readonly Dictionary<BarkId, BarkShown> _shown;

        public BarkHistory(IEnumerable<KeyValuePair<string, long>> triggers, IEnumerable<KeyValuePair<BarkId, BarkShown>> shown)
        {
            _triggers = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var pair in triggers ?? throw new ArgumentNullException(nameof(triggers)))
            {
                if (string.IsNullOrEmpty(pair.Key) || pair.Value < 0)
                {
                    throw new ArgumentException("Tetikleyici adı boş ya da sayısı eksi olamaz.", nameof(triggers));
                }

                _triggers[pair.Key] = pair.Value;
            }

            _shown = new Dictionary<BarkId, BarkShown>();
            foreach (var pair in shown ?? throw new ArgumentNullException(nameof(shown)))
            {
                _shown[pair.Key] = pair.Value;
            }
        }

        public static BarkHistory Empty { get; } = new BarkHistory(Array.Empty<KeyValuePair<string, long>>(), Array.Empty<KeyValuePair<BarkId, BarkShown>>());

        /// <summary>Tetikleyici başına tetiklenme sayısı.</summary>
        public IReadOnlyDictionary<string, long> Triggers => _triggers;

        /// <summary>Satır başına en son gösteriliş.</summary>
        public IReadOnlyDictionary<BarkId, BarkShown> Shown => _shown;

        /// <summary>Tetikleyici şimdiye kadar kaç kez tetiklendi (bir sonraki tetiklenmenin sırası).</summary>
        public long FiresOf(string trigger) => _triggers.TryGetValue(trigger, out var n) ? n : 0;

        internal BarkHistory After(string trigger, Bark? shown, long atSeconds)
        {
            var index = FiresOf(trigger);
            var triggers = new Dictionary<string, long>(_triggers, StringComparer.Ordinal) { [trigger] = index + 1 };
            var lines = new Dictionary<BarkId, BarkShown>(_shown);
            if (shown != null)
            {
                lines[shown.Id] = new BarkShown(index, atSeconds);
            }

            return new BarkHistory(triggers, lines);
        }
    }
}
