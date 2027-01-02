using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Domain.Game.Rules;

namespace ErlikBorcu.Domain.Game;

/// <summary>
/// Ata yüzleşmeleri (F3-08): kuşağın her inişinde her ata için bir kez, o inişin ilk boss oturumuyla açılır. Yükleme hesabın
/// bütün yüzleşmelerini okur; açılmış yüzleşme yeniden okunabilir.
/// </summary>
public sealed partial class GameState
{
    private readonly List<Confrontation> _confrontations = new();

    /// <summary>Açılmış yüzleşmeler, açılma sırasıyla.</summary>
    public IReadOnlyList<Confrontation> Confrontations => _confrontations.OrderBy(c => c.OpenedAt).ThenBy(c => c.Id).ToList();

    /// <summary>Oturumu açan yüzleşme (yalnızca inişin ilk oturumu); yoksa null.</summary>
    public Confrontation? ConfrontationOf(BossSession session) => _confrontations.SingleOrDefault(c => c.SessionId == session.Id);

    private void OpenConfrontation(ContentPack pack, Boss boss, BossSession session, DateTimeOffset now)
    {
        var generation = Generation!;
        if (_confrontations.Any(c => c.GenerationId == generation.Id && c.DescentNumber == session.DescentNumber && c.BossId == boss.Id.Value))
        {
            return;
        }

        var confrontation = ConfrontationWriter.Open(pack, boss, Account.Id, generation.Id, session.DescentNumber, Tier ?? BlackeningTier.Er,
            session.Id, now);
        if (confrontation != null)
        {
            _confrontations.Add(confrontation);
            _added.Add(confrontation);
        }
    }
}
