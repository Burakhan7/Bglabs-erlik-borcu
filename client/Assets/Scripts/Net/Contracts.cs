using System;
using System.Collections.Generic;

// Sunucu sözleşmesi (F2-01…F2-08 PR'larında yazılı; sunucuda server/ErlikBorcu.Application/Sync/SyncContracts.cs ve
// server/ErlikBorcu.Api/Auth/AuthEndpoints.cs). JSON snake_case: özellik adları ErlikJson'daki adlandırma kuralıyla çevrilir.
// Sözleşme testi (tools/ErlikBorcu.ClientNet.Tests) gerçek sunucunun yanıtlarını bu tiplere okur ve geri yazar: sunucuda olup
// burada olmayan ya da burada olup sunucuda olmayan alan testi kırar. Karalık için yalnızca crow_address ve mirror_face vardır;
// sayı hiçbir tipte yoktur (F2-07). Durum değerleri (status, slot, rarity…) düz metindir; bilinen değerler Values'ta.
namespace ErlikBorcu.Client.Net.Contracts
{
    // ---------- Kimlik (/auth) ----------

    public sealed class GuestRequest
    {
        public string InstallSecret { get; set; }
    }

    public sealed class LoginRequest
    {
        public string AccountId { get; set; }

        public string InstallSecret { get; set; }
    }

    public sealed class RefreshRequest
    {
        public string RefreshToken { get; set; }
    }

    /// <summary>/auth/guest (201), /auth/login ve /auth/refresh (200). Erişim jetonu 15 dakika, yenileme jetonu günlerce geçerli.</summary>
    public sealed class TokenResponse
    {
        public Guid AccountId { get; set; }

        public string AccessToken { get; set; }

        public DateTimeOffset AccessTokenExpiresAt { get; set; }

        public string RefreshToken { get; set; }

        public DateTimeOffset RefreshTokenExpiresAt { get; set; }

        public string TokenType { get; set; }
    }

    /// <summary>
    /// Hata gövdesi. Kimlik uçlarında yalnızca <c>error</c>; oyun uçlarında ayrıca güncel <c>state_version</c> (reddedilen eylem hiçbir
    /// şey yazmaz) ve çakışan kahraman.
    /// </summary>
    public sealed class ErrorResponse
    {
        public string Error { get; set; }

        public long? StateVersion { get; set; }

        public Guid? Hero { get; set; }
    }

    // ---------- Oyun eylemleri ----------

    /// <summary>/sync: istemcinin bildiği son sürüm; oyun açılmadıysa mirasçının adı. Zaman değeri gönderilmez.</summary>
    public sealed class SyncRequest
    {
        public long StateVersion { get; set; }

        public string HeirName { get; set; }
    }

    /// <summary>
    /// Bütün oyun eylemlerinin ortak alanları: istemcinin gördüğü son sürüm ve istek kimliği. Kimlik niyet başına bir kez üretilir;
    /// ağ hatasında aynı gövde aynı kimlikle yeniden gider, sunucu ikinci isteğe ilk yanıtı verir (F2-04).
    /// </summary>
    public abstract class ActionRequest
    {
        public long StateVersion { get; set; }

        public Guid RequestId { get; set; }
    }

    public sealed class OrdinaryStartRequest : ActionRequest
    {
        public int QueueIndex { get; set; }

        public List<Guid> HeroIds { get; set; }

        public string Layer { get; set; }

        public int DurationMinutes { get; set; }
    }

    /// <summary>Derin sefer; <c>telling</c> risk ekranındaki seçim: "truth" ya da "lie".</summary>
    public sealed class DeepStartRequest : ActionRequest
    {
        public List<Guid> HeroIds { get; set; }

        public string Layer { get; set; }

        public string Telling { get; set; }
    }

    /// <summary>Yol Tütsüsü (F3-05): kuyruktaki süren sıradan sefere eldeki bir tütsü.</summary>
    public sealed class IncenseRequest : ActionRequest
    {
        public int QueueIndex { get; set; }
    }

    /// <summary>Dönüşü topla: "ordinary" (kuyrukla) ya da "deep".</summary>
    public sealed class CollectRequest : ActionRequest
    {
        public string Kind { get; set; }

        public int? QueueIndex { get; set; }
    }

    /// <summary>Ölüm kararı: "bury" ya da "melt".</summary>
    public sealed class DeathDecisionRequest : ActionRequest
    {
        public Guid HeroId { get; set; }

