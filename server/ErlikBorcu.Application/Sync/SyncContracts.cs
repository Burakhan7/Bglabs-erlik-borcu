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

/// <summary>Yol Tütsüsü (F3-05): kuyruktaki süren sıradan sefere eldeki bir tütsü.</summary>
public sealed record IncenseRequest(long? StateVersion, Guid? RequestId, int? QueueIndex);

/// <summary>Ölüm kararı: "bury" ya da "melt".</summary>
public sealed record DeathDecisionRequest(long? StateVersion, Guid? RequestId, Guid? HeroId, string? Decision);

/// <summary>Kuşan: eşya (opak kimlik), kahraman ve yuva ("weapon", "armor", "ring").</summary>
public sealed record EquipRequest(long? StateVersion, Guid? RequestId, Guid? ItemId, Guid? HeroId, string? Slot);

/// <summary>Çıkar, erit ve reroll: tek eşya (opak kimlik).</summary>
public sealed record ItemRequest(long? StateVersion, Guid? RequestId, Guid? ItemId);

/// <summary>Boss oturumu aç: takım (kahraman kimlikleri, sıradan seferdeki sınırla) ve kat.</summary>
public sealed record BossStartRequest(long? StateVersion, Guid? RequestId, IReadOnlyList<Guid>? HeroIds, string? Layer);

/// <summary>
/// Boss oturumunun girdi kaydı: satır başına bir girdi (<c>kahraman eylem hedef</c>, ör. <c>hero_0001 Skill hero_0002</c>),
/// istemcinin hesapladığı sonuç ("victory" ya da "defeat") ve sonuç hash'i.
/// </summary>
public sealed record BossSubmitRequest(long? StateVersion, Guid? RequestId, Guid? SessionId, IReadOnlyList<string>? Log, string? Outcome, string? Hash);

/// <summary>Oturumu bırak (yenilgi sayılır).</summary>
public sealed record BossAbandonRequest(long? StateVersion, Guid? RequestId, Guid? SessionId);

/// <summary>Kapıdaki kahramanı al ya da geri çevir (opak kimlik, <c>lodge.door[].id</c>).</summary>
public sealed record DoorRequest(long? StateVersion, Guid? RequestId, Guid? DoorHeroId);

/// <summary>
/// Girişin niyeti (F3-04): <c>witness_death</c> (death → name), <c>accept_name</c> (name → first_hero; kapıya hikâyeli
/// kahraman gelir), <c>start_tutorial</c> ve <c>collect_tutorial</c> (tutorial_expedition → first_melt). first_hero ve
/// first_melt adımları mevcut uçlarla geçer: <c>/door/accept</c> ve <c>/inventory/melt</c>.
/// </summary>
public sealed record IntroRequest(long? StateVersion, Guid? RequestId, string? Intent);

/// <summary>Kapıdaki kahramanı kadrodaki birinin (<c>hero_id</c>) yerine al.</summary>
public sealed record DoorReplaceRequest(long? StateVersion, Guid? RequestId, Guid? DoorHeroId, Guid? HeroId);

/// <summary>
/// Oyun özeti. Karalıktan yalnızca <c>crow_address</c> (Karga'nın hitabı: er, erlik, master, master_low_voice) ve
/// <c>mirror_face</c> (aynadaki yüz: own_face, anvil_soot, fathers_lines, unknown_face) gider. İkisi de kademenin adıdır;
/// sayı ve kademe sırası gitmez (kanon kuralı 12, F2-07).
/// <para><c>bark_seed</c> (F3-03): kuşağın o oyun günündeki replik yaprağı, H(gen, BARK, gün_no); 16 haneli onaltılık
/// (Core: <c>new BarkSeed(değer)</c>). İstemci Crow'un satırını bununla seçer; kök ya da kuşak seed'i gitmez.</para>
/// </summary>
public sealed record SyncResponse(
    long StateVersion,
    DateTimeOffset ServerTime,
    string ContentVersion,
    long GameDay,
    DateTimeOffset NextDayStartsAt,
    GenerationView Generation,
    string CrowAddress,
    string MirrorFace,
    WellLampView WellLamp,
    IReadOnlyList<HeroView> Heroes,
    IReadOnlyList<ItemView> Inventory,
    IReadOnlyList<QueueView> Queues,
    DeepView? Deep,
    LocksView Locks,
    CollectedView? Collected,
    AnvilView? Anvil,
    IReadOnlyList<FloorView> Floors,
    BossSessionView? BossSession,
    BossResultView? BossResult,
    LodgeView Lodge,
    DoorResultView? DoorResult,
    IReadOnlyList<GraveView> Graveyard,
    string BarkSeed,
    IntroView Intro,
    LedgerView Ledger,
    IncenseView Incense,
    IncenseUsedView? IncenseUsed,
    IReadOnlyList<ConfrontationView> Confrontations);

