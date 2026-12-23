using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Anvil
{
    /// <summary>
    /// Kara Örs (Black Anvil): eşya eritme ve reroll ("kaderi dövmek"). Bütün işlemler saftır: girdi eşyayı
    /// değiştirmez, kor bakiyesine ya da Karalığa dokunmaz; sonucu ve olayları döner, uygulamak çağıranın
    /// (sunucunun, F2-05) işidir. Ak Örs aynı kuralları kullanır.
    /// </summary>
    public sealed class BlackAnvil
    {
        /// <summary>
        /// Kanon (Karalık tablosu): "Aynı eşyaya 20'den fazla reroll: +1, eşya başına bir kez." Olay, sayaç bu
        /// değeri aştığı reroll'da (21.) bir kez üretilir.
        /// </summary>
        public const int ExcessiveRerollThreshold = 20;

        private static readonly AffixId[] NoLocks = Array.Empty<AffixId>();

        private readonly ContentPack _pack;
        private readonly AffixPools _affixes;

        public BlackAnvil(ContentPack pack)
        {
            _pack = pack ?? throw new ArgumentNullException(nameof(pack));
            _affixes = new AffixPools(pack);
        }

        // ---- Eritme ----

        /// <summary>Eşyayı eritmenin vereceği kor: eşyanın düştüğü kat ve nadirliği (AnvilBalance).</summary>
        public long MeltValue(ItemInstance item) => AnvilBalance.MeltEmbers(SourceLayer(item).Order, item.Rarity);

        /// <summary>
        /// Eşyayı eritir. Her eşya eritilebilir: Heirloom, set parçası ve okunmamış izli eşya dahil (kararı oyuncu
        /// verir; Örs Kalfası'nın sınırları <see cref="ItemInstance.JourneymanMayMelt"/>'te). Eşya eritmek
        /// Karalığı değiştirmez (Kurgu İncili, Örs Kalfası): olay üretilmez. İzler sonuçta döner; Borç Defteri
        /// ve ata anısı F1-10'da.
        /// </summary>
        public MeltResult Melt(ItemInstance item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            return new MeltResult(item, MeltValue(item));
        }

        // ---- Reroll ----

        /// <summary>Bir sonraki reroll'un kor bedeli.</summary>
        public long RerollCost(ItemInstance item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            return AnvilBalance.RerollCost(item.Rarity);
        }

        /// <summary>
        /// Reroll yeniden çekecek bir şey var mı: nadirliğin affix sayısından kilitliler çıkınca en az bir affix
        /// kalmalı ve yuvanın havuzunda kilitli olmayan en az bir affix bulunmalı. Common'da affix yoktur.
        /// </summary>
        public bool CanReroll(ItemInstance item, IReadOnlyCollection<AffixId>? lockedAffixes = null)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            var locks = Locks(item, lockedAffixes);
            return DrawCount(item, locks) > 0;
        }

        /// <summary>
        /// Eşyanın affix'lerini ve değerlerini yeniden döver; nadirlik, taban eşya, yuva, kimlik, izler ve
        /// Heirloom işareti aynı kalır. Sayaç +1 olur.
        ///
        /// <para>RNG seed türetilmeden verilir; sunucuda
        /// <c>kol.Reroll(item.Id.Value, (ulong)item.RerollCount).CreateRandom()</c>. Sayaç ilerlemedikçe
        /// aynı yaprak aynı sonucu verir: uygulamayı kapatıp açmak sonucu değiştirmez (F2-05).</para>
        ///
        /// <para><paramref name="lockedAffixes"/>: reroll'a karşı kilitli affix'ler (ileride Kırık Kalıp, sezon
        /// nesnesi). Şimdilik hep boş gelir. Kilitli affix değeriyle ve yerinde kalır, havuza girmez; kalan
        /// yerler eşya üretimindeki çekişle (F1-04) sırayla doldurulur.</para>
        /// </summary>
        /// <exception cref="InvalidOperationException">Yeniden çekilecek affix yoksa (<see cref="CanReroll"/>).</exception>
        public RerollResult Reroll(ItemInstance item, XorShift128Plus rng, IReadOnlyCollection<AffixId>? lockedAffixes = null)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            var locks = Locks(item, lockedAffixes);
            var draw = DrawCount(item, locks);
            if (draw <= 0)
            {
                throw new InvalidOperationException($"{item.Id}: yeniden dövülecek affix yok ({item.Rarity}).");
            }

            var drawn = _affixes.Roll(item.Slot, draw, rng, locks);
            var affixes = new List<RolledAffix>(item.Affixes.Count + drawn.Count);
            var next = 0;
            foreach (var old in item.Affixes)
            {
                if (locks.Contains(old.Affix.Id))
                {
                    affixes.Add(old);
                }
                else if (next < drawn.Count)
                {
                    affixes.Add(drawn[next++]);
                }
            }

            while (next < drawn.Count)
            {
                affixes.Add(drawn[next++]);
            }

            var result = item.WithRerolledAffixes(affixes);
            var events = result.RerollCount == ExcessiveRerollThreshold + 1
                ? new[] { new AnvilEvent(AnvilEventKind.ExcessiveReroll, item.Id) }
                : Array.Empty<AnvilEvent>();

            return new RerollResult(item, result, AnvilBalance.RerollCost(item.Rarity), Array.AsReadOnly(events));
        }

        private int DrawCount(ItemInstance item, HashSet<AffixId> locks)
        {
            var wanted = ItemBalance.AffixCount(item.Rarity) - locks.Count;
            return Math.Min(wanted, _affixes.Available(item.Slot, locks));
        }

        private static HashSet<AffixId> Locks(ItemInstance item, IReadOnlyCollection<AffixId>? lockedAffixes)
        {
            var locks = new HashSet<AffixId>(lockedAffixes ?? NoLocks);
            if (lockedAffixes != null && locks.Count != lockedAffixes.Count)
            {
                throw new ArgumentException("Kilitli affix listesinde tekrar var.", nameof(lockedAffixes));
            }

            foreach (var id in locks)
            {
                var found = false;
                foreach (var affix in item.Affixes)
                {
                    found |= affix.Affix.Id == id;
                }

                if (!found)
                {
                    throw new ArgumentException($"{id} bu eşyada yok, kilitlenemez.", nameof(lockedAffixes));
                }
            }

            return locks;
        }

        private Layer SourceLayer(ItemInstance item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            if (!_pack.TryGetLayer(item.SourceLayer, out var layer))
            {
                throw new ArgumentException($"{item.SourceLayer} bu içerik paketinin katı değil.", nameof(item));
            }

            return layer;
        }
    }

    /// <summary>Eritmenin sonucu: eşya yok olur, kor verilir. Girdi eşya değişmez; envanterden çıkarmak çağıranın işi.</summary>
    public sealed class MeltResult
    {
        internal MeltResult(ItemInstance item, long embers)
        {
            Item = item;
            Embers = embers;
        }

        /// <summary>Eritilen eşya (izleri Borç Defteri için, F1-10).</summary>
        public ItemInstance Item { get; }

        public ItemInstanceId ItemId => Item.Id;

        /// <summary>Verilen kor.</summary>
        public long Embers { get; }

        /// <summary>Eritilen eşya her zaman yok olur.</summary>
        public bool ItemDestroyed => true;
    }

    /// <summary>Reroll'un sonucu: yeni eşya, ödenecek kor ve (varsa) Karalık olayı. Blackening burada uygulanmaz.</summary>
    public sealed class RerollResult
    {
        internal RerollResult(ItemInstance before, ItemInstance item, long cost, IReadOnlyList<AnvilEvent> events)
        {
            Before = before;
            Item = item;
            Cost = cost;
            Events = events;
        }

        public ItemInstance Before { get; }

        /// <summary>Yeniden dövülmüş eşya; <see cref="ItemInstance.RerollCount"/> bir fazladır.</summary>
        public ItemInstance Item { get; }

        /// <summary>Bu reroll'un kor bedeli.</summary>
        public long Cost { get; }

        /// <summary>En fazla bir olay: 21. reroll'da <see cref="AnvilEventKind.ExcessiveReroll"/>.</summary>
        public IReadOnlyList<AnvilEvent> Events { get; }
    }

    public enum AnvilEventKind
    {
        /// <summary>Aynı eşyaya 20'den fazla reroll (kanon: +1 Karalık, eşya başına bir kez; delta F1-10'da).</summary>
        ExcessiveReroll = 0,
    }

    /// <summary>Örsün ürettiği, Karalık hesaplayıcısına (F1-10) gidecek olay.</summary>
    public readonly struct AnvilEvent : IEquatable<AnvilEvent>
    {
        public AnvilEvent(AnvilEventKind kind, ItemInstanceId item)
        {
            Kind = kind;
            Item = item;
        }

        public AnvilEventKind Kind { get; }

        public ItemInstanceId Item { get; }

        public bool Equals(AnvilEvent other) => Kind == other.Kind && Item == other.Item;

        public override bool Equals(object? obj) => obj is AnvilEvent other && Equals(other);

        public override int GetHashCode() => (int)Kind * 31 + Item.GetHashCode();

        public override string ToString() => $"{Kind}({Item})";
    }
}
