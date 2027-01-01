using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Determinism;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Trust;
using ErlikBorcu.Domain.Accounts;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Rules;
using Hero = ErlikBorcu.Domain.Game.Hero;
using ErlikBorcu.Infrastructure.Persistence;

namespace ErlikBorcu.Infrastructure.Tests;

/// <summary>Her tablodan en az bir satır taşıyan bir hesap; satırlar yalnızca Domain kurallarıyla kurulur.</summary>
public sealed class TestWorld
{
    public static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    private static readonly Lazy<ContentPack> Pack = new(DeterminismSuite.LoadPack);

    private TestWorld()
    {
    }

    public Account Account { get; private set; } = null!;

    public GenerationStart First { get; private set; } = null!;

    public Generation Generation => First.Generation;

    public Blackening Blackening { get; private set; } = null!;

    public List<KaralikLogEntry> KaralikLog { get; } = new();

    public Hero Buried { get; private set; } = null!;

    public Hero Alive { get; private set; } = null!;

    public GraveyardEntry Stone { get; private set; } = null!;

    public StoryChoice Floor3 { get; private set; } = null!;

    public TamuLord Lord { get; private set; } = null!;

    public InventoryItem Item { get; private set; } = null!;

    public ItemInstance ItemCore { get; private set; } = null!;

    public WorldFlag Flag { get; private set; } = null!;

    public AccountResources Resources { get; private set; } = null!;

    public DailyBudget Budget { get; private set; } = null!;

    public LodgeState Lodge { get; private set; } = null!;

    public DailyCounters Counters { get; private set; } = null!;

    /// <summary>Kapıda bekleyen alt sınır kahramanı (F2-08).</summary>
    public DoorHero Door { get; private set; } = null!;

    public static ItemInstance NewItem(ulong seed) => new ItemGenerator(Pack.Value).Generate(Pack.Value.Layers[0], new XorShift128Plus(seed));

    public static TestWorld Build()
    {
        var w = new TestWorld();
        var now = Now;
        w.Account = new Account(Guid.NewGuid(), now);
        w.First = LineageRules.StartFirst(w.Account.Id, "Er", now);
        var g = w.Generation;
        var stats = w.First.Stats;

        w.Alive = new Hero(Guid.NewGuid(), w.Account.Id, g.Id, "hero_0001", "Ağlayan Bey", HeroClass.Vanguard, isStory: true, now);
        w.Buried = new Hero(Guid.NewGuid(), w.Account.Id, g.Id, "hero_0002", "Kurt", HeroClass.Wolf, isStory: false, now);
        HeroRules.RecordTrust(w.Alive, HeroTrust.None.Apply(HeroTrustEvent.RestScene).Apply(HeroTrustEvent.BossVictory));
        w.Stone = GraveyardRules.Bury(w.Buried, stats, deathLayer: 4, memoryBonusPermille: 20, now);

        w.Blackening = Blackening.FirstGeneration()
            .Apply(BlackeningOccurrence.BuryFallenHero(new HeroId(w.Buried.ContentId)), out _)
            .Apply(BlackeningOccurrence.Floor3Sacrifice, out _);
        w.KaralikLog.AddRange(KaralikRules.Record(w.First.Karalik, g, w.Blackening, now));

        ResourceRules.GainEmbers(g, 500, EmberSource.Expedition);
        ResourceRules.SpendEmbers(g, 120, EmberSink.Reroll);
        ResourceRules.GainSoulEssence(g, 7, SoulEssenceSource.Floor3Sacrifice);
        ResourceRules.RecordYsoldeTrust(g, YsoldeTrust.NotYetArrived.Arrive().Apply(YsoldeTrustEvent.AnswerQuestion, out _));
        StoryRules.RecordRerolls(stats, 3);
        StoryRules.RecordLie(stats);
        w.Floor3 = StoryRules.Choose(g, Array.Empty<StoryChoice>(), StoryChoiceId.Floor3, "kurban", now);

        w.Lord = new TamuLord(Guid.NewGuid(), w.Account.Id, 8, TamuLordKind.Written, null, now);
        w.ItemCore = NewItem(42).WithHeroTrace(new HeroId(w.Alive.ContentId)).AsHeirloom();
        w.Item = new InventoryItem(Guid.NewGuid(), w.Account.Id, g.Id, w.ItemCore, now);
        w.Item.Equip(w.Alive.Id);
        w.Flag = new WorldFlag(w.Account.Id, "ledger.page_1", "open", now);
        w.Resources = new AccountResources(w.Account.Id);
        w.Resources.AddIncense(3);
        w.Resources.ExtendWellLamp(TimeSpan.FromDays(7), now);
        w.Budget = new DailyBudget(w.Account.Id, 0, gameDay: 20817, nowUtcMinute: 29_977_920);
        w.Budget.Set(20817, 240, 29_978_160, 29_977_920);
        w.Lodge = new LodgeState(w.Account.Id);
        w.Counters = new DailyCounters(w.Account.Id, 20817);
        w.Counters.TryRecordAd();
        w.Door = new DoorHero(w.Account.Id, g.Id, DoorHeroKind.Floor, 20817, 1, 1,
            new ErlikBorcu.Core.Lodge.TemplateHero(new HeroId("hero_0003"), HeroClass.Hunter, "Sarya", "çoban", "Kaybettiğini geri istiyor.", "Sürüsünü yitirdi."),
            now);
        return w;
    }

    public void AddTo(ErlikDbContext db)
    {
        db.Accounts.Add(Account);
        db.Generations.Add(First.Generation);
        db.Set<Karalik>().Add(First.Karalik);
        db.Set<KaralikLogEntry>().AddRange(KaralikLog);
        db.GenerationStats.Add(First.Stats);
        db.Heroes.AddRange(Alive, Buried);
        db.Graveyard.Add(Stone);
        db.StoryChoices.Add(Floor3);
        db.TamuLords.Add(Lord);
        db.Items.Add(Item);
        db.WorldFlags.Add(Flag);
        db.AccountResources.Add(Resources);
        db.DailyBudgets.Add(Budget);
        db.LodgeStates.Add(Lodge);
        db.DailyCounters.Add(Counters);
        db.DoorHeroes.Add(Door);
    }
}
