using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;

namespace ErlikBorcu.Core.Lineage
{
    /// <summary>Karalığı değiştiren olaylar (kanon tablosu). Deltalar <see cref="Blackening.DeltaOf"/>'tadır.</summary>
    public enum BlackeningEvent
    {
        /// <summary>Ölen kahramanı eritmek: +4.</summary>
        MeltFallenHero = 0,

        /// <summary>Ölen kahramanı gömmek: −3.</summary>
        BuryFallenHero = 1,

        /// <summary>Kahramana yalan söylemek (derin seferden önce): +2.</summary>
        LieToHero = 2,

        /// <summary>Aynı eşyaya 20'den fazla reroll: +1, eşya başına bir kez (F1-05 ExcessiveReroll).</summary>
        ExcessiveReroll = 3,

        /// <summary>Bir atanın tam setini giymek: +5, set başına bir kez; çıkarınca geri düşmez.</summary>
        FullAncestorSet = 4,

        /// <summary>Kat 3'te kurban vermek: +10.</summary>
        Floor3Sacrifice = 5,

        /// <summary>Kat 3'te kurbanı reddetmek: −10.</summary>
        Floor3Refusal = 6,

        /// <summary>Kat 6'da pazarlığı kabul etmek: +15.</summary>
        Floor6Bargain = 7,

        /// <summary>Bir Karakız hikâyesini tamamlamak (sezon ya da Karakız Arşivi): −5.</summary>
        BlackMaidenStoryCompleted = 8,

        /// <summary>Karakız adını deftere yazmak ("Adı yaz"): −2, ad başına bir kez.</summary>
        WriteTheName = 9,

        /// <summary>Yazılı bir adı anmak ("Adı an"): −2; sonraki kuşaklarda, ad başına kuşakta bir kez.</summary>
        RememberTheName = 10,
    }

    /// <summary>Olayın uygulanıp uygulanmadığı.</summary>
    public enum BlackeningOutcome
    {
        /// <summary>Delta uygulandı (0 ile 100 sınırında sıkıştırılmış olabilir).</summary>
        Applied = 0,

        /// <summary>"Bir kez" kuralı: bu olay bu konu için zaten uygulandı; delta 0.</summary>
        AlreadyApplied = 1,

        /// <summary>Olay henüz geçerli değil (ör. yazılmamış ya da bu kuşakta yazılmış bir adı anmak); delta 0.</summary>
        NotAvailable = 2,
    }

    /// <summary>
    /// Olayın kendisi ve "bir kez" kuralının konusu. Konusu olan olaylar yalnızca kendi fabrika metotlarıyla kurulur.
    /// Karakız'ın kimliği katın kimliğidir: her katın bir Karakız'ı vardır (Kat 9'da Ilgın Kız).
    /// </summary>
    public readonly struct BlackeningOccurrence
    {
        private BlackeningOccurrence(BlackeningEvent kind, string subject)
        {
            Kind = kind;
            Subject = subject;
        }

        public BlackeningEvent Kind { get; }

        /// <summary>"Bir kez" kuralının konusu (eşya, set, kahraman, ad); konusuz olaylarda boş.</summary>
        public string Subject { get; }

        public static BlackeningOccurrence MeltFallenHero(HeroId hero) => new BlackeningOccurrence(BlackeningEvent.MeltFallenHero, hero.Value);

        public static BlackeningOccurrence BuryFallenHero(HeroId hero) => new BlackeningOccurrence(BlackeningEvent.BuryFallenHero, hero.Value);

        public static BlackeningOccurrence LieToHero(HeroId hero) => new BlackeningOccurrence(BlackeningEvent.LieToHero, hero.Value);

        /// <summary>
        /// Aynı eşyaya 20'den fazla reroll. Konu eşyanın kendisidir (<see cref="ItemInstanceId"/>, 16 haneli onaltılık),
        /// taban eşya tipi değil: aynı taban eşyadan iki ayrı eşya ayrı ayrı sayılır (kanon: "eşya başına bir kez").
        /// </summary>
        public static BlackeningOccurrence ExcessiveReroll(ItemInstanceId item) =>
            new BlackeningOccurrence(BlackeningEvent.ExcessiveReroll, item.ToString());

        public static BlackeningOccurrence FullAncestorSet(SetId set) => new BlackeningOccurrence(BlackeningEvent.FullAncestorSet, set.Value);

        public static BlackeningOccurrence Floor3Sacrifice => new BlackeningOccurrence(BlackeningEvent.Floor3Sacrifice, "");

        public static BlackeningOccurrence Floor3Refusal => new BlackeningOccurrence(BlackeningEvent.Floor3Refusal, "");

        public static BlackeningOccurrence Floor6Bargain => new BlackeningOccurrence(BlackeningEvent.Floor6Bargain, "");

        public static BlackeningOccurrence BlackMaidenStoryCompleted(LayerId maiden) =>
            new BlackeningOccurrence(BlackeningEvent.BlackMaidenStoryCompleted, maiden.Value);

        public static BlackeningOccurrence WriteTheName(LayerId maiden) => new BlackeningOccurrence(BlackeningEvent.WriteTheName, maiden.Value);

        public static BlackeningOccurrence RememberTheName(LayerId maiden) => new BlackeningOccurrence(BlackeningEvent.RememberTheName, maiden.Value);

        public override string ToString() => Subject.Length == 0 ? Kind.ToString() : $"{Kind}:{Subject}";
    }

