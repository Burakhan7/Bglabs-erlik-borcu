using System.Reflection;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Trust;

namespace ErlikBorcu.Domain.Game.Expeditions;

/// <summary>
/// Saklanan satırlardan Core nesnelerini kurar. Kuralların hepsi Core'dadır; burada yalnızca durum geri yüklenir.
/// </summary>
internal static class CoreState
{
    // Core'da kuyruğu saklanan durumdan kuran bir API yok ve Core'u değiştirmek Unity DLL'ini de değiştirir. Kuyruğun
    // özel kurucusu bu yüzden yansıma ile çağrılır; imza değişirse açılışta hata verir ve CoreStateTests kırılır.
    // Core'a genel bir Restore eklendiğinde (istemciye dokunan bir PR'da) bu kaldırılmalı.
    private static readonly ConstructorInfo QueueConstructor =
        typeof(ExpeditionQueue).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, null,
            new[] { typeof(ExpeditionState), typeof(DailyCounter), typeof(long), typeof(long) }, null)
        ?? throw new MissingMethodException("ExpeditionQueue(ExpeditionState?, DailyCounter, long, long) bulunamadı: Core değişti.");

    public static ExpeditionQueue Queue(DailyBudget budget, ExpeditionState? expedition)
    {
        var day = new GameDay(budget.GameDay);
        var counter = DailyCounter.Start(day).Add(day, budget.UsedMinutes);
        return (ExpeditionQueue)QueueConstructor.Invoke(new object?[] { expedition, counter, budget.LastTickMinute, budget.LastVisitMinute });
    }

    public static void Write(DailyBudget budget, ExpeditionQueue queue) =>
        budget.Set(queue.Budget.Day.Number, queue.Budget.Used, queue.LastTickMinute, queue.LastVisitMinute);

    public static SeferSeed Seed(KolSeed kol, int generationNumber, int descentNumber, long expeditionNumber) =>
        kol.Gen((ulong)generationNumber).Descent((ulong)descentNumber).Sefer((ulong)expeditionNumber);

    public static ExpeditionPlan Plan(ContentPack pack, KolSeed kol, int generationNumber, OrdinaryExpedition e) =>
        new(pack, Layer(pack, e.LayerId), e.Team.Select(m => Member(pack, m)), e.DurationMinutes, Depth.FromBasisPoints(e.StartDepth),
            Seed(kol, generationNumber, e.DescentNumber, e.Number), Fixed.FromRaw(e.EmberMultiplierRaw));

    /// <summary>Seferin saklanan dakikasındaki Core durumu (plan baştan kurulur, aynı dakikalar yeniden işlenir).</summary>
    public static ExpeditionState State(ContentPack pack, KolSeed kol, int generationNumber, OrdinaryExpedition e) =>
        Plan(pack, kol, generationNumber, e).Start().Advance(e.MinutesElapsed);

    public static void Write(OrdinaryExpedition e, ExpeditionState state) =>
        e.Record(state.MinutesElapsed, state.Kills, state.Embers, state.Depth.BasisPoints, state.Loot.Select(ItemSnapshot.From).ToArray());

    public static ExpeditionMember Member(ContentPack pack, MemberSnapshot m) =>
        new(new HeroId(m.ContentId), m.Class, m.Equipment.Select(i => i.ToCore(pack)), m.Injured, new HeroTrust(m.Trust));

    public static Layer Layer(ContentPack pack, string id) =>
        pack.TryGetLayer(new LayerId(id), out var layer) ? layer : throw new InvalidOperationException($"{id} içerik paketinde yok.");
}