        public string Decision { get; set; }
    }

    /// <summary>Kuşan; yuva "weapon", "armor" ya da "ring".</summary>
    public sealed class EquipRequest : ActionRequest
    {
        public Guid ItemId { get; set; }

        public Guid HeroId { get; set; }

        public string Slot { get; set; }
    }

    /// <summary>Çıkar, erit, reroll: tek eşya (opak kimlik).</summary>
    public sealed class ItemRequest : ActionRequest
    {
        public Guid ItemId { get; set; }
    }

    public sealed class BossStartRequest : ActionRequest
    {
        public List<Guid> HeroIds { get; set; }

        public string Layer { get; set; }
    }

    /// <summary>Girdi kaydı (satır başına <c>kahraman eylem hedef</c>), istemcinin sonucu ("victory"/"defeat") ve sonuç hash'i.</summary>
    public sealed class BossSubmitRequest : ActionRequest
    {
        public Guid SessionId { get; set; }

        public List<string> Log { get; set; }

        public string Outcome { get; set; }

        public string Hash { get; set; }
    }

    public sealed class BossAbandonRequest : ActionRequest
    {
        public Guid SessionId { get; set; }
    }

    public sealed class DoorRequest : ActionRequest
    {
        public Guid DoorHeroId { get; set; }
    }

    /// <summary>
    /// Girişin niyeti (F3-04): witness_death, accept_name, start_tutorial, collect_tutorial. first_hero ve first_melt
    /// adımları kapı ve eritme uçlarıyla geçer.
    /// </summary>
    public sealed class IntroRequest : ActionRequest
    {
        public string Intent { get; set; }
    }

    /// <summary>Girişin niyetleri ve adımları (sunucunun snake_case adları).</summary>
    public static class IntroIntents
    {
        public const string WitnessDeath = "witness_death";
        public const string AcceptName = "accept_name";
        public const string StartTutorial = "start_tutorial";
        public const string CollectTutorial = "collect_tutorial";
    }

    public sealed class DoorReplaceRequest : ActionRequest
    {
        public Guid DoorHeroId { get; set; }

        public Guid HeroId { get; set; }
    }

    // ---------- Oyun özeti (/sync ve her başarılı eylem yanıtı) ----------

    /// <summary>
    /// Oyun özeti. Sunucu karar verir; istemci bunu gösterir. Karalıktan yalnızca <c>crow_address</c> (Karga'nın hitabı) ve
    /// <c>mirror_face</c> (aynadaki yüz) gelir; ikisi de kademenin adıdır, sayı gelmez.
    /// </summary>
    public sealed class SyncResponse
    {
        public long StateVersion { get; set; }

        public DateTimeOffset ServerTime { get; set; }

        public string ContentVersion { get; set; }

        public long GameDay { get; set; }

        public DateTimeOffset NextDayStartsAt { get; set; }

        public GenerationView Generation { get; set; }

        public string CrowAddress { get; set; }

        public string MirrorFace { get; set; }

        public WellLampView WellLamp { get; set; }

        public List<HeroView> Heroes { get; set; }

        /// <summary>Sunucunun sırasıyla (kazanılma anı, sonra kimlik; F3-01). İstemci yeniden sıralamaz.</summary>
        public List<ItemView> Inventory { get; set; }

        public List<QueueView> Queues { get; set; }

        public DeepView Deep { get; set; }

        public LocksView Locks { get; set; }

        /// <summary>Yalnızca toplama yanıtında.</summary>
        public CollectedView Collected { get; set; }

        /// <summary>Yalnızca erit ve reroll yanıtında.</summary>
        public AnvilView Anvil { get; set; }

        public List<FloorView> Floors { get; set; }

        public BossSessionView BossSession { get; set; }

        /// <summary>
        /// Açılmış ata yüzleşmeleri (F3-08), açılış sırasıyla; yeniden okunabilir. Satırlar içerik kimlikleridir (yuzlesmeler.csv),
        /// metni istemci içerikten okur. Hangi karşılamanın neden seçildiği yanıtta yoktur.
        /// </summary>
        public List<ConfrontationView> Confrontations { get; set; }

        /// <summary>Yalnızca boss submit ve abandon yanıtında.</summary>
        public BossResultView BossResult { get; set; }

