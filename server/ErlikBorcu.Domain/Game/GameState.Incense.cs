using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Domain.Game.Expeditions;

namespace ErlikBorcu.Domain.Game;

/// <summary>Yol Tütsüsünün sonucu: tamamlanan dakika ve durum (Completed: 120 dk, Partial: kalanın tamamı).</summary>
public sealed record IncenseOutcome(GameActionError Error, int QueueIndex = 0, int Minutes = 0, IncenseStatus Status = IncenseStatus.Closed)
{
    public bool Accepted => Error == GameActionError.None;
}

/// <summary>Tütsünün şimdi ne yapacağının önizlemesi: tamamlayacağı dakika ya da kapalıysa gerekçesi (Core).</summary>
public sealed record IncensePreview(int Minutes, IncenseClosedReason Closed);

public sealed partial class GameState
{
    /// <summary>Elde bekleyen Yol Tütsüsü.</summary>
    public int IncenseHeld => Resources?.IncenseBalance ?? 0;

    /// <summary>
    /// Yol Tütsüsü (F3-05): eldeki bir tütsü, kuyruktaki süren sıradan seferin 120 dakikasını anında tamamlar; kalan bütçe ya
    /// da seferin kalanı 120 dakikadan azsa yalnızca kalanı. Kural Core'dadır (<see cref="ExpeditionQueue.UseIncense"/>):
    /// tamamlanan süre günlük bütçeden düşer. Kapalıysa tütsü harcanmaz. Derin sefer ve boss savaşı kuyrukta değildir,
    /// tütsü orada geçersizdir (<see cref="RoadIncense.ClosedReasonFor"/>).
    /// </summary>
    public IncenseOutcome UseIncense(ContentPack pack, int queueIndex, DateTimeOffset now)
    {
        if (!IsStarted)
        {
            return new IncenseOutcome(GameActionError.NotStarted);
        }

        if (IntroBlocks() is { } intro)
        {
            return new IncenseOutcome(intro);
        }

        Sync(pack, now);
        var budget = Queues.SingleOrDefault(q => q.QueueIndex == queueIndex);
        if (budget == null)
        {
            return new IncenseOutcome(GameActionError.UnknownQueue, queueIndex);
        }

        if (IncenseHeld == 0)
        {
            return new IncenseOutcome(GameActionError.NoIncense, queueIndex);
        }

        var record = ExpeditionIn(queueIndex);
        var result = QueueOf(pack, budget, record).UseIncense(now.ToUnixTimeSeconds(), WellLampAt(Visited(budget)));
        if (result.Status == IncenseStatus.Closed)
        {
            return new IncenseOutcome(ErrorOf(result.ClosedReason), queueIndex);
        }

        CoreState.Write(budget, result.Queue);
        CoreState.Write(record!, result.Queue.Expedition!);
        Resources!.SpendIncense();
        return new IncenseOutcome(GameActionError.None, queueIndex, result.MinutesCompleted, result.Status);
    }

    /// <summary>Kuyrukta şimdi bir tütsünün ne yapacağı (yanıttaki önizleme); durumu değiştirmez.</summary>
    public IncensePreview PreviewIncense(ContentPack pack, int queueIndex, DateTimeOffset now)
    {
        var budget = Queues.Single(q => q.QueueIndex == queueIndex);
        if (now.ToUnixTimeSeconds() / 60 < budget.LastTickMinute)
        {
            return new IncensePreview(0, IncenseClosedReason.NoRunningExpedition);
        }

        var result = QueueOf(pack, budget, ExpeditionIn(queueIndex)).UseIncense(now.ToUnixTimeSeconds(), WellLampAt(Visited(budget)));
        return new IncensePreview(result.MinutesCompleted, result.ClosedReason);
    }

    private ExpeditionQueue QueueOf(ContentPack pack, DailyBudget budget, OrdinaryExpedition? record) =>
        CoreState.Queue(budget, record == null ? null : CoreState.State(pack, Account.Kol, Generation!.Number, record));

    private static DateTimeOffset Visited(DailyBudget budget) => DateTimeOffset.FromUnixTimeSeconds(budget.LastVisitMinute * 60);

    private static GameActionError ErrorOf(IncenseClosedReason reason) => reason switch
    {
        IncenseClosedReason.BudgetExhausted => GameActionError.BudgetExhausted,
        IncenseClosedReason.NoRunningExpedition => GameActionError.NoRunningExpedition,
        _ => GameActionError.IncenseClosed,
    };
}
