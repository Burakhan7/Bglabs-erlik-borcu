using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Trust;

namespace ErlikBorcu.Domain.Game.Expeditions;

/// <summary>
/// Saklanan satırlardan Core nesnelerini Core'un genel geri kurma API'leriyle kurar (ExpeditionQueue.Restore,
/// DeepSlot.Restore, ItemInstance.Restore). Kuralların hepsi Core'dadır; burada yalnızca durum geri yüklenir.
/// </summary>
internal static class CoreState
{
    public static ExpeditionQueue Queue(DailyBudget budget, ExpeditionState? expedition)
    {
        var day = new GameDay(budget.GameDay);
        return ExpeditionQueue.Restore(expedition, DailyCounter.Start(day).Add(day, budget.UsedMinutes), budget.LastTickMinute, budget.LastVisitMinute);
    }

    public static void Write(DailyBudget budget, ExpeditionQueue queue) =>
        budget.Set(queue.Budget.Day.Number, queue.Budget.Used, queue.LastTickMinute, queue.LastVisitMinute);

    public static DescentSeed Descent(KolSeed kol, int generationNumber, int descentNumber) =>
        kol.Gen((ulong)generationNumber).Descent((ulong)descentNumber);

    public static SeferSeed Seed(KolSeed kol, int generationNumber, int descentNumber, long expeditionNumber) =>
        Descent(kol, generationNumber, descentNumber).Sefer((ulong)expeditionNumber);

    public static ExpeditionPlan Plan(ContentPack pack, KolSeed kol, int generationNumber, OrdinaryExpedition e) =>
        new(pack, Layer(pack, e.LayerId), e.Team.Select(m => Member(pack, m)), e.DurationMinutes, Depth.FromBasisPoints(e.StartDepth),
            Seed(kol, generationNumber, e.DescentNumber, e.Number), Fixed.FromRaw(e.EmberMultiplierRaw));

    /// <summary>Seferin saklanan dakikasındaki Core durumu (plan baştan kurulur, aynı dakikalar yeniden işlenir).</summary>
    public static ExpeditionState State(ContentPack pack, KolSeed kol, int generationNumber, OrdinaryExpedition e) =>
        Plan(pack, kol, generationNumber, e).Start().Advance(e.MinutesElapsed);

    public static void Write(OrdinaryExpedition e, ExpeditionState state) =>
        e.Record(state.MinutesElapsed, state.Kills, state.Embers, state.Depth.BasisPoints, state.Loot.Select(ItemSnapshot.From).ToArray());

    public static DeepExpeditionPlan DeepPlan(ContentPack pack, KolSeed kol, int generationNumber, DeepExpedition d) =>
        new(pack, Layer(pack, d.LayerId), d.Team.Select(m => Member(pack, m)), Depth.FromBasisPoints(d.StartDepth),
            Descent(kol, generationNumber, d.DescentNumber).Deep((ulong)d.Number), Fixed.FromRaw(d.EmberMultiplierRaw));

    public static DeepSlot Deep(ContentPack pack, KolSeed kol, int generationNumber, DeepExpedition? d) =>
        d == null ? DeepSlot.Empty : DeepSlot.Restore(DeepPlan(pack, kol, generationNumber, d), d.StartMinute);

    public static ExpeditionMember Member(ContentPack pack, MemberSnapshot m) =>
        new(new HeroId(m.ContentId), m.Class, m.Equipment.Select(i => i.ToCore(pack)), m.Injured, new HeroTrust(m.Trust));

    public static Layer Layer(ContentPack pack, string id) =>
        pack.TryGetLayer(new LayerId(id), out var layer) ? layer : throw new InvalidOperationException($"{id} içerik paketinde yok.");

    public static YsoldeTrust Ysolde(Generation g) =>
        YsoldeTrust.Restore(g.YsoldeArrived, g.YsoldeTrust, g.YsoldeAnswers, g.YsoldeFloor7Decided, g.YsoldeBurialsSinceArrival);
}