        public LodgeView Lodge { get; set; }

        /// <summary>Yalnızca kapı eylemi yanıtında.</summary>
        public DoorResultView DoorResult { get; set; }

        /// <summary>Mezarlık (F3-02): hesabın bütün kuşaklarındaki taşlar, gömülme sırasıyla.</summary>
        public List<GraveView> Graveyard { get; set; }

        /// <summary>
        /// Kuşağın o oyun günündeki replik yaprağı (F3-03): 16 haneli onaltılık, Core'da <c>new BarkSeed(değer)</c>. Crow'un
        /// satırı bununla seçilir (BarkEngine); aynı geçmiş ve aynı yaprak aynı satırı verir.
        /// </summary>
        public string BarkSeed { get; set; }

        /// <summary>Giriş (F3-04): adım, sürüm, hikâye anı (satış kilidi) ve öğretici sefer.</summary>
        public IntroView Intro { get; set; }

        /// <summary>Ledger of Debt (F3-04, F3-07): Paid sütunu ve sayfalar, kol boyunca; kuşaktan kuşağa geçer.</summary>
        public LedgerView Ledger { get; set; }

        /// <summary>Yol Tütsüsü (F3-05): eldeki sayı ve bir tütsünün süresi. Satış bilgisi yok.</summary>
        public IncenseView Incense { get; set; }

        /// <summary>Yalnızca tütsü yanıtında: tamamlanan dakika.</summary>
        public IncenseUsedView IncenseUsed { get; set; }
    }

    /// <summary>Elde bekleyen Yol Tütsüsü ve bir tütsünün tamamladığı süre (kanon: 120 dk).</summary>
    public sealed class IncenseView
    {
        public int Held { get; set; }

        public int Minutes { get; set; }
    }

    /// <summary>Tütsünün sonucu: kuyruk, anında tamamlanan dakika, "completed" ya da "partial".</summary>
    public sealed class IncenseUsedView
    {
        public int QueueIndex { get; set; }

        public int Minutes { get; set; }

        public string Status { get; set; }
    }

    /// <summary>
    /// Giriş. <c>Step</c>: death, name, first_hero, tutorial_expedition, first_melt, done. <c>StoryMoment</c>: sunucunun
    /// hikâye anı kararı; istemcinin satış kilidi bununla kapanır (giriş ve girişi izleyen ilk dönüş).
    /// </summary>
    public sealed class IntroView
    {
        public string Step { get; set; }

        public string Variant { get; set; }

        public bool StoryMoment { get; set; }

        /// <summary>Yalnızca tutorial_expedition adımında.</summary>
        public TutorialView Tutorial { get; set; }
    }

    /// <summary>Öğretici sefer: kahraman, kat, süre (saniye), başlangıç ve bitiş anı (başlamadıysa boş), bitti mi.</summary>
    public sealed class TutorialView
    {
        public Guid Hero { get; set; }

        public string Layer { get; set; }

        public int DurationSeconds { get; set; }

        public DateTimeOffset? StartedAt { get; set; }

        public DateTimeOffset? EndsAt { get; set; }

        public bool Finished { get; set; }
    }

    public sealed class LedgerView
    {
        public List<LedgerPaidView> Paid { get; set; }

        public List<LedgerPageView> Pages { get; set; }
    }

    /// <summary>
    /// Paid sütununda bir satır (yanında tik): onu yazan olay (<c>first_melt</c> | <c>melt</c> | <c>hero_melt</c>), eritilen
    /// eşya (içerik kimliği, yuva, nadirlik) ya da kahraman, yazdığı sayfa, kuşak.
    /// </summary>
    public sealed class LedgerPaidView
    {
        public int Number { get; set; }

        public string Source { get; set; }

        /// <summary>Eşyanın içerik kimliği (<c>item_…</c>); üretilmiş eşyada null.</summary>
        public string Item { get; set; }

        public string Slot { get; set; }

        public string Rarity { get; set; }

        /// <summary>Eritilen kahramanın adı (<c>hero_melt</c>).</summary>
        public string Hero { get; set; }

        /// <summary>Bu eritmenin yazdığı sayfanın numarası; yoksa null.</summary>
        public int? Page { get; set; }

        public int Generation { get; set; }

        public DateTimeOffset WrittenAt { get; set; }
    }