    /// <summary>Kuşak değişiminde mirasçıya bırakılan mektup; yeni kuşağın başlangıç Karalığını belirler (kanon).</summary>
    public enum HeirLetter
    {
        /// <summary>"Borcu öde": 30 (Taç'ta tek metin; Karşı Konmak ve Kırık Örs'te seçilebilir).</summary>
        PayTheDebt = 0,

        /// <summary>"Gerçeği anlat": 10.</summary>
        TellTheTruth = 1,
    }

    /// <summary>
    /// Karalık: 0-100 gizli tamsayı, kuşak başına (kanon). İlk kuşak 20'den başlar. Değişmezdir.
    /// Sayı ve değişim günlüğü <c>internal</c>'dır: yalnızca sunucu (ErlikBorcu.Domain) okur. İstemciye giden hiçbir tip
    /// sayıyı taşımaz; dışarıya yalnızca kademe (<see cref="Tier"/>, <see cref="CrowAddress"/>, <see cref="MirrorFace"/>) çıkar.
    /// "Bir kez" kuralları burada tutulur; aynı olay ikinci kez gelirse delta 0'dır.
    /// </summary>
    public sealed class Blackening
    {
        internal const int MinValue = 0;
        internal const int MaxValue = 100;
        internal const int FirstGenerationStart = 20;

        private readonly int _value;

        // Soy boyunca kalanlar: reroll edilen eşyalar, karar verilmiş ölüler, yazılan adlar (hangi kuşakta), biten hikâyeler.
        private readonly IReadOnlyCollection<string> _rerolledItems;
        private readonly IReadOnlyCollection<string> _decidedFallen;
        private readonly IReadOnlyDictionary<string, int> _writtenNames;
        private readonly IReadOnlyCollection<string> _completedStories;

        // Kuşak başına: giyilen tam setler, anılan adlar, Kat 3 ve Kat 6 seçimleri.
        private readonly IReadOnlyCollection<string> _wornSets;
        private readonly IReadOnlyCollection<string> _rememberedNames;
        private readonly bool _floor3Decided;
        private readonly bool _floor6Decided;

        private Blackening(int generation, int value, IReadOnlyList<BlackeningChange> log, IReadOnlyCollection<string> rerolledItems,
            IReadOnlyCollection<string> decidedFallen, IReadOnlyDictionary<string, int> writtenNames, IReadOnlyCollection<string> completedStories,
            IReadOnlyCollection<string> wornSets, IReadOnlyCollection<string> rememberedNames, bool floor3Decided, bool floor6Decided)
        {
            Generation = generation;
            _value = value;
            Log = log;
            _rerolledItems = rerolledItems;
            _decidedFallen = decidedFallen;
            _writtenNames = writtenNames;
            _completedStories = completedStories;
            _wornSets = wornSets;
            _rememberedNames = rememberedNames;
            _floor3Decided = floor3Decided;
            _floor6Decided = floor6Decided;
        }

