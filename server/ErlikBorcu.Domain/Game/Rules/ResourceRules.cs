using ErlikBorcu.Core.Trust;

namespace ErlikBorcu.Domain.Game.Rules;

/// <summary>
/// Kor kaynakları. Kanon: kor Tamu'dan gelir ve hiçbir ürün doğrudan kor vermez; bu listede satın alma ya da reklam
/// yoktur.
/// </summary>
public enum EmberSource
{
    Expedition = 0,
    DeepExpedition = 1,
    Melt = 2,

    /// <summary>Ocak arkadaşının mezarına taş dikmek: iki tarafa az miktarda kor.</summary>
    MemorialStone = 3,

    /// <summary>Doğrulanmış boss zaferi (F2-06).</summary>
    BossVictory = 4,

    /// <summary>Girişin öğretici seferi (F3-04).</summary>
    Tutorial = 5,
}

/// <summary>Korun harcandığı yerler: reroll ve yükseltme.</summary>
public enum EmberSink
{
    Reroll = 0,
    Upgrade = 1,
}

/// <summary>Can özü kaynağı. Kanon: Kat 3 kurbanının bedelidir.</summary>
public enum SoulEssenceSource
{
    Floor3Sacrifice = 0,
}

/// <summary>Kor, can özü ve Ak Kam güveni.</summary>
public static class ResourceRules
{
    public static void GainEmbers(Generation generation, long amount, EmberSource source)
    {
        EnsureOpen(generation);
        CheckDefined(source);
        generation.SetEmbers(checked(generation.Embers + Positive(amount)));
    }

    public static void SpendEmbers(Generation generation, long amount, EmberSink sink)
    {
        EnsureOpen(generation);
        CheckDefined(sink);
        if (Positive(amount) > generation.Embers)
        {
            throw new InvalidOperationException("Kor yetmiyor.");
        }

        generation.SetEmbers(generation.Embers - amount);
    }

    public static void GainSoulEssence(Generation generation, long amount, SoulEssenceSource source)
    {
        EnsureOpen(generation);
        CheckDefined(source);
        generation.SetSoulEssence(checked(generation.SoulEssence + Positive(amount)));
    }

    /// <summary>Core'un hesapladığı Ak Kam güvenini yazar (<see cref="YsoldeTrust.Apply"/>).</summary>
    public static void RecordYsoldeTrust(Generation generation, YsoldeTrust state)
    {
        EnsureOpen(generation);
        generation.SetYsolde(state.HasArrived, state.Value, state.Answers, state.Floor7Decided, state.BurialsSinceArrival);
    }

    private static long Positive(long amount) =>
        amount > 0 ? amount : throw new ArgumentOutOfRangeException(nameof(amount), "Miktar pozitif olmalı.");

    private static void CheckDefined<T>(T value)
        where T : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "Tanımsız kaynak.");
        }
    }

    internal static void EnsureOpen(Generation generation)
    {
        if (!generation.IsOpen)
        {
            throw new InvalidOperationException($"{generation.Number}. kuşak kapandı.");
        }
    }
}

/// <summary>Büyük seçimler ve kuşak istatistiklerine giren olaylar.</summary>
public static class StoryRules
{
    /// <summary>
    /// Büyük seçim verilir. Kanon: kuşak başına bir kez; <paramref name="existing"/> bu kuşağın verilmiş seçimleridir,
    /// veritabanındaki benzersiz indeks de aynı kuralı zorlar.
    /// </summary>
    public static StoryChoice Choose(Generation generation, IEnumerable<StoryChoice> existing, StoryChoiceId choice, string outcome, DateTimeOffset now)
    {
        ResourceRules.EnsureOpen(generation);
        if (string.IsNullOrWhiteSpace(outcome))
        {
            throw new ArgumentException("Sonuç boş olamaz.", nameof(outcome));
        }

        if (existing.Any(c => c.GenerationId == generation.Id && c.Choice == choice))
        {
            throw new InvalidOperationException($"{StoryChoice.CanonId(choice)} bu kuşakta zaten verildi.");
        }

        return new StoryChoice(Guid.NewGuid(), generation.AccountId, generation.Id, choice, outcome, now);
    }

    public static void RecordRerolls(GenerationStats stats, long count)
    {
        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        stats.AddRerolls(count);
    }

    /// <summary>Derin seferden önce kahramana yalan söylendi. Karalık (+2) ayrıca Core'dan kaydedilir.</summary>
    public static void RecordLie(GenerationStats stats) => stats.AddLie();

    /// <summary>Kat 6 pazarlığı kabul edildi. Karalık (+15) ayrıca Core'dan kaydedilir.</summary>
    public static void RecordBargain(GenerationStats stats) => stats.AddBargain();
}