    /// <summary>
    /// Defterin bir sayfası (F3-07): tür (<c>ancestor_memory</c>), anının içerik kimliği (metin istemcinin içerik paketinde),
    /// anısı yazılan ata (sözlük kimliği), yazıldığı kuşak ve an.
    /// </summary>
    public sealed class LedgerPageView
    {
        public int Number { get; set; }

        public string Kind { get; set; }

        /// <summary>Anının içerik kimliği (<c>ani_…</c>).</summary>
        public string Memory { get; set; }

        public string Ancestor { get; set; }

        public int Generation { get; set; }

        public DateTimeOffset WrittenAt { get; set; }
    }

    /// <summary>Mezarlıktaki taş: gömülen kahraman, adı, sınıfı, gömüldüğü kuşak, öldüğü kat, gömülme anı.</summary>
    public sealed class GraveView
    {
        public Guid Hero { get; set; }

        public string Name { get; set; }

        public string Class { get; set; }

        public int Generation { get; set; }

        public int DeathLayer { get; set; }

        public DateTimeOffset BuriedAt { get; set; }
    }

    public sealed class LodgeView
    {
        public int Roster { get; set; }

        public int BaseRoster { get; set; }

        public int Slots { get; set; }

        public List<DoorHeroView> Door { get; set; }
    }

    public sealed class DoorHeroView
    {
        public Guid Id { get; set; }

        public string Kind { get; set; }

        public string Name { get; set; }

        public string Class { get; set; }

        public string Profession { get; set; }

        public string Wish { get; set; }

        public string Origin { get; set; }

        public DateTimeOffset ArrivedAt { get; set; }
    }

    public sealed class DoorResultView
    {
        public Guid DoorHero { get; set; }

        public string Status { get; set; }

        public Guid? Hero { get; set; }

        public Guid? Departed { get; set; }
    }

    /// <summary><c>ember_multiplier</c>: ham Fixed (1.0 = 1_000_000).</summary>
    public sealed class GenerationView
    {
        public int Number { get; set; }

        public string HeirName { get; set; }

        public long Embers { get; set; }

        public int Descent { get; set; }

        public long EmberMultiplier { get; set; }
    }

    public sealed class WellLampView
    {
        public bool Active { get; set; }

        public bool Permanent { get; set; }

        public DateTimeOffset? Until { get; set; }

        public int OfflineCapMinutes { get; set; }
    }

    /// <summary>Durum: alive, wounded ya da fallen (karar bekliyor).</summary>
    public sealed class HeroView
    {
        public Guid Id { get; set; }

        public string Name { get; set; }

        public string Class { get; set; }

        public string Status { get; set; }

        public int Trust { get; set; }

        public bool Story { get; set; }
    }

    public sealed class ItemView
    {
        public Guid Id { get; set; }

        public string Item { get; set; }

        public string Slot { get; set; }

        public string Rarity { get; set; }

        public List<AffixView> Affixes { get; set; }

        public string Set { get; set; }

        public Guid? EquippedHero { get; set; }

        public bool Heirloom { get; set; }

        /// <summary>Eşyanın izi (F3-05); izsiz eşyada null.</summary>
        public ItemTraceView Trace { get; set; }

        /// <summary>Eritmenin vereceği kor (F3-06, sunucu Core'dan; ekran hesaplamaz).</summary>
        public long MeltEmbers { get; set; }

        /// <summary>Bir sonraki reroll'un kor bedeli; dövülecek affix yoksa null.</summary>
        public long? RerollCost { get; set; }
    }

    /// <summary>
    /// Eşyanın izi: <c>kind</c> "ancestor" (Tamu'daki bir ata: <c>ancestor</c> sözlük kimliği; ya da soyun önceki bir Erlik'i:
    /// <c>erlik_generation</c>) ya da "hero" (<c>hero</c>: kahramanın içerik kimliği). <c>read</c>: iz okundu mu.
    /// </summary>
    public sealed class ItemTraceView
    {
        public string Kind { get; set; }

        public string Ancestor { get; set; }

        public int? ErlikGeneration { get; set; }

        public string Hero { get; set; }

        public bool Read { get; set; }
    }

    public sealed class QueueView
    {
        public int Index { get; set; }

        public long BudgetRemainingMinutes { get; set; }

        public long MinutesProcessed { get; set; }

        public ExpeditionView Expedition { get; set; }

