using System.Globalization;
using System.Text.Json;
using ErlikBorcu.Core.Barks;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Expeditions.Deep;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;

namespace ErlikBorcu.Application.Sync;

/// <summary>Oyun durumunun istemciye giden özeti (<see cref="SyncResponse"/>). Domain varlıkları burada DTO'ya çevrilir.</summary>
public static class GameSummary
{
    /// <summary>Yanıt gövdesi: snake_case (Api'nin JSON ayarıyla aynı). Saklanan eylem yanıtları da bununla yazılır.</summary>
    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>Bekleyen ölüm kararı varken açılmayan eylemler.</summary>
    public static readonly IReadOnlyList<string> DeathDecisionLocks = new[] { "start_deep" };

    public static SyncResponse Build(GameState state, ContentPack pack, DateTimeOffset now, CollectOutcome? collected = null,
        AnvilOutcome? anvil = null, BossResult? boss = null, DoorOutcome? door = null, IncenseOutcome? incense = null)
    {
        var generation = state.Generation!;
        var tier = state.Tier ?? BlackeningTier.Er;
        var day = GameDay.FromUtcSeconds(now.ToUnixTimeSeconds());
        var resources = state.Resources!;
        var lamp = state.WellLampAt(now);
        var processed = state.LastSync?.Queues.ToDictionary(q => q.QueueIndex, q => q.MinutesProcessed) ?? new Dictionary<int, long>();
        var pending = state.PendingDeaths.Select(h => h.Id).ToArray();
        var prices = new AnvilPricing(pack);
        ItemView Item(InventoryItem i) => GameSummary.Item(i, prices);

        return new SyncResponse(
            state.Account.StateVersion,
            now,
            pack.ContentVersion,
            day.Number,
            DateTimeOffset.FromUnixTimeSeconds(new GameDay(day.Number + 1).StartUtcSeconds),
            new GenerationView(generation.Number, generation.HeirName, generation.Embers, generation.DescentNumber, state.EmberMultiplier.Raw),
            // Kanon kuralı 12: Karalıktan istemciye yalnızca Karga'nın hitabı ve aynadaki yüz gider (ikisi de kademenin adı).
            // Sayı, kademenin sırası ve alan adında karalık geçmez (F2-07). Tek istisna final ekranı (F5-05, henüz yok).
            Snake(BlackeningTiers.AddressOf(tier)),
            Snake(BlackeningTiers.MirrorOf(tier)),
            new WellLampView(lamp, resources.WellLampPermanent, resources.WellLampPermanent ? null : resources.WellLampUntil,
                ExpeditionQueue.OfflineCap(lamp)),
            RosterOrder(state.Heroes.Where(h => !h.IsGone)).Select(h => new HeroView(h.Id, h.Name, Snake(h.Class), Snake(h.Status), h.Trust, h.IsStory))
                .ToArray(),
            InventoryOrder(state.Items).Select(Item).ToArray(),
            state.Queues.Select(q => Queue(state, pack, now, q, day, processed)).ToArray(),
            Deep(state, pack, now),
            new LocksView(pending.Length > 0, pending, pending.Length > 0 ? DeathDecisionLocks : Array.Empty<string>()),
            collected == null
                ? null
                : new CollectedView(Snake(collected.Kind), collected.QueueIndex, collected.Defeated, collected.Embers,
                    InventoryOrder(collected.Items).Select(Item).ToArray(), collected.Returned.Select(r => new HeroReturnView(r.HeroId, Snake(r.Status))).ToArray(),
                    collected.Fallen),
            anvil == null
                ? null
                : new AnvilView(Snake(anvil.Action), anvil.ItemId, anvil.EmbersGained, anvil.EmbersSpent,
                    anvil.Result == null ? null : Item(anvil.Result), anvil.Tone is { } tone ? RerollTones.Name(tone) : null, anvil.PageWritten),
            pack.Layers.Select(l => Floor(state, l.Id.Value)).ToArray(),
            BossSession(state, pack),
            boss == null ? null : BossResult(boss, Item),
            new LodgeView(state.RosterCount, state.BaseRoster, state.LodgeSlots, state.Door.Select(d => new DoorHeroView(d.Id, Snake(d.Kind), d.Name,
                Snake(d.Class), d.Profession, d.Wish, d.Origin, d.ArrivedAt)).ToArray()),
            door?.DoorHero == null ? null : new DoorResultView(door.DoorHero.Id, Snake(door.DoorHero.Status), door.Hero?.Id, door.Departed),
            state.Graveyard.Select(g => new GraveView(g.HeroId, g.Name, Snake(g.Class), g.Generation, g.DeathLayer, g.BuriedAt)).ToArray(),
            state.BarkSeedOf(day).Value.ToString("x16", CultureInfo.InvariantCulture),
            Intro(state, pack, now),
            Ledger(state),
            new IncenseView(state.IncenseHeld, RoadIncense.Minutes),
            incense == null ? null : new IncenseUsedView(incense.QueueIndex, incense.Minutes, Snake(incense.Status)),
            state.Confrontations.Select(c => Confrontation(state, c)).ToArray());
    }