/// <summary>
/// Açılmış bir ata yüzleşmesi (F3-08). <c>kind</c>: <c>scene</c> (kuşakta ataya ilk iniş) ya da <c>greeting</c> (Redescent
/// karşılaması). <c>lines</c> PC'de, <c>summary</c> mobilde okunur; ikisi de içerik kimlikleridir (yuzlesmeler.csv), metni
/// istemci içerikten okur. Karşılamanın hangi durumla seçildiği, Blackening ve kademe yanıtta yoktur. <c>descent</c>: kuşağın
/// iniş_no'su (0'dan, <c>generation.descent</c> gibi).
/// </summary>
public sealed record ConfrontationView(Guid Session, string Boss, int Generation, int Descent, string Kind, IReadOnlyList<string> Lines,
    IReadOnlyList<string> Summary, DateTimeOffset OpenedAt);

/// <summary>
/// Yol Tütsüsü (F3-05): elde bekleyen tütsü ve bir tütsünün tamamladığı süre (kanon: 120 dk). Tütsü satın alınır (F8); bu
/// yanıtta satış bilgisi yoktur. Eldeki yoksa istemci tütsü düğmesini göstermez.
/// </summary>
public sealed record IncenseView(int Held, int Minutes);

/// <summary>Yalnızca tütsü yanıtında: kuyruk, anında tamamlanan dakika, <c>completed</c> (120) ya da <c>partial</c> (kalanın tamamı).</summary>
public sealed record IncenseUsedView(int QueueIndex, int Minutes, string Status);

/// <summary>
/// Giriş (F3-04). <c>step</c>: death, name, first_hero, tutorial_expedition, first_melt ya da done; <c>variant</c>:
/// first_generation (kısa giriş F6'da). <c>story_moment</c>: hikâye anı, istemcinin satış kilidi: giriş sürerken ve giriş
/// bittikten sonra ikinci dönüş toplanana kadar true; o sürede hiçbir teklif, rozet, reklam ya da mağaza bildirimi
/// gösterilmez. <c>tutorial</c> yalnızca tutorial_expedition adımında dolu.
/// </summary>
public sealed record IntroView(string Step, string Variant, bool StoryMoment, TutorialView? Tutorial);

/// <summary>
/// Öğretici sefer: kahraman, kat, süre (saniye; yer tutucu), başlangıç ve bitiş anı (başlamadıysa boş), bitti mi. Kor,
/// ganimet ve kormos yalnızca toplamada (<c>collected</c>, kind <c>tutorial</c>) görünür.
/// </summary>
public sealed record TutorialView(Guid Hero, string Layer, int DurationSeconds, DateTimeOffset? StartedAt, DateTimeOffset? EndsAt, bool Finished);

/// <summary>
/// Ledger of Debt (F3-04, F3-07): Paid sütunu ve sayfalar, kol boyunca sırasıyla. Defter kuşaktan kuşağa bütün sayfalarıyla
/// geçer. Yalnızca Paid vardır; borcun öteki sütunu bu sürümde hiçbir yanıtta yoktur.
/// </summary>
public sealed record LedgerView(IReadOnlyList<LedgerPaidView> Paid, IReadOnlyList<LedgerPageView> Pages);