        /// <summary>Bir tütsünün şimdi tamamlayacağı dakika (sunucunun Core önizlemesi); kapalıysa 0.</summary>
        public int IncenseMinutes { get; set; }

        /// <summary>Tütsü kapalıysa gerekçe: "no_running_expedition" ya da "budget_exhausted"; açıksa null.</summary>
        public string IncenseClosed { get; set; }
    }

    public sealed class ExpeditionView
    {
        public string Layer { get; set; }

        public List<Guid> Team { get; set; }

        public int DurationMinutes { get; set; }

        public int MinutesElapsed { get; set; }

        public bool Finished { get; set; }

        public bool Defeated { get; set; }

        public int Depth { get; set; }

        public long Kills { get; set; }

        public long Embers { get; set; }

        public List<LootView> Loot { get; set; }

        /// <summary>Takımın savaştığı kormos dalgası (F3-08, <c>dlg_…</c>); kapıda ya da katta dalga yoksa null.</summary>
        public string Wave { get; set; }

        /// <summary>Boss'a kalan dalga (şimdiki dahil); kapıda 0. Sunucu verir, istemci derinlikten hesaplamaz.</summary>
        public int WavesLeft { get; set; }
    }

    public sealed class DeepView
    {
        public string Layer { get; set; }

        public List<Guid> Team { get; set; }

        public string Telling { get; set; }

        public int DurationMinutes { get; set; }

        public int MinutesElapsed { get; set; }

        public bool Finished { get; set; }

        /// <summary>Sunucu saatine göre bitiş; kalan süre ServerClock ile hesaplanır, cihaz saatiyle değil.</summary>
        public DateTimeOffset EndsAt { get; set; }

        public int Depth { get; set; }

        public long Kills { get; set; }

        public long Embers { get; set; }

        public List<LootView> Loot { get; set; }

        /// <summary>Tütsünün derin seferde kapalı olma gerekçesi (Core: "deep_expedition").</summary>
        public string IncenseClosed { get; set; }

        /// <summary>Takımın savaştığı kormos dalgası (F3-08); kapıda null.</summary>
        public string Wave { get; set; }

        /// <summary>Boss'a kalan dalga (şimdiki dahil); kapıda 0.</summary>
        public int WavesLeft { get; set; }
    }

    public sealed class LootView
    {
        public string Item { get; set; }

        public string Slot { get; set; }

        public string Rarity { get; set; }

        public List<AffixView> Affixes { get; set; }

        public string Set { get; set; }
    }

    /// <summary>Değer ham Fixed (1.0 = 1_000_000), Core ile aynı.</summary>
    public sealed class AffixView
    {
        public string Affix { get; set; }

        public long Value { get; set; }
    }

    public sealed class LocksView
    {
        public bool PendingDeathDecision { get; set; }

        public List<Guid> PendingDeaths { get; set; }

        public List<string> LockedActions { get; set; }
    }

    public sealed class CollectedView
    {
        public string Kind { get; set; }

        public int? QueueIndex { get; set; }

        public bool Defeated { get; set; }

        public long Embers { get; set; }

        public List<ItemView> Items { get; set; }

        public List<HeroReturnView> Returned { get; set; }

        public Guid? Fallen { get; set; }
    }

    public sealed class HeroReturnView
    {
        public Guid Hero { get; set; }

        public string Status { get; set; }
    }

    public sealed class AnvilView
    {
        public string Action { get; set; }

        public Guid Item { get; set; }

        public long EmbersGained { get; set; }

        public long EmbersSpent { get; set; }

        public ItemView Result { get; set; }

        /// <summary>Reroll'da Crow'un tepkisinin bandı: mocking, waning, uneasy (F3-06). Sayaç istemciye gelmez.</summary>
        public string CrowTone { get; set; }

        /// <summary>Eritme Ledger'a sayfa yazdıysa sayfanın numarası; yoksa null.</summary>
        public int? PageWritten { get; set; }
    }

    /// <summary>Derinlik onbinde bir (10000 = %100).</summary>
    public sealed class FloorView
    {
        public string Layer { get; set; }

        public int Depth { get; set; }

        public bool BossGateOpen { get; set; }

        public bool BossDefeated { get; set; }
    }