    /// <summary>Kuyruk: bugün kalan bütçe, son işlenen dakika, sefer ve bir tütsünün şimdi tamamlayacağı (Core'un önizlemesi).</summary>
    private static QueueView Queue(GameState state, ContentPack pack, DateTimeOffset now, Domain.Game.DailyBudget q, GameDay day,
        IReadOnlyDictionary<int, long> processed)
    {
        var incense = state.PreviewIncense(pack, q.QueueIndex, now);
        return new QueueView(q.QueueIndex,
            ExpeditionQueue.DailyBudgetMinutes - (q.GameDay == day.Number ? q.UsedMinutes : 0),
            processed.GetValueOrDefault(q.QueueIndex),
            Expedition(pack, state.ExpeditionIn(q.QueueIndex)),
            incense.Minutes,
            incense.Closed == IncenseClosedReason.None ? null : Snake(incense.Closed));
    }

    private static IntroView Intro(GameState state, ContentPack pack, DateTimeOffset now)
    {
        var generation = state.Generation!;
        var tutorial = generation.IntroStep == IntroStep.TutorialExpedition && generation.IntroHeroId is { } hero
            ? new TutorialView(hero, TutorialExpedition.LayerOf(pack).Id.Value, TutorialExpedition.DurationSeconds, generation.TutorialStartedAt,
                state.TutorialEndsAt, state.TutorialFinishedAt(now))
            : null;
        return new IntroView(Snake(generation.IntroStep), Snake(generation.IntroVariant), state.StoryMoment, tutorial);
    }

    /// <summary>
    /// Envanterin bütün yanıtlardaki tek sırası (F3-01): kazanılma anı, aynı anda düşenlerde Core'un eşya kimliği (seed'den
    /// türer, düşüş sırasıyla artar; yanıta girmez). Opak kimlik rastgeledir: sıra ona bağlı olsaydı aynı seed ve aynı girdiyle
    /// iki hesabın yanıtı farklı çıkardı. Eylem yanıtı bellekteki durumdan, /sync veritabanından kurulur (GameStore aynı sırayla
    /// yükler); an mikrosaniyeye kesilir (PostgreSQL timestamptz'nin çözünürlüğü), yoksa bellekteki 100 ns'lik fark iki yanıtın
    /// sırasını ayırırdı. İstemci listeyi kendisi sıralamaz.
    /// </summary>
    public static IEnumerable<InventoryItem> InventoryOrder(IEnumerable<InventoryItem> items) =>
        items.OrderBy(i => Microseconds(i.CreatedAt)).ThenBy(i => i.InstanceId).ThenBy(i => i.Id);

    /// <summary>Kadronun bütün yanıtlardaki tek sırası: kadroya giriş anı, sonra içerik kimliği ve opak kimlik.</summary>
    public static IEnumerable<Domain.Game.Hero> RosterOrder(IEnumerable<Domain.Game.Hero> heroes) =>
        heroes.OrderBy(h => Microseconds(h.CreatedAt)).ThenBy(h => h.ContentId, StringComparer.Ordinal).ThenBy(h => h.Id);

    private static long Microseconds(DateTimeOffset at) => at.UtcTicks / 10;

    public static string Snake<T>(T value)
        where T : struct, Enum => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    /// <summary>
    /// Defter (F3-07): Paid satırları ve sayfalar, kol boyunca sırasıyla; her biri yazıldığı kuşağın numarasıyla. Sayfa
    /// yalnızca anının kimliğini taşır; metin ve atanın gerçek adı istemcinin içerik paketinde.
    /// </summary>
    private static LedgerView Ledger(GameState state) =>
        new(state.LedgerPaid.Select(r => new LedgerPaidView(r.Number, Snake(r.Source), r.ItemId, r.Slot is { } slot ? Snake(slot) : null,
                r.Rarity is { } rarity ? Snake(rarity) : null, r.HeroName, r.PageNumber, state.GenerationNumber(r.GenerationId), r.WrittenAt)).ToArray(),
            state.LedgerPages.Select(p => new LedgerPageView(p.Number, Snake(p.Kind), p.MemoryId, p.Ancestor, state.GenerationNumber(p.GenerationId),
                p.WrittenAt)).ToArray());

    private static ItemView Item(InventoryItem i, AnvilPricing prices)
    {
        var price = prices.Of(i);
        return new(i.Id, i.BaseItemId, Snake(i.Slot), Snake(i.Rarity), i.Affixes.Select(a => new AffixView(a.AffixId, a.ValueRaw)).ToArray(), i.SetId,
            i.EquippedHeroId, i.IsHeirloom, Trace(i), price.MeltEmbers, price.RerollCost);
    }

    private static ItemTraceView? Trace(InventoryItem i) => i.TraceKind is not { } kind
        ? null
        : new ItemTraceView(Snake(kind), i.TraceAncestor, i.TraceErlikGeneration, i.TraceHero, i.TraceRead);

