using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Expeditions.DailyBudget;
using ErlikBorcu.Core.Lodge;
using ErlikBorcu.Domain.Game.Rules;

namespace ErlikBorcu.Domain.Game;

/// <summary>
/// Girişte istemcinin gönderdiği niyet (<c>/intro/advance</c>). Her niyet yalnızca kendi adımında geçerlidir; başka adımda
/// 409 <c>intro_step_mismatch</c> (sonraki adımın niyeti atlamadır, öncekininki geri almadır).
/// </summary>
public enum IntroIntent
{
    /// <summary>death → name: babanın ölümü görüldü.</summary>
    WitnessDeath = 0,

    /// <summary>name → first_hero: Crow adı verdi; kapı çalınır (hikâyeli kahraman kapıya gelir).</summary>
    AcceptName = 1,

    /// <summary>tutorial_expedition: öğretici sefer başlar (bir kez; ikincisi 409 <c>tutorial_already_started</c>).</summary>
    StartTutorial = 2,

    /// <summary>tutorial_expedition → first_melt: sefer bitti, kahraman eşyayla döner.</summary>
    CollectTutorial = 3,
}

/// <summary>Giriş niyetinin sonucu: öğretici seferin dönüşü (toplamada) ve kapıya gelen kahraman (name'de).</summary>
public sealed record IntroOutcome(GameActionError Error, CollectOutcome? Collected = null, DoorHero? DoorHero = null)
{
    public bool Accepted => Error == GameActionError.None;
}

/// <summary>
/// Night of Inheritance (F3-04): ilk kuşağın ilk on dakikası. Adımlar sunucuda tutulur (<see cref="Generation.IntroStep"/>,
/// yazan <see cref="IntroRules"/>); istemci yalnızca niyet gönderir. Giriş sürerken yalnızca adımın kendi eylemi açıktır:
/// first_hero'da kapıdaki hikâyeli kahramanı almak (<c>/door/accept</c>), first_melt'te eşyayı eritmek
/// (<c>/inventory/melt</c>); başka her oyun eylemi 409 <c>intro_in_progress</c>.
/// <para>Öğretici sefer günlük bütçeden düşmez (kuyruğa girmez), Kuyu Kandili'ne bakmaz, yenilmez, kat derinliği yazmaz;
/// savaş ve ganimet Core'dan (<see cref="TutorialExpedition"/>, seed <c>gen.Intro()</c>).</para>
/// </summary>
public sealed partial class GameState
{
    private readonly List<LedgerPage> _ledgerPages = new();
    private readonly List<LedgerPaidRow> _ledgerPaid = new();

    /// <summary>Defterin sayfaları (kol boyunca), sırasıyla.</summary>
    public IReadOnlyList<LedgerPage> LedgerPages => _ledgerPages.OrderBy(p => p.Number).ToList();

    /// <summary>Defterin Paid sütunu (kol boyunca), sırasıyla.</summary>
    public IReadOnlyList<LedgerPaidRow> LedgerPaid => _ledgerPaid.OrderBy(r => r.Number).ToList();

    /// <summary>
    /// Hikâye anı (kanon: bu on dakikada ve girişi izleyen ilk Ancestral Yard dönüşünde hiçbir teklif, rozet, reklam ya da
    /// mağaza bildirimi görünmez). Giriş sürerken ve giriş bittikten sonra ikinci dönüş toplanana kadar true. Girişi
    /// migration'la bitmiş sayılan kuşaklarda false.
    /// </summary>
    public bool StoryMoment =>
        Generation is { } g && (g.IntroStep != IntroStep.Done ||
            (g.IntroReturnsAtDone is { } done && (Lodge?.Returns ?? 0) - done < 2));

    /// <summary>Öğretici seferin bittiği an (başlamadıysa boş).</summary>
    public DateTimeOffset? TutorialEndsAt => Generation?.TutorialStartedAt?.AddSeconds(TutorialExpedition.DurationSeconds);

    public bool TutorialFinishedAt(DateTimeOffset now) =>
        Generation?.TutorialStartedAt is { } start && TutorialExpedition.IsFinished(start.ToUnixTimeSeconds(), now.ToUnixTimeSeconds());

    public IntroOutcome AdvanceIntro(ContentPack pack, IntroIntent intent, DateTimeOffset now)
    {
        if (!IsStarted)
        {
            return new IntroOutcome(GameActionError.NotStarted);
        }

        Sync(pack, now);
        var generation = Generation!;
        if (generation.IntroStep == IntroStep.Done)
        {
            return new IntroOutcome(GameActionError.IntroDone);
        }

        var step = intent switch
        {
            IntroIntent.WitnessDeath => IntroStep.Death,
            IntroIntent.AcceptName => IntroStep.Name,
            IntroIntent.StartTutorial or IntroIntent.CollectTutorial => IntroStep.TutorialExpedition,
            _ => throw new ArgumentOutOfRangeException(nameof(intent)),
        };
        if (generation.IntroStep != step)
        {
            return new IntroOutcome(GameActionError.IntroStepMismatch);
        }

        switch (intent)
        {
            case IntroIntent.WitnessDeath:
                IntroRules.Advance(generation, IntroStep.Death);
                return new IntroOutcome(GameActionError.None);
            case IntroIntent.AcceptName:
                IntroRules.Advance(generation, IntroStep.Name);
                return new IntroOutcome(GameActionError.None, DoorHero: IntroHeroArrives(pack, now));
            case IntroIntent.StartTutorial:
                if (generation.TutorialStartedAt != null)
                {
                    return new IntroOutcome(GameActionError.TutorialAlreadyStarted);
                }

                IntroRules.StartTutorial(generation, now);
                return new IntroOutcome(GameActionError.None);
            default:
                return CollectTutorial(pack, now);
        }
    }

