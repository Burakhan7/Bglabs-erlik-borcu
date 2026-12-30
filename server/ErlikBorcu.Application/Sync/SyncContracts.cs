namespace ErlikBorcu.Application.Sync;

// /sync sözleşmesi. Bunlar yanıtın kendisidir (JSON snake_case); Domain varlıkları dışarı çıkmaz. Karalık için yalnızca
// kademe, hitap ve ayna vardır; sayı, kol_seed, seed yaprakları ve RNG'den doğrudan gelen değerler (eşya instance_id)
// yoktur. ApiContractTests bu tiplerin alanlarını denetler.

/// <summary>İstek: istemcinin bildiği son sürüm. Zaman değeri yoktur; sunucu kendi saatini kullanır.</summary>
public sealed record SyncRequest(long? StateVersion);

public sealed record SyncResponse(
    long StateVersion,
    DateTimeOffset ServerTime,
    string ContentVersion,
    long GameDay,
    DateTimeOffset NextDayStartsAt,
    GenerationView Generation,
    KaralikView Karalik,
    WellLampView WellLamp,
    IReadOnlyList<QueueView> Queues,
    LocksView Locks);

public sealed record GenerationView(int Number, string HeirName, long Embers, int Descent);

/// <summary>Kademe (er, erlik, master, abyss), Karga'nın hitabı ve aynadaki yüz.</summary>
public sealed record KaralikView(string Tier, string Address, string Mirror);

public sealed record WellLampView(bool Active, bool Permanent, DateTimeOffset? Until, int OfflineCapMinutes);

public sealed record QueueView(int Index, long BudgetRemainingMinutes, long MinutesProcessed, ExpeditionView? Expedition);

public sealed record ExpeditionView(
    string Layer,
    IReadOnlyList<Guid> Team,
    int DurationMinutes,
    int MinutesElapsed,
    bool Finished,
    bool Defeated,
    int Depth,
    long Kills,
    long Embers,
    IReadOnlyList<LootView> Loot);

/// <summary>Ganimet; istemci listedeki sırasıyla anar (instance_id RNG çıktısıdır, gitmez).</summary>
public sealed record LootView(string? Item, string Slot, string Rarity, IReadOnlyList<AffixView> Affixes, string? Set);

/// <summary>Değer ham Fixed (1.0 = 1_000_000), Core ile aynı.</summary>
public sealed record AffixView(string Affix, long Value);

/// <summary>Bekleyen karar kilidi: süre yine işlenir, kilitli eylemler açılmaz.</summary>
public sealed record LocksView(bool PendingDeathDecision, IReadOnlyList<Guid> PendingDeaths, IReadOnlyList<string> LockedActions);

public sealed record SyncConflict(long StateVersion);
