using ErlikBorcu.Core.Expeditions;

namespace ErlikBorcu.Domain.Game.Rules;

/// <summary>Kat ilerlemesi: derinlik (Core: <see cref="Depth"/>) ve boss'un yenilmesi.</summary>
public static class FloorRules
{
    /// <summary>Seferin kazandığı derinliği ekler; %100'de durur (Core: <see cref="Depth.Advance"/>).</summary>
    public static void Advance(FloorProgress progress, int gainBasisPoints)
    {
        if (gainBasisPoints < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(gainBasisPoints));
        }

        progress.SetDepth(Depth.FromBasisPoints(progress.Depth).Advance(gainBasisPoints).BasisPoints);
    }

    /// <summary>Boss yenildi: katın ilerlemesi tamam. Yalnızca doğrulanmış zafer çağırır.</summary>
    public static void DefeatBoss(FloorProgress progress)
    {
        if (!Depth.FromBasisPoints(progress.Depth).IsFull)
        {
            throw new InvalidOperationException("Boss kapısı açılmadan boss yenilemez.");
        }

        progress.MarkBossDefeated();
    }
}