    /// <summary>
    /// Açık boss oturumu. <c>boss_seed</c> savaşın yaprağıdır (16 haneli onaltılık); istemciye giden tek seed budur. Takım oturum
    /// açılırken dondurulan haldir; savaş yalnızca bununla doğrulanır.
    /// </summary>
    public sealed class BossSessionView
    {
        public Guid Id { get; set; }

        public string Layer { get; set; }

        public string Boss { get; set; }

        public string BossName { get; set; }

        public string BossSeed { get; set; }

        public long Difficulty { get; set; }

        public long BossMaxHp { get; set; }

        public DateTimeOffset OpenedAt { get; set; }

        public DateTimeOffset ExpiresAt { get; set; }

        public List<CombatantView> Team { get; set; }

        /// <summary>Tütsünün boss savaşında kapalı olma gerekçesi (Core: "boss_battle").</summary>
        public string IncenseClosed { get; set; }

        /// <summary>Bu oturumun açtığı yüzleşme (F3-08): inişte ataya ilk varışta; yenilgiden sonraki oturumda null.</summary>
        public ConfrontationView Confrontation { get; set; }
    }

    /// <summary>
    /// Ata yüzleşmesi (F3-08). <c>kind</c>: <c>scene</c> (kuşakta ilk iniş: PC'de <c>lines</c>, mobilde <c>summary</c>) ya da
    /// <c>greeting</c> (Redescent karşılaması; iki liste aynı). <c>descent</c> kuşağın iniş_no'su (0'dan).
    /// </summary>
    public sealed class ConfrontationView
    {
        public Guid Session { get; set; }

        public string Boss { get; set; }

        public int Generation { get; set; }

        public int Descent { get; set; }

        public string Kind { get; set; }

        public List<string> Lines { get; set; }

        public List<string> Summary { get; set; }

        public DateTimeOffset OpenedAt { get; set; }
    }

    /// <summary>Dondurulan takımın üyesi; <c>combat_id</c> girdi kaydında kahramanın adıdır. Statlar ham Fixed, can tamsayı.</summary>
    public sealed class CombatantView
    {
        public Guid Hero { get; set; }

        public string CombatId { get; set; }

        public string Class { get; set; }

        public bool Injured { get; set; }

        public int Trust { get; set; }

        public long MaxHp { get; set; }

        public long Damage { get; set; }

        public long Toughness { get; set; }

        public long Speed { get; set; }

        public List<CombatItemView> Equipment { get; set; }
    }

    public sealed class CombatItemView
    {
        public Guid? Id { get; set; }

        public string Item { get; set; }

        public string Slot { get; set; }

        public string Rarity { get; set; }

        public List<AffixView> Affixes { get; set; }

        public string Set { get; set; }
    }

    /// <summary>
    /// Kapanan oturumun sonucu. <c>status</c>: won, lost, rejected (kayıt geçersiz ya da sonuç/hash tutmadı; ödül yok), abandoned.
    /// Rette <c>error</c> ve <c>error_index</c>; <c>hash</c> yalnızca doğrulanmış sonuçta.
    /// </summary>
    public sealed class BossResultView
    {
        public Guid Session { get; set; }

        public string Status { get; set; }

        public string Error { get; set; }

        public int? ErrorIndex { get; set; }

        public string Hash { get; set; }

        public long Embers { get; set; }

        public List<ItemView> Items { get; set; }

        public List<HeroReturnView> Returned { get; set; }

        public bool FloorCleared { get; set; }
    }

    /// <summary>Sözleşmedeki bilinen değerler.</summary>
    public static class Values
    {
        public const string Ordinary = "ordinary";
        public const string DeepKind = "deep";
        public const string Truth = "truth";
        public const string Lie = "lie";
        public const string Bury = "bury";
        public const string Melt = "melt";
        public const string Victory = "victory";
        public const string Defeat = "defeat";
        public const string Won = "won";
        public const string Lost = "lost";
        public const string Rejected = "rejected";
        public const string Abandoned = "abandoned";
        public const string Alive = "alive";
        public const string Wounded = "wounded";
        public const string Fallen = "fallen";
        public const string StaleStateVersion = "stale_state_version";
        public const string Completed = "completed";
        public const string Partial = "partial";
        public const string NoRunningExpedition = "no_running_expedition";
        public const string BudgetExhausted = "budget_exhausted";
        public const string DeepExpedition = "deep_expedition";
        public const string BossBattle = "boss_battle";
        public const string Scene = "scene";
        public const string Greeting = "greeting";
    }
}
