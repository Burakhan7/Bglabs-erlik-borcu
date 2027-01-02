using ErlikBorcu.Core.Anvil;
using ErlikBorcu.Core.Barks;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Ledger;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Domain.Game.Expeditions;
using ErlikBorcu.Domain.Game.Rules;

namespace ErlikBorcu.Domain.Game;

/// <summary>Örs eyleminin sonucu (erit ya da reroll).</summary>
public enum AnvilAction
{
    Melt = 0,
    Reroll = 1,
}

/// <summary>
/// Envanter eyleminin sonucu. <see cref="Item"/>: kuşanılan, çıkarılan ya da reroll edilen eşya (erimişte eritilen eşya,
/// artık envanterde değil). <see cref="Anvil"/> yalnızca erit ve reroll'da dolu.
/// </summary>
public sealed record InventoryOutcome(GameActionError Error, Guid? ConflictingHero = null, InventoryItem? Item = null, AnvilOutcome? Anvil = null)
{
    public bool Accepted => Error == GameActionError.None;
}

/// <summary>
/// Örsün sonucu: eritmede kazanılan kor, reroll'da ödenen bedel ve eşyanın yeni hali. <see cref="Tone"/>: reroll'da Crow'un
/// tepkisinin bandı (F3-06; sayaç değil). <see cref="PageWritten"/>: eritme Ledger'a sayfa yazdıysa sayfanın numarası.
/// </summary>
public sealed record AnvilOutcome(AnvilAction Action, Guid ItemId, long EmbersGained, long EmbersSpent, InventoryItem? Result,
    RerollTone? Tone = null, int? PageWritten = null);

/// <summary>Eşyanın örsteki fiyatı (gösterim, F3-06): eritmenin vereceği kor ve bir sonraki reroll'un bedeli (dövülemiyorsa null).</summary>
public sealed record AnvilPrice(long MeltEmbers, long? RerollCost);

/// <summary>Örs fiyatları Core'dan (<see cref="BlackAnvil"/>); ekran kural hesaplamasın diye yanıtta verilir.</summary>
public sealed class AnvilPricing
{
    private readonly ContentPack _pack;
    private readonly BlackAnvil _anvil;

    public AnvilPricing(ContentPack pack)
    {
        _pack = pack;
        _anvil = new BlackAnvil(pack);
    }

    public AnvilPrice Of(InventoryItem item)
    {
        var core = ItemSnapshot.From(item).ToCore(_pack);
        return new AnvilPrice(_anvil.MeltValue(core), _anvil.CanReroll(core) ? _anvil.RerollCost(core) : null);
    }
}