        /// <summary>İlk kuşak: Karalık 20.</summary>
        public static Blackening FirstGeneration() => Start(1, FirstGenerationStart, new HashSet<string>(), new HashSet<string>(),
            new Dictionary<string, int>(), new HashSet<string>());

        /// <summary>Kuşak sayısı (ilk kuşak 1).</summary>
        public int Generation { get; }

        /// <summary>Gizli sayı; yalnızca sunucu okur.</summary>
        internal int Value => _value;

        /// <summary>Bu kuşaktaki değişim günlüğü (sunucunun karalik günlüğü tablosu buna dayanır).</summary>
        internal IReadOnlyList<BlackeningChange> Log { get; }

        public BlackeningTier Tier => BlackeningTiers.TierOf(_value);

        public CrowAddress CrowAddress => BlackeningTiers.AddressOf(Tier);

        public MirrorFace MirrorFace => BlackeningTiers.MirrorOf(Tier);

        /// <summary>Adın deftere yazılıp yazılmadığı (soy boyunca kalır).</summary>
        public bool IsNameWritten(LayerId maiden) => _writtenNames.ContainsKey(maiden.Value);

        /// <summary>Olay → kanon deltası.</summary>
        public static int DeltaOf(BlackeningEvent kind) => kind switch
        {
            BlackeningEvent.MeltFallenHero => 4,
            BlackeningEvent.BuryFallenHero => -3,
            BlackeningEvent.LieToHero => 2,
            BlackeningEvent.ExcessiveReroll => 1,
            BlackeningEvent.FullAncestorSet => 5,
            BlackeningEvent.Floor3Sacrifice => 10,
            BlackeningEvent.Floor3Refusal => -10,
            BlackeningEvent.Floor6Bargain => 15,
            BlackeningEvent.BlackMaidenStoryCompleted => -5,
            BlackeningEvent.WriteTheName => -2,
            BlackeningEvent.RememberTheName => -2,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Bilinmeyen Karalık olayı."),
        };

        /// <summary>Olayı uygular. "Bir kez" kuralına takılan ya da henüz geçerli olmayan olay durumu değiştirmez.</summary>
        public Blackening Apply(BlackeningOccurrence occurrence, out BlackeningOutcome outcome)
        {
            var subject = occurrence.Subject ?? throw new ArgumentException("Olay fabrika metoduyla kurulmalı.", nameof(occurrence));
            var rerolled = _rerolledItems;
            var decided = _decidedFallen;
            var written = _writtenNames;
            var stories = _completedStories;
            var worn = _wornSets;
            var remembered = _rememberedNames;
            var floor3 = _floor3Decided;
            var floor6 = _floor6Decided;

            switch (occurrence.Kind)
            {
                case BlackeningEvent.MeltFallenHero:
                case BlackeningEvent.BuryFallenHero:
                    // Bir ölü için tek karar: gömülür ya da eritilir.
                    if (!TryAdd(ref decided, subject))
                    {
                        outcome = BlackeningOutcome.AlreadyApplied;
                        return this;
                    }

                    break;
                case BlackeningEvent.ExcessiveReroll:
                    if (!TryAdd(ref rerolled, subject))
                    {
                        outcome = BlackeningOutcome.AlreadyApplied;
                        return this;
                    }

                    break;
                case BlackeningEvent.FullAncestorSet:
                    if (!TryAdd(ref worn, subject))
                    {
                        outcome = BlackeningOutcome.AlreadyApplied;
                        return this;
                    }

                    break;
                case BlackeningEvent.Floor3Sacrifice:
                case BlackeningEvent.Floor3Refusal:
                    if (floor3)
                    {
                        outcome = BlackeningOutcome.AlreadyApplied;
                        return this;
                    }

                    floor3 = true;
                    break;
                case BlackeningEvent.Floor6Bargain:
                    if (floor6)
                    {
                        outcome = BlackeningOutcome.AlreadyApplied;
                        return this;
                    }

                    floor6 = true;
                    break;
                case BlackeningEvent.BlackMaidenStoryCompleted:
                    if (!TryAdd(ref stories, subject))
                    {
                        outcome = BlackeningOutcome.AlreadyApplied;
                        return this;
                    }

                    break;
                case BlackeningEvent.WriteTheName:
                    if (written.ContainsKey(subject))
                    {
                        outcome = BlackeningOutcome.AlreadyApplied;
                        return this;
                    }

                    var copy = new Dictionary<string, int>(StringComparer.Ordinal);
                    foreach (var pair in written)
                    {
                        copy.Add(pair.Key, pair.Value);
                    }

                    copy.Add(subject, Generation);
                    written = copy;
                    break;
                case BlackeningEvent.RememberTheName:
                    // Yalnızca önceki bir kuşakta yazılmış ad anılır; ad başına kuşakta bir kez.
                    if (!written.TryGetValue(subject, out var writtenIn) || writtenIn >= Generation)
                    {
                        outcome = BlackeningOutcome.NotAvailable;
                        return this;
                    }

                    if (!TryAdd(ref remembered, subject))
                    {
                        outcome = BlackeningOutcome.AlreadyApplied;
                        return this;
                    }

                    break;
                case BlackeningEvent.LieToHero:
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(occurrence), occurrence.Kind, "Bilinmeyen Karalık olayı.");
            }

