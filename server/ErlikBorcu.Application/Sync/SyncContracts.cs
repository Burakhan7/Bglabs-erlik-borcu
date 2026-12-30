namespace ErlikBorcu.Application.Sync;

// /sync ve /expeditions sözleşmesi. Bunlar yanıtın kendisidir (JSON snake_case); Domain varlıkları dışarı çıkmaz.
// Karalık için yalnızca kademe, hitap ve ayna vardır; sayı, kol_seed, seed yaprakları ve RNG'den doğrudan gelen
// değerler (eşya instance_id) yoktur. İstemci eşyaya sunucunun verdiği opak kimlikle (id) başvurur. Mimari testler
// bu tiplerin alanlarını denetler.

/// <summary>İstek: istemcinin bildiği son sürüm; oyun açılmadıysa mirasçının adı. Zaman değeri yoktur.</summary>
public sealed record SyncRequest(long? StateVersion, string? HeirName);

/// <summary>Sıradan sefer: kuyruk, takım (kahraman kimlikleri), kat ve süre.</summary>
public sealed record OrdinaryStartRequest(long? StateVersion, Guid? RequestId, int? QueueIndex, IReadOnlyList<Guid>? HeroIds, string? Layer,
    int? DurationMinutes);

/// <summary>Derin sefer: takım (kahraman kimlikleri, sıradan seferdeki sınırla), kat ve risk ekranındaki seçim ("truth" ya da "lie").</summary>
public sealed record DeepStartRequest(long? StateVersion, Guid? RequestId, IReadOnlyList<Guid>? HeroIds, string? Layer, string? Telling);

/// <summary>Dönüşü topla: "ordinary" (kuyrukla) ya da "deep".</summary>
public sealed record CollectRequest(long? StateVersion, Guid? RequestId, string? Kind, int? QueueIndex);

/// <summary>Ölüm kararı: "bury" ya da "melt".</summary>
public sealed record DeathDecisionRequest(long? StateVersion, Guid? RequestId, Guid? HeroId, string? Decision);

/// <summary>Kuşan: eşya (opak kimlik), kahraman ve yuva ("weapon", "armor", "ring").</summary>
public sealed record EquipRequest(long? StateVersion, Guid? RequestId, Guid? ItemId, Guid? HeroId, string? Slot);

/// <summary>Çıkar, erit ve reroll: tek eşya (opak kimlik).</summary>
public sealed record ItemRequest(long? StateVersion, Guid? RequestId, Guid? ItemId);

public sealed record SyncResponse(
    long StateVersion,
    DateTimeOffset ServerTime,
    string ContentVersion,
    long GameDay,
    DateTimeOffset NextDayStartsAt,
    GenerationView Generation,
    KaralikView Karalik,
    WellLampView WellLamp,
    IReadOnlyList<HeroView> Heroes,
    IReadOnlyList<ItemView> Inventory,
    IReadOnlyList<QueueView> Queues,
    DeepView? Deep,
    LocksView Locks,
    CollectedView? Collected,
    AnvilView? Anvil);

/// <summary><c>ember_multiplier</c>: yeni seferin kor çarpanı, ham Fixed (1.0 = 1_000_000).</summary>
public sealed record GenerationView(int Number, string HeirName, long Embers, int Descent, long EmberMultiplier);

/// <summary>Kademe (er, erlik, master, abyss), Karga'nın hitabı ve aynadaki yüz.</summary>
public sealed record KaralikView(string Tier, string Address, string Mirror);

public sealed record WellLampView(bool Active, bool Permanent, DateTimeOffset? Until, int OfflineCapMinutes);

/// <summary>Kadrodaki kahraman: durum alive, wounded (sonraki seferinde %20 zayıf) ya da fallen (karar bekliyor).</summary>
public sealed record HeroView(Guid Id, string Name, string Class, string Status, int Trust, bool Story);

/// <summary>Envanterdeki eşya; <c>id</c> sunucunun verdiği opak kimlik.</summary>
public sealed record ItemView(Guid Id, string? Item, string Slot, string Rarity, IReadOnlyList<AffixView> Affixes, string? Set,
    Guid? EquippedHero, bool Heirloom);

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

/// <summary>Tek derin sefer yuvası (önizleme). Ölüm zarı yalnızca toplamada görünür.</summary>
public sealed record DeepView(
    string Layer,
    IReadOnlyList<Guid> Team,
    string Telling,
    int DurationMinutes,
    int MinutesElapsed,
    bool Finished,
    DateTimeOffset EndsAt,
    int Depth,
    long Kills,
    long Embers,
    IReadOnlyList<LootView> Loot);

/// <summary>Seferde biriken ganimetin önizlemesi; kimliği yok (eşya toplanınca doğar).</summary>
public sealed record LootView(string? Item, string Slot, string Rarity, IReadOnlyList<AffixView> Affixes, string? Set);

/// <summary>Değer ham Fixed (1.0 = 1_000_000), Core ile aynı.</summary>
public sealed record AffixView(string Affix, long Value);

/// <summary>Bekleyen karar kilidi: süre yine işlenir, kilitli eylemler açılmaz.</summary>
public sealed record LocksView(bool PendingDeathDecision, IReadOnlyList<Guid> PendingDeaths, IReadOnlyList<string> LockedActions);

/// <summary>Toplanan dönüş: yeni eşyalar (opak kimlikli), kor, dönenlerin durumu, ölen (varsa; karar bekler).</summary>
public sealed record CollectedView(string Kind, int? QueueIndex, bool Defeated, long Embers, IReadOnlyList<ItemView> Items,
    IReadOnlyList<HeroReturnView> Returned, Guid? Fallen);

public sealed record HeroReturnView(Guid Hero, string Status);

/// <summary>Hata: kod ve güncel state_version (reddedilen eylem hiçbir şey yazmaz). <c>hero</c>: çakışan kahraman.</summary>
public sealed record ActionError(string Error, long StateVersion, Guid? Hero = null);

/// <summary>
/// Kara Örs'ün sonucu (yalnızca erit ve reroll yanıtında): <c>action</c> "melt" ya da "reroll", eşyanın opak kimliği,
/// kazanılan kor (eritme), ödenen bedel (reroll) ve reroll'da eşyanın yeni hali.
/// </summary>
public sealed record AnvilView(string Action, Guid Item, long EmbersGained, long EmbersSpent, ItemView? Result);