/// <summary>
/// Envanter eylemleri (F2-05): kuşan, çıkar, erit, reroll. Eşyaya hep opak kimlikle (<see cref="InventoryItem.Id"/>)
/// başvurulur. Kurallar Core'dan: yuva başına bir eşya (<see cref="Core.Expeditions.ExpeditionMember"/>), tam set
/// (<see cref="SetCatalog.WornBy"/>), eritme ve reroll (<see cref="BlackAnvil"/>), Karalık (<see cref="Blackening"/>).
/// <para>
/// Seferdeki kahraman (sıradan ya da derin, toplanana kadar) kuşamını değiştiremez ve o kuşamdaki eşya eritilemez ya da
/// reroll edilemez: seferin sonucu başlarken sabitlenen takıma ve kuşama bağlıdır, dönüşte o kuşam geri yazılır.
/// </para>
/// </summary>
public sealed partial class GameState
{
    /// <summary>
    /// Eşyayı kahramanın yuvasına kuşandırır. Yuva eşyanınkiyle aynı olmalı. Kahramanın o yuvadaki önceki eşyası
    /// envantere döner; eşya başka bir kahramandaysa ondan alınır. Tam set kuşanılırsa Karalık +5, set başına bir kez
    /// (Core'un kuralı: kuşak başına); çıkarınca geri düşmez.
    /// </summary>
    public InventoryOutcome Equip(ContentPack pack, Guid itemId, Guid heroId, ItemSlot slot, DateTimeOffset now)
    {
        if (!IsStarted)
        {
            return new InventoryOutcome(GameActionError.NotStarted);
        }

        if (IntroBlocks() is { } intro)
        {
            return new InventoryOutcome(intro);
        }

        Sync(pack, now);
        var item = Items.SingleOrDefault(i => i.Id == itemId);
        if (item == null)
        {
            return new InventoryOutcome(GameActionError.UnknownItem);
        }

        var hero = Heroes.SingleOrDefault(h => h.Id == heroId);
        if (hero == null || hero.IsGone)
        {
            return new InventoryOutcome(GameActionError.UnknownHero);
        }

        if (slot != item.Slot)
        {
            return new InventoryOutcome(GameActionError.WrongSlot);
        }

        if (hero.AwaitsDeathDecision)
        {
            return new InventoryOutcome(GameActionError.HeroAwaitingDeathDecision, hero.Id);
        }

        if (Busy(hero.Id) is { } busy)
        {
            return new InventoryOutcome(busy, hero.Id);
        }

        if (item.EquippedHeroId is { } wearer && wearer != hero.Id && Busy(wearer) is { } wearerBusy)
        {
            return new InventoryOutcome(wearerBusy, wearer);
        }

        foreach (var previous in Items.Where(i => i.EquippedHeroId == hero.Id && i.Slot == slot && i.Id != item.Id))
        {
            previous.Equip(null);
        }

        item.Equip(hero.Id);

        // Core'un kuşam modeli: yuva başına bir eşya (bozuksa burada açıkça düşer).
        var member = CoreState.Member(pack, Snapshot(hero, hero.Trust));
        foreach (var set in SetCatalog.FromContent(pack).WornBy(member.Equipment))
        {
            RecordBlackening(BlackeningOccurrence.FullAncestorSet(set.Id), now);
        }

        return new InventoryOutcome(GameActionError.None, Item: item);
    }

    /// <summary>Kuşanılmış eşyayı çıkarır, envantere döner. Karalık değişmez (tam setin +5'i geri düşmez).</summary>
    public InventoryOutcome Unequip(ContentPack pack, Guid itemId, DateTimeOffset now)
    {
        if (!IsStarted)
        {
            return new InventoryOutcome(GameActionError.NotStarted);
        }

        if (IntroBlocks() is { } intro)
        {
            return new InventoryOutcome(intro);
        }

        Sync(pack, now);
        var item = Items.SingleOrDefault(i => i.Id == itemId);
        if (item == null)
        {
            return new InventoryOutcome(GameActionError.UnknownItem);
        }

        if (item.EquippedHeroId is not { } wearer)
        {
            return new InventoryOutcome(GameActionError.NotEquipped);
        }

        if (Busy(wearer) is { } busy)
        {
            return new InventoryOutcome(busy, wearer);
        }

        item.Equip(null);
        return new InventoryOutcome(GameActionError.None, Item: item);
    }

    /// <summary>
    /// Eşyayı Kara Örs'te eritir (Core: <see cref="BlackAnvil.Melt"/>): kor kuşağa yazılır, eşya silinir. Heirloom da
    /// elle eritilebilir. Kuşanılmış eşya doğrudan eritilmez: önce çıkarılır.
    /// </summary>
    public InventoryOutcome Melt(ContentPack pack, Guid itemId, DateTimeOffset now)
    {
        if (!IsStarted)
        {
            return new InventoryOutcome(GameActionError.NotStarted);
        }

        if (IntroBlocks(IntroStep.FirstMelt) is { } intro)
        {
            return new InventoryOutcome(intro);
        }

        Sync(pack, now);
        var item = Items.SingleOrDefault(i => i.Id == itemId);
        if (item == null)
        {
            return new InventoryOutcome(GameActionError.UnknownItem);
        }

        if (item.EquippedHeroId is { } wearer)
        {
            return new InventoryOutcome(GameActionError.ItemEquipped, wearer);
        }

        var core = ItemSnapshot.From(item).ToCore(pack);
        var melted = new BlackAnvil(pack).Melt(core);
        ResourceRules.GainEmbers(Generation!, melted.Embers, EmberSource.Melt);
        Items.Remove(item);
        _removed.Add(item);
        // Her eritme Paid'e bir satır yazar. Girişin ilki defterin ilk sayfasını yazar (F3-04); sonrakilerde izli eşya
        // atanın sıradaki anısını açar, anılar tükenince yalnızca satır (F3-07, Core: LedgerMemories).
        var page = Generation!.IntroStep == IntroStep.FirstMelt
            ? CompleteIntroWithMelt(pack, item, now)
            : WriteLedger(LedgerPaidSource.Melt, LedgerMemories.OnMelt(pack, core, WrittenMemories), LedgerSubject.Of(item), now);
        return new InventoryOutcome(GameActionError.None, Item: item,
            Anvil: new AnvilOutcome(AnvilAction.Melt, item.Id, melted.Embers, 0, null, PageWritten: page?.Number));
    }