            var delta = DeltaOf(occurrence.Kind);
            var after = Math.Max(MinValue, Math.Min(MaxValue, _value + delta));
            var log = new List<BlackeningChange>(Log) { new BlackeningChange(Generation, occurrence, delta, _value, after) };
            outcome = BlackeningOutcome.Applied;
            return new Blackening(Generation, after, log.AsReadOnly(), rerolled, decided, written, stories, worn, remembered, floor3, floor6);
        }

        /// <summary>
        /// Kuşak değişimi: yeni kuşak mektuba göre 30 ya da 10 Karalıkla başlar. Soy boyunca kalanlar (yazılan adlar, biten
        /// hikâyeler, reroll edilen eşyalar, karar verilmiş ölüler) geçer; kuşak başına kurallar (setler, anılan adlar,
        /// Kat 3 ve Kat 6 seçimleri) ve günlük sıfırlanır.
        /// </summary>
        public Blackening NextGeneration(HeirLetter letter)
        {
            var start = letter switch
            {
                HeirLetter.PayTheDebt => 30,
                HeirLetter.TellTheTruth => 10,
                _ => throw new ArgumentOutOfRangeException(nameof(letter)),
            };

            return Start(checked(Generation + 1), start, _rerolledItems, _decidedFallen, _writtenNames, _completedStories);
        }

        private static Blackening Start(int generation, int value, IReadOnlyCollection<string> rerolled, IReadOnlyCollection<string> decided,
            IReadOnlyDictionary<string, int> written, IReadOnlyCollection<string> stories) =>
            new Blackening(generation, value, Array.AsReadOnly(Array.Empty<BlackeningChange>()), rerolled, decided, written, stories,
                new HashSet<string>(), new HashSet<string>(), false, false);

        private static bool TryAdd(ref IReadOnlyCollection<string> set, string subject)
        {
            var copy = new HashSet<string>(set, StringComparer.Ordinal);
            if (!copy.Add(subject))
            {
                return false;
            }

            set = copy;
            return true;
        }
    }

    /// <summary>Karalık günlüğünün bir satırı: olay, delta, önceki ve sonraki değer. Sayı taşıdığı için <c>internal</c>.</summary>
    internal sealed class BlackeningChange
    {
        internal BlackeningChange(int generation, BlackeningOccurrence occurrence, int delta, int before, int after)
        {
            Generation = generation;
            Occurrence = occurrence;
            Delta = delta;
            Before = before;
            After = after;
        }

        public int Generation { get; }

        public BlackeningOccurrence Occurrence { get; }

        /// <summary>Kanon deltası (sıkıştırmadan önce).</summary>
        public int Delta { get; }

        public int Before { get; }

        /// <summary>0-100'e sıkıştırılmış değer.</summary>
        public int After { get; }

        public override string ToString() => $"{Occurrence}|{Delta}|{Before}|{After}";
    }
}
