using ErlikBorcu.Core.Lineage;

namespace ErlikBorcu.Domain.Game.Rules;

/// <summary>
/// Karalığın tek yazıcısı. Kuralların kendisi Core'dadır (<see cref="Blackening.Apply"/>: deltalar, "bir kez"
/// kuralları, 0-100 sınırı); burası Core'un durumunu satıra ve günlüğe yazar.
/// </summary>
public static class KaralikRules
{
    /// <summary>
    /// Core durumunu kaydeder: değer güncellenir, Core günlüğünün henüz yazılmamış satırları döner (eklenecek). Aynı
    /// durum ikinci kez verilirse yeni satır çıkmaz.
    /// </summary>
    public static IReadOnlyList<KaralikLogEntry> Record(Karalik karalik, Generation generation, Blackening state, DateTimeOffset now)
    {
        if (karalik.GenerationId != generation.Id || state.Generation != generation.Number)
        {
            throw new ArgumentException("Karalık durumu bu kuşağın değil.", nameof(state));
        }

        var log = state.Log;
        if (log.Count < karalik.RecordedChanges)
        {
            throw new ArgumentException("Karalık günlüğü geriye gidemez.", nameof(state));
        }

        var added = new List<KaralikLogEntry>();
        for (var i = karalik.RecordedChanges; i < log.Count; i++)
        {
            var change = log[i];
            added.Add(new KaralikLogEntry(generation.AccountId, generation.Id, i, change.Occurrence.Kind, change.Occurrence.Subject,
                change.Delta, change.Before, change.After, now));
        }

        karalik.Set(state.Value, log.Count, now);
        return added;
    }
}