    /// <summary>
    /// Eşyanın affix'lerini yeniden döver (Core: <see cref="BlackAnvil.Reroll"/>). Sonuç sunucu seed'inden gelir:
    /// kol_seed → REROLL(instance_id, eşyanın reroll sayacı). Sayaç ilerlemedikçe aynı yaprak aynı sonucu verir; istemci
    /// isteği tekrarlasa, yeniden girse ya da uygulamayı silip kursa da sonuç değişmez. Bedel kordan düşer. 21. reroll'da
    /// Karalık +1, eşya başına bir kez.
    /// </summary>
    public InventoryOutcome Reroll(ContentPack pack, Guid itemId, DateTimeOffset now)
    {
        if (!IsStarted)
        {
            return new InventoryOutcome(GameActionError.NotStarted);
        }

        if (IntroBlocks() is { } intro)
        {
            return new InventoryOutcome(intro);
        }

        Sync(pack, now);
        var generation = Generation!;
        var item = Items.SingleOrDefault(i => i.Id == itemId);
        if (item == null)
        {
            return new InventoryOutcome(GameActionError.UnknownItem);
        }

        if (item.EquippedHeroId is { } wearer && Busy(wearer) is { } busy)
        {
            return new InventoryOutcome(busy, wearer);
        }

        var anvil = new BlackAnvil(pack);
        var core = ItemSnapshot.From(item).ToCore(pack);
        if (!anvil.CanReroll(core))
        {
            return new InventoryOutcome(GameActionError.CannotReroll);
        }

        var cost = anvil.RerollCost(core);
        if (cost > generation.Embers)
        {
            return new InventoryOutcome(GameActionError.NotEnoughEmbers);
        }

        var rng = Account.Kol.Reroll(item.InstanceId, (ulong)item.RerollCount).CreateRandom();
        var result = anvil.Reroll(core, rng);
        ResourceRules.SpendEmbers(generation, result.Cost, EmberSink.Reroll);
        StoryRules.RecordRerolls(Stats!, 1);
        item.Apply(result.Item);
        foreach (var e in result.Events.Where(e => e.Kind == AnvilEventKind.ExcessiveReroll))
        {
            RecordBlackening(BlackeningOccurrence.ExcessiveReroll(e.Item), now);
        }

        // Crow'un tepkisi sayaca göre (F3-03 eşikleri); istemciye sayaç değil yalnızca bandı gider.
        return new InventoryOutcome(GameActionError.None, Item: item,
            Anvil: new AnvilOutcome(AnvilAction.Reroll, item.Id, 0, result.Cost, item, RerollTones.Of(item.RerollCount)));
    }

    /// <summary>Kahraman bir seferde (toplanana kadar) ya da açık boss oturumunda mı: hangisinde olduğunu döner.</summary>
    private GameActionError? Busy(Guid heroId)
    {
        if (InBossBattle(heroId))
        {
            return GameActionError.HeroInBossBattle;
        }

        if (Deep?.Team.Any(m => m.HeroId == heroId) == true)
        {
            return GameActionError.HeroOnDeepExpedition;
        }

        return Expeditions.Any(e => e.Team.Any(m => m.HeroId == heroId)) ? GameActionError.HeroOnOrdinaryExpedition : null;
    }
}
