using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Lineage;

namespace ErlikBorcu.Domain.Game;

/// <summary>
/// Core'un Karalık durumunu (<see cref="Blackening"/>) saklanan günlükten yeniden kurar: ilk kuşaktan başlar, her
/// kuşağın günlüğünü sırasıyla uygular ve kuşak geçişlerinde mirasçı mektubuyla <see cref="Blackening.NextGeneration"/>
/// çağırır. "Bir kez" kuralları (karar verilmiş ölüler, reroll edilen eşyalar, yazılan adlar) böylece soy boyunca
/// korunur. Sonuç satırdaki değerle tutmazsa veri bozuktur ve işlem durur.
/// </summary>
internal static class BlackeningHistory
{
    public static Blackening Replay(IEnumerable<Generation> generations, IEnumerable<KaralikLogEntry> log, Karalik current)
    {
        var byGeneration = log.GroupBy(e => e.GenerationId).ToDictionary(g => g.Key, g => g.OrderBy(e => e.Sequence).ToList());
        Blackening? state = null;
        Generation? previous = null;
        foreach (var generation in generations.OrderBy(g => g.Number))
        {
            state = state == null
                ? Blackening.FirstGeneration()
                : state.NextGeneration(previous!.LetterLeft ?? throw new InvalidOperationException($"{previous.Number}. kuşak mektupsuz kapanmış."));
            if (state.Generation != generation.Number)
            {
                throw new InvalidOperationException("Kuşak numaraları ardışık değil.");
            }

            foreach (var entry in byGeneration.GetValueOrDefault(generation.Id, new List<KaralikLogEntry>()))
            {
                state = state.Apply(Occurrence(entry.Event, entry.Subject), out _);
            }

            previous = generation;
        }

        if (state == null || state.Generation != previous!.Number || previous.Id != current.GenerationId)
        {
            throw new InvalidOperationException("Karalık günlüğü açık kuşakla bitmiyor.");
        }

        if (state.Value != current.Value || state.Log.Count != current.RecordedChanges)
        {
            throw new InvalidOperationException("Karalık günlüğü satırdaki değerle tutmuyor.");
        }

        return state;
    }

    private static BlackeningOccurrence Occurrence(BlackeningEvent kind, string subject) => kind switch
    {
        BlackeningEvent.MeltFallenHero => BlackeningOccurrence.MeltFallenHero(new HeroId(subject)),
        BlackeningEvent.BuryFallenHero => BlackeningOccurrence.BuryFallenHero(new HeroId(subject)),
        BlackeningEvent.LieToHero => BlackeningOccurrence.LieToHero(new HeroId(subject)),
        BlackeningEvent.ExcessiveReroll => BlackeningOccurrence.ExcessiveReroll(new ItemInstanceId(Convert.ToUInt64(subject, 16))),
        BlackeningEvent.FullAncestorSet => BlackeningOccurrence.FullAncestorSet(new SetId(subject)),
        BlackeningEvent.Floor3Sacrifice => BlackeningOccurrence.Floor3Sacrifice,
        BlackeningEvent.Floor3Refusal => BlackeningOccurrence.Floor3Refusal,
        BlackeningEvent.Floor6Bargain => BlackeningOccurrence.Floor6Bargain,
        BlackeningEvent.BlackMaidenStoryCompleted => BlackeningOccurrence.BlackMaidenStoryCompleted(new LayerId(subject)),
        BlackeningEvent.WriteTheName => BlackeningOccurrence.WriteTheName(new LayerId(subject)),
        BlackeningEvent.RememberTheName => BlackeningOccurrence.RememberTheName(new LayerId(subject)),
        _ => throw new InvalidOperationException($"Bilinmeyen Karalık olayı: {kind}"),
    };
}