    private static LootView Loot(ItemSnapshot i) =>
        new(i.BaseItemId, Snake(i.Slot), Snake(i.Rarity), i.Affixes.Select(a => new AffixView(a.AffixId, a.ValueRaw)).ToArray(), i.SetId);

    private static FloorView Floor(GameState state, string layer)
    {
        var floor = state.FloorOf(layer);
        var depth = floor?.Depth ?? 0;
        var defeated = floor?.BossDefeated ?? false;
        return new FloorView(layer, depth, Depth.FromBasisPoints(depth).IsFull && !defeated, defeated);
    }

    private static BossSessionView? BossSession(GameState state, ContentPack pack)
    {
        if (state.Boss is not { } session)
        {
            return null;
        }

        var battle = state.BattleOf(pack, session);
        var ids = state.Items.ToDictionary(i => i.InstanceId, i => i.Id);
        var team = session.Team.Select(m =>
        {
            var hero = battle.Find(new HeroId(m.ContentId))!;
            return new CombatantView(m.HeroId, m.ContentId, Snake(m.Class), m.Injured, m.Trust, hero.MaxHp, hero.Damage.Raw, hero.Toughness.Raw,
                hero.Speed.Raw, m.Equipment.Select(i => new CombatItemView(ids.TryGetValue(i.InstanceId, out var id) ? id : null, i.BaseItemId,
                    Snake(i.Slot), Snake(i.Rarity), i.Affixes.Select(a => new AffixView(a.AffixId, a.ValueRaw)).ToArray(), i.SetId)).ToArray());
        }).ToArray();
        return new BossSessionView(session.Id, session.LayerId, session.BossId, battle.Boss.Definition.Name,
            state.SeedOf(session).Value.ToString("x16", System.Globalization.CultureInfo.InvariantCulture), session.DifficultyRaw, battle.Boss.MaxHp,
            session.OpenedAt, session.ExpiresAt, team, Snake(battle.IncenseClosedReason),
            state.ConfrontationOf(session) is { } confrontation ? Confrontation(state, confrontation) : null);
    }

    private static BossResultView BossResult(BossResult r, Func<InventoryItem, ItemView> Item) =>
        new(r.SessionId, Snake(r.Status), r.Error, r.ErrorIndex,
            r.Status is BossSessionStatus.Won or BossSessionStatus.Lost ? r.Hash : null, r.Embers, InventoryOrder(r.Items).Select(Item).ToArray(),
            r.Returned.Select(h => new HeroReturnView(h.HeroId, Snake(h.Status))).ToArray(), r.FloorCleared);

    private static ExpeditionView? Expedition(ContentPack pack, OrdinaryExpedition? e)
    {
        if (e == null)
        {
            return null;
        }

        var wave = Waves(pack, e.LayerId, e.Depth);
        return new ExpeditionView(e.LayerId, e.Team.Select(m => m.HeroId).ToArray(), e.EffectiveMinutes, e.MinutesElapsed, e.IsFinished,
            e.IsDefeated, e.Depth, e.Kills, e.Embers, e.Loot.Select(Loot).ToArray(), wave.Current?.Id.Value, wave.Left);
    }

    /// <summary>Seferin dalgası (F3-08; Core: <see cref="ExpeditionWaves"/>): takımın savaştığı dalga ve boss kapısına kalan dalga.</summary>
    private static WaveProgress Waves(ContentPack pack, string layerId, int depth) => ExpeditionWaves.At(pack.GetLayer(new LayerId(layerId)), depth);

    private static ConfrontationView Confrontation(GameState state, Confrontation c) =>
        new(c.SessionId, c.BossId, state.GenerationNumber(c.GenerationId), c.DescentNumber, Snake(c.Kind), c.Lines, c.Summary, c.OpenedAt);

    private static DeepView? Deep(GameState state, ContentPack pack, DateTimeOffset now)
    {
        var deep = state.Deep;
        if (deep == null)
        {
            return null;
        }

        var (slot, progress) = state.DeepAt(pack, now);
        var wave = Waves(pack, deep.LayerId, progress!.Depth.BasisPoints);
        return new DeepView(deep.LayerId, deep.Team.Select(m => m.HeroId).ToArray(), Snake(deep.Telling), DeepRules.DurationMinutes,
            progress.MinutesElapsed, slot.IsFinished(Math.Max(now.ToUnixTimeSeconds(), slot.StartMinute * 60)),
            DateTimeOffset.FromUnixTimeSeconds((deep.StartMinute + DeepRules.DurationMinutes) * 60), progress.Depth.BasisPoints, progress.Kills,
            progress.Embers, progress.Loot.Select(i => Loot(ItemSnapshot.From(i))).ToArray(), Snake(RoadIncense.ClosedReasonFor(ExpeditionKind.Deep)),
            wave.Current?.Id.Value, wave.Left);
    }
}
