using ErlikBorcu.Core.Confrontations;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Lineage;

namespace ErlikBorcu.Domain.Game.Rules;

/// <summary>
/// Yüzleşmeyi yazan tek yol (F3-08). Hangi satırların açılacağını Core seçer (<see cref="ConfrontationRules"/>): kuşağın ilk
/// inişinde sahne ve özeti; sonraki inişlerde yüksek Blackening'de "benzer", değilse 2. inişte "ikinci_inis", sonrakilerde
/// "sonraki_inis" karşılaması. Seçim için Blackening kademesi yalnızca burada okunur.
/// </summary>
public static class ConfrontationWriter
{
    /// <summary>Bu inişte bu ata için yüzleşme yoksa yazar; atanın içerikte yüzleşmesi yoksa null.</summary>
    public static Confrontation? Open(ContentPack pack, Boss boss, Guid accountId, Guid generationId, int descentNumber, BlackeningTier tier,
        Guid sessionId, DateTimeOffset now)
    {
        var opening = ConfrontationRules.Open(pack, boss, descentNumber + 1, tier);
        if (opening == null)
        {
            return null;
        }

        return new Confrontation(Guid.NewGuid(), accountId, generationId, descentNumber, boss.Id.Value, sessionId,
            opening.Kind == ConfrontationKind.Scene ? ConfrontationType.Scene : ConfrontationType.Greeting,
            opening.Lines.Select(l => l.Id.Value).ToArray(), opening.Summary.Select(l => l.Id.Value).ToArray(), now);
    }
}