/// <summary>
/// Paid sütununda bir satır (yanında tik): sıra, onu yazan olay (<c>first_melt</c> | <c>melt</c> | <c>hero_melt</c>), andığı
/// şey (eşyanın içerik kimliği, yuvası, nadirliği ya da kahramanın adı), eritme sayfa yazdıysa sayfanın numarası, kuşak ve an.
/// </summary>
public sealed record LedgerPaidView(int Number, string Source, string? Item, string? Slot, string? Rarity, string? Hero, int? Page,
    int Generation, DateTimeOffset WrittenAt);

/// <summary>
/// Defterin bir sayfası: sıra, tür (<c>ancestor_memory</c>; sonraki türler F4'te), anının içerik kimliği (<c>ani_…</c>; metni
/// istemci içerik paketinden okur), anısı yazılan ata (sözlük kimliği), kuşak ve an.
/// </summary>
public sealed record LedgerPageView(int Number, string Kind, string? Memory, string? Ancestor, int Generation, DateTimeOffset WrittenAt);

/// <summary>
/// Mezarlıktaki taş (F3-02): gömülen kahramanın kimliği, adı, sınıfı, gömüldüğü kuşağın numarası, öldüğü kat ve gömülme anı.
/// Mezarlık hesaba bağlıdır; önceki kuşakların taşları da gelir. Sıra gömülme sırasıdır.
/// </summary>
public sealed record GraveView(Guid Hero, string Name, string Class, int Generation, int DeathLayer, DateTimeOffset BuriedAt);

/// <summary>
/// Konak ve kapı (F2-08). <c>roster</c>: kadro (yaşayan ve yaralı); <c>base_roster</c>: temel sayı, açık sefer yuvalarını
/// aynı anda dolduran kahraman sayısı (altındaysa her dönüşte kapıya bir kahraman gelir); <c>slots</c>: konaktaki yuva.
/// </summary>
public sealed record LodgeView(int Roster, int BaseRoster, int Slots, IReadOnlyList<DoorHeroView> Door);

/// <summary>Kapıda bekleyen şablon kahraman. <c>kind</c>: daily (günlük, gün dönünce yerini yenisi alır) ya da floor (kadro alt sınırı).</summary>
public sealed record DoorHeroView(Guid Id, string Kind, string Name, string Class, string Profession, string Wish, string Origin,
    DateTimeOffset ArrivedAt);

/// <summary>Kapı eyleminin sonucu: <c>status</c> accepted ya da declined; alınan kahraman ve yerine ayrılan kahraman.</summary>
public sealed record DoorResultView(Guid DoorHero, string Status, Guid? Hero, Guid? Departed);

/// <summary><c>ember_multiplier</c>: yeni seferin kor çarpanı, ham Fixed (1.0 = 1_000_000).</summary>
public sealed record GenerationView(int Number, string HeirName, long Embers, int Descent, long EmberMultiplier);

public sealed record WellLampView(bool Active, bool Permanent, DateTimeOffset? Until, int OfflineCapMinutes);

/// <summary>Kadrodaki kahraman: durum alive, wounded (sonraki seferinde %20 zayıf) ya da fallen (karar bekliyor).</summary>
public sealed record HeroView(Guid Id, string Name, string Class, string Status, int Trust, bool Story);

/// <summary>
/// Envanterdeki eşya; <c>id</c> sunucunun verdiği opak kimlik. <c>melt_embers</c>: eritmenin vereceği kor; <c>reroll_cost</c>:
/// bir sonraki reroll'un bedeli, dövülemiyorsa null (F3-06, Core'un <c>AnvilBalance</c>'ı; ekran hesaplamaz).
/// </summary>
public sealed record ItemView(Guid Id, string? Item, string Slot, string Rarity, IReadOnlyList<AffixView> Affixes, string? Set,
    Guid? EquippedHero, bool Heirloom, ItemTraceView? Trace, long MeltEmbers, long? RerollCost);

/// <summary>
/// Eşyanın izi (F3-05, eşya kartı): <c>kind</c> ancestor (Tamu'daki bir ata: <c>ancestor</c> sözlük kimliği; ya da soyun
/// önceki bir Erlik'i: <c>erlik_generation</c>) ya da hero (kahraman: <c>hero</c> adı). <c>read</c>: iz okundu mu.
/// </summary>
public sealed record ItemTraceView(string Kind, string? Ancestor, int? ErlikGeneration, string? Hero, bool Read);

