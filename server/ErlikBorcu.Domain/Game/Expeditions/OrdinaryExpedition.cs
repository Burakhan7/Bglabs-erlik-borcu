using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;

namespace ErlikBorcu.Domain.Game.Expeditions;

/// <summary>
/// Bir eşyanın bütün alanlarıyla anlık görüntüsü (kuşam ya da ganimet): Core'daki <see cref="ItemInstance"/>'ın
/// saklanan hali. Geri kurulan eşya Core'un ürettiğiyle aynıdır (iz, Heirloom ve reroll sayacı dahil).
/// </summary>
public sealed record ItemSnapshot(ulong InstanceId, string SourceLayer, string? BaseItemId, ItemSlot Slot, Rarity Rarity,
    IReadOnlyList<ItemAffix> Affixes, string? SetId, ItemTraceKind? TraceKind = null, string? TraceAncestor = null,
    int? TraceErlikGeneration = null, string? TraceHero = null, bool TraceRead = false, bool IsHeirloom = false, int RerollCount = 0)
{
    public static ItemSnapshot From(ItemInstance item) => new(item.Id.Value, item.SourceLayer.Value, item.BaseItem?.Id.Value, item.Slot,
        item.Rarity, item.Affixes.Select(a => new ItemAffix(a.Affix.Id.Value, a.Value.Raw)).ToArray(), item.SetId?.Value,
        item.Trace?.Kind, item.Trace?.Ancestor?.Value, item.Trace?.ErlikGeneration, item.Trace?.Hero?.Value, item.Trace?.IsRead ?? false,
        item.IsHeirloom, item.RerollCount);

    public static ItemSnapshot From(InventoryItem item) =>
        new(item.InstanceId, item.SourceLayer, item.BaseItemId, item.Slot, item.Rarity, item.Affixes, item.SetId, item.TraceKind,
            item.TraceAncestor, item.TraceErlikGeneration, item.TraceHero, item.TraceRead, item.IsHeirloom, item.RerollCount);

    /// <summary>Core eşyasını geri kurar (<see cref="ItemInstance.Restore"/>).</summary>
    internal ItemInstance ToCore(ContentPack pack)
    {
        Item? baseItem = null;
        if (BaseItemId != null && !pack.TryGetItem(new ItemId(BaseItemId), out baseItem))
        {
            throw new InvalidOperationException($"{BaseItemId} içerik paketinde yok.");
        }

        var affixes = Affixes.Select(a => pack.TryGetAffix(new AffixId(a.AffixId), out var affix)
            ? RolledAffix.Restore(affix, Fixed.FromRaw(a.ValueRaw))
            : throw new InvalidOperationException($"{a.AffixId} içerik paketinde yok.")).ToList();
        var trace = TraceKind is { } kind
            ? ItemTrace.Restore(kind, TraceAncestor == null ? null : new GlossaryId(TraceAncestor), TraceErlikGeneration,
                TraceHero == null ? null : new HeroId(TraceHero), TraceRead)
            : (ItemTrace?)null;
        return ItemInstance.Restore(new ItemInstanceId(InstanceId), new LayerId(SourceLayer), baseItem, Slot, Rarity, affixes, trace,
            SetId == null ? null : new SetId(SetId), IsHeirloom, RerollCount);
    }
}

/// <summary>Sefere çıkan bir kahramanın, sefer başladığı andaki hali.</summary>
public sealed record MemberSnapshot(Guid HeroId, string ContentId, HeroClass Class, bool Injured, int Trust, IReadOnlyList<ItemSnapshot> Equipment);

/// <summary>
/// Bir sıradan kuyrukta süren (ya da bitip toplanmamış) sefer. Plan sefer başında dondurulur (Core: ExpeditionPlan
/// "sunucunun sakladığı anlık görüntü"); her /sync'te bu görüntüden aynı plan kurulur ve Core seferi
/// <see cref="MinutesElapsed"/>'tan ilerletir. Seed yaprakları seferin dakika sırasından türer (sefer_seed → MINUTE),
/// bu yüzden ilerletmenin kaç parçada yapıldığı sonucu değiştirmez. Ganimet, kor ve derinlik burada birikir;
/// toplama (F2-04) bunları envantere ve kuşağın koruna geçirir.
/// </summary>
public sealed class OrdinaryExpedition
{
    private OrdinaryExpedition()
    {
        LayerId = "";
        Team = Array.Empty<MemberSnapshot>();
        Loot = Array.Empty<ItemSnapshot>();
    }

    internal OrdinaryExpedition(Guid accountId, int queueIndex, Guid generationId, long number, int descentNumber, string layerId,
        int durationMinutes, int effectiveMinutes, bool endsInDefeat, int startDepth, long emberMultiplierRaw,
        IReadOnlyList<MemberSnapshot> team, DateTimeOffset now)
        : this()
    {
        AccountId = accountId;
        QueueIndex = queueIndex;
        GenerationId = generationId;
        Number = number;
        DescentNumber = descentNumber;
        LayerId = layerId;
        DurationMinutes = durationMinutes;
        EffectiveMinutes = effectiveMinutes;
        EndsInDefeat = endsInDefeat;
        StartDepth = startDepth;
        Depth = startDepth;
        EmberMultiplierRaw = emberMultiplierRaw;
        Team = team;
        StartedAt = now;
    }

    public Guid AccountId { get; private set; }

    public int QueueIndex { get; private set; }

    public Guid GenerationId { get; private set; }

    /// <summary>sefer_id: kuşak içindeki sıra.</summary>
    public long Number { get; private set; }

    /// <summary>Başladığı iniş (iniş_no).</summary>
    public int DescentNumber { get; private set; }

    public string LayerId { get; private set; }

    public int DurationMinutes { get; private set; }

    /// <summary>Seferin gerçekten süreceği dakika (yenilgide daha kısa; Core hesaplar).</summary>
    public int EffectiveMinutes { get; private set; }

    public bool EndsInDefeat { get; private set; }

    /// <summary>Başlangıç derinliği, onbinde bir.</summary>
    public int StartDepth { get; private set; }

    /// <summary>Kor çarpanının ham Fixed değeri (şimdilik 1.0).</summary>
    public long EmberMultiplierRaw { get; private set; }

    public IReadOnlyList<MemberSnapshot> Team { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public int MinutesElapsed { get; private set; }

    public long Kills { get; private set; }

    /// <summary>Seferde biriken kor (toplanınca kuşağa geçer).</summary>
    public long Embers { get; private set; }

    /// <summary>Şu anki derinlik, onbinde bir.</summary>
    public int Depth { get; private set; }

    /// <summary>Şimdiye kadar düşen ganimet, düşüş sırasıyla.</summary>
    public IReadOnlyList<ItemSnapshot> Loot { get; private set; }

    public bool IsFinished => MinutesElapsed >= EffectiveMinutes;

    public bool IsDefeated => IsFinished && EndsInDefeat;

    internal void Record(int minutesElapsed, long kills, long embers, int depth, IReadOnlyList<ItemSnapshot> loot)
    {
        MinutesElapsed = minutesElapsed;
        Kills = kills;
        Embers = embers;
        Depth = depth;
        Loot = loot;
    }
}
