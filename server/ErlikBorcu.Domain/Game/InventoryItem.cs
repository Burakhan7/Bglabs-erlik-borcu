using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;

namespace ErlikBorcu.Domain.Game;

/// <summary>Eşyaya düşmüş affix: affix kimliği ve çekilen değerin ham Fixed değeri (değer × 10^6).</summary>
public sealed record ItemAffix(string AffixId, long ValueRaw);

/// <summary>
/// Envanterdeki bir eşya: F1-04'teki <see cref="ItemInstance"/>'ın kaydı (nadirlik, affixler, iz, set, Heirloom, reroll
/// sayacı). Kuşağa bağlıdır: kanon, kuşak değişiminde envanterin geçmediğini, yalnızca seçilen Yadigâr'ın geçtiğini
/// söyler (satır yeni kuşağa taşınır, kimliği aynı kalır).
/// </summary>
public sealed class InventoryItem
{
    private InventoryItem()
    {
        SourceLayer = "";
        Affixes = Array.Empty<ItemAffix>();
    }

    public InventoryItem(Guid id, Guid accountId, Guid generationId, ItemInstance item, DateTimeOffset now)
        : this()
    {
        Id = id;
        AccountId = accountId;
        GenerationId = generationId;
        InstanceId = item.Id.Value;
        CreatedAt = now;
        Apply(item);
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid GenerationId { get; private set; }

    /// <summary>Core'daki eşya kimliği (reroll seed'i bunu kullanır); hesapta benzersiz.</summary>
    public ulong InstanceId { get; private set; }

    public string SourceLayer { get; private set; }

    /// <summary>Elle yazılmış taban eşya (set parçası, Epic lore); üretilmiş eşyada boş.</summary>
    public string? BaseItemId { get; private set; }

    public ItemSlot Slot { get; private set; }

    public Rarity Rarity { get; private set; }

    public IReadOnlyList<ItemAffix> Affixes { get; private set; }

    public ItemTraceKind? TraceKind { get; private set; }

    public string? TraceAncestor { get; private set; }

    public int? TraceErlikGeneration { get; private set; }

    public string? TraceHero { get; private set; }

    public bool TraceRead { get; private set; }

    public string? SetId { get; private set; }

    public bool IsHeirloom { get; private set; }

    public int RerollCount { get; private set; }

    /// <summary>Kuşanan kahraman (heroes.id); envanterdeyse boş.</summary>
    public Guid? EquippedHeroId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Core'daki yeni durumu yazar (reroll, iz, Heirloom). Kimlik değişemez.</summary>
    public void Apply(ItemInstance item)
    {
        if (item.Id.Value != InstanceId)
        {
            throw new ArgumentException("Eşya kimliği değişemez.", nameof(item));
        }

        SourceLayer = item.SourceLayer.Value;
        BaseItemId = item.BaseItem?.Id.Value;
        Slot = item.Slot;
        Rarity = item.Rarity;
        Affixes = item.Affixes.Select(a => new ItemAffix(a.Affix.Id.Value, a.Value.Raw)).ToArray();
        TraceKind = item.Trace?.Kind;
        TraceAncestor = item.Trace?.Ancestor?.Value;
        TraceErlikGeneration = item.Trace?.ErlikGeneration;
        TraceHero = item.Trace?.Hero?.Value;
        TraceRead = item.Trace?.IsRead ?? false;
        SetId = item.SetId?.Value;
        IsHeirloom = item.IsHeirloom;
        RerollCount = item.RerollCount;
    }

    public void Equip(Guid? heroId) => EquippedHeroId = heroId;

    /// <summary>Kuşak Değişimi: Yadigâr yeni kuşağa geçer (F6-01).</summary>
    internal void MoveToGeneration(Guid generationId)
    {
        GenerationId = generationId;
        EquippedHeroId = null;
    }
}