/// <summary>
/// Sıradan kuyruk. <c>incense_minutes</c>: bir tütsünün şimdi tamamlayacağı dakika (Core: 120, kalan bütçe ya da seferin
/// kalanı daha azsa o kadar); <c>incense_closed</c>: kapalıysa gerekçe (<c>no_running_expedition</c>, <c>budget_exhausted</c>).
/// </summary>
public sealed record QueueView(int Index, long BudgetRemainingMinutes, long MinutesProcessed, ExpeditionView? Expedition, int IncenseMinutes,
    string? IncenseClosed);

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
    IReadOnlyList<LootView> Loot,
    string? Wave,
    int WavesLeft);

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
    IReadOnlyList<LootView> Loot,
    string IncenseClosed,
    string? Wave,
    int WavesLeft);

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
/// kazanılan kor (eritme), ödenen bedel (reroll) ve reroll'da eşyanın yeni hali. <c>crow_tone</c> (reroll): Crow'un tepkisinin
/// bandı, mocking | waning | uneasy; sayaç gitmez (F3-06). <c>page_written</c> (eritme): Ledger'a yazılan sayfanın numarası.
/// </summary>
public sealed record AnvilView(string Action, Guid Item, long EmbersGained, long EmbersSpent, ItemView? Result, string? CrowTone,
    int? PageWritten);

/// <summary>Bir katın bu inişteki ilerlemesi: derinlik onbinde bir (10000 = %100), boss kapısı açık mı, boss yenildi mi.</summary>
public sealed record FloorView(string Layer, int Depth, bool BossGateOpen, bool BossDefeated);

/// <summary>
/// Açık boss oturumu. <c>boss_seed</c> bu oturumun savaş yaprağıdır (16 haneli onaltılık; Core: <c>new BossSeed(değer)</c>);
/// istemci savaşı Core'la bununla oynar. İstemciye giden tek seed budur: kol_seed ve başka yapraklar gitmez. Takım
/// oturum açılırken dondurulan haldir (stat, yaralılık, kuşam, güven); savaş yalnızca bu takımla doğrulanır.
/// </summary>
public sealed record BossSessionView(Guid Id, string Layer, string Boss, string BossName, string BossSeed, long Difficulty, long BossMaxHp,
    DateTimeOffset OpenedAt, DateTimeOffset ExpiresAt, IReadOnlyList<CombatantView> Team, string IncenseClosed, ConfrontationView? Confrontation);

/// <summary>
/// Dondurulan takımın bir üyesi. <c>combat_id</c> girdi kaydında kahramanın adıdır (içerik kimliği). Statlar Core'un
/// savaş başında hesapladığı değerlerdir (ham Fixed; can tamsayı).
/// </summary>
public sealed record CombatantView(Guid Hero, string CombatId, string Class, bool Injured, int Trust, long MaxHp, long Damage, long Toughness,
    long Speed, IReadOnlyList<CombatItemView> Equipment);

/// <summary>Dondurulan kuşamdaki eşya; <c>id</c> envanterdeki opak kimlik (eşya artık yoksa boş).</summary>
public sealed record CombatItemView(Guid? Id, string? Item, string Slot, string Rarity, IReadOnlyList<AffixView> Affixes, string? Set);

/// <summary>
/// Kapanan oturumun sonucu (yalnızca submit ve abandon yanıtında). <c>status</c>: won, lost, rejected (kayıt geçersiz ya
/// da sonuç/hash tutmadı; ödül yok, yenilgi), abandoned. Rette <c>error</c> sebebi, <c>error_index</c> kaydın bozulduğu
/// adımı (0'dan; kayıt eksikse kayıt uzunluğu) verir. <c>hash</c> yalnızca doğrulanmış sonuçta (won, lost) döner.
/// </summary>
public sealed record BossResultView(Guid Session, string Status, string? Error, int? ErrorIndex, string? Hash, long Embers,
    IReadOnlyList<ItemView> Items, IReadOnlyList<HeroReturnView> Returned, bool FloorCleared);