    /// <summary>Giriş sürüyorsa eylemin sebebi (<paramref name="allowed"/> adımında o adımın eylemi açıktır).</summary>
    private GameActionError? IntroBlocks(IntroStep? allowed = null) =>
        Generation is { } g && g.IntroStep != IntroStep.Done && g.IntroStep != allowed ? GameActionError.IntroInProgress : null;

    /// <summary>first_hero: kapıdaki hikâyeli kahraman kadroya alınır, giriş öğretici sefere geçer.</summary>
    private DoorOutcome AcceptIntroHero(DoorHero door, DateTimeOffset now)
    {
        if (Generation!.IntroStep != IntroStep.FirstHero)
        {
            return new DoorOutcome(GameActionError.IntroStepMismatch, door);
        }

        var hero = Admit(door, null, now);
        IntroRules.AdmitHero(Generation, hero.Id);
        return new DoorOutcome(GameActionError.None, door, hero);
    }

    /// <summary>first_melt bittiyse: defterin ilk sayfası (Goldblack'in anısı) ve Paid satırı yazılır, giriş biter.</summary>
    private void CompleteIntroWithMelt(ContentPack pack, DateTimeOffset now)
    {
        var generation = Generation!;
        var ancestor = TutorialExpedition.LayerOf(pack).Boss.Glossary.Id.Value;
        var (page, row) = LedgerRules.WriteFirstMelt(Account.Id, generation.Id, _ledgerPages.Count, _ledgerPaid.Count, ancestor, now);
        _ledgerPages.Add(page);
        _ledgerPaid.Add(row);
        _added.Add(page);
        _added.Add(row);
        IntroRules.Complete(generation, LodgeOf().Returns, now);
    }

    /// <summary>
    /// Kapı çalınır: paketin ilk hikâyeli kahramanı (kimlik sırasıyla) dileğiyle gelir. Yer tutucu: gerçek 12 hikâyeli kahraman
    /// ve girişin kahramanı F4-02'de; dilek o zamana kadar [PH] işaretlidir.
    /// </summary>
    private DoorHero IntroHeroArrives(ContentPack pack, DateTimeOffset now)
    {
        var story = pack.Heroes.Where(h => h.Kind == HeroKind.Story).OrderBy(h => h.Id.Value, StringComparer.Ordinal).FirstOrDefault()
            ?? throw new InvalidOperationException("İçerik paketinde hikâyeli kahraman yok: girişin kapısını kimse çalamaz.");
        var hero = new TemplateHero(story.Id, story.Class, TemplateHeroes.RosterName(pack, story), story.Profession, IntroWish(story.Wish),
            story.Origin);
        var day = GameDay.FromUtcSeconds(now.ToUnixTimeSeconds());
        var door = new DoorHero(Account.Id, Generation!.Id, DoorHeroKind.Intro, day.Number, null, LodgeOf().NextDoorHero(), hero, now);
        Door.Add(door);
        _doorHistory.Add(door);
        _added.Add(door);
        return door;
    }

    /// <summary>Yer tutucu dilek: içerikteki dilek [PH] işaretiyle (F4-02'de girişin kahramanının gerçek dileği gelir).</summary>
    public static string IntroWish(string wish) => "[PH] " + wish;

    /// <summary>Öğretici seferin dönüşü: garanti Common eşya envantere, kor kuşağa; kahraman sağlam döner.</summary>
    private IntroOutcome CollectTutorial(ContentPack pack, DateTimeOffset now)
    {
        var generation = Generation!;
        if (generation.TutorialStartedAt == null)
        {
            return new IntroOutcome(GameActionError.NothingToCollect);
        }

        if (!TutorialFinishedAt(now))
        {
            return new IntroOutcome(GameActionError.NotFinished);
        }

        var result = TutorialExpedition.Run(pack, Account.Kol.Gen((ulong)generation.Number).Intro());
        var items = AddLoot(new[] { result.Item }, now);
        GainEmbers(generation, result.Embers, EmberSource.Tutorial);
        IntroRules.CollectTutorial(generation);
        var hero = Heroes.Single(h => h.Id == generation.IntroHeroId);
        var returned = new[] { new HeroReturn(hero.Id, hero.Status) };
        return new IntroOutcome(GameActionError.None,
            new CollectOutcome(GameActionError.None, CollectKind.Tutorial, null, false, result.Embers, items, returned, null));
    }

    private void LoadLedger(GameRecords records)
    {
        _ledgerPages.AddRange(records.LedgerPages);
        _ledgerPaid.AddRange(records.LedgerPaid);
    }
}
