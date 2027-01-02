using System.Text;
using System.Text.Json;
using ErlikBorcu.Domain.Accounts;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErlikBorcu.Infrastructure.Persistence;

/// <summary>
/// F2-02 oyun verisi eşlemesi (Kurgu İncili › Teknik notlar). Her satır hesaba bağlıdır; kuşağa bağlı satırlar
/// (account_id, generation_id) bileşik yabancı anahtarıyla generations(account_id, id)'ye bağlanır, böylece bir satır
/// başka hesabın kuşağına bağlanamaz. Kısıtlar veritabanında da durur (CHECK, benzersiz indeks).
/// </summary>
internal static class GameModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<Account>(e =>
        {
            e.Property(a => a.StateVersion).HasColumnName("state_version").IsConcurrencyToken();
            // kol_seed (F2-03): seed ağacının kökü; yalnızca sunucuda.
            e.Property(a => a.KolSeedStored).HasColumnName("kol_seed");
            e.Property(a => a.LastSyncedAt).HasColumnName("last_synced_at");
        });

        model.Entity<Generation>(e =>
        {
            e.ToTable("generations", t =>
            {
                t.HasCheckConstraint("ck_generations_number", "number >= 1");
                t.HasCheckConstraint("ck_generations_starting_blackening", "starting_blackening BETWEEN 0 AND 100");
                t.HasCheckConstraint("ck_generations_embers", "embers >= 0");
                t.HasCheckConstraint("ck_generations_soul_essence", "soul_essence >= 0");
                t.HasCheckConstraint("ck_generations_ysolde_trust", "ysolde_trust BETWEEN 0 AND 5");
                t.HasCheckConstraint("ck_generations_ysolde_answers", "ysolde_answers BETWEEN 0 AND 2");
                t.HasCheckConstraint("ck_generations_ysolde_burials", "ysolde_burials_since_arrival >= 0");
                t.HasCheckConstraint("ck_generations_ending", "ending BETWEEN 0 AND 3");
                t.HasCheckConstraint("ck_generations_letter_left", "letter_left BETWEEN 0 AND 1");
                t.HasCheckConstraint("ck_generations_closed", "(ended_at IS NULL) = (ending IS NULL)");
                t.HasCheckConstraint("ck_generations_descent_number", "descent_number >= 0");
                t.HasCheckConstraint("ck_generations_expeditions_started", "expeditions_started >= 0");
                t.HasCheckConstraint("ck_generations_deep_expeditions_started", "deep_expeditions_started >= 0");
                t.HasCheckConstraint("ck_generations_anvil_heat_layers", "anvil_heat_layers BETWEEN 0 AND 9");
                // F3-04: giriş. Yalnızca ilk kuşak sürümü açık (0); kısa giriş F6'da.
                t.HasCheckConstraint("ck_generations_intro_step", "intro_step BETWEEN 0 AND 5");
                t.HasCheckConstraint("ck_generations_intro_variant", "intro_variant = 0");
                t.HasCheckConstraint("ck_generations_intro_hero", "intro_step < 3 OR intro_step = 5 OR intro_hero_id IS NOT NULL");
                t.HasCheckConstraint("ck_generations_tutorial", "tutorial_started_at IS NULL OR intro_hero_id IS NOT NULL");
                t.HasCheckConstraint("ck_generations_intro_completed", "intro_completed_at IS NULL OR intro_step = 5");
                t.HasCheckConstraint("ck_generations_intro_returns", "(intro_completed_at IS NULL) = (intro_returns_at_done IS NULL)");
            });
            e.HasKey(g => g.Id);
            e.Property(g => g.Id).ValueGeneratedNever();
            e.Property(g => g.HeirName).HasMaxLength(64);
            e.Property(g => g.StartingBlackening);
            e.HasAlternateKey(g => new { g.AccountId, g.Id }).HasName("ak_generations_account_id_id");
            e.HasIndex(g => new { g.AccountId, g.Number }).IsUnique().HasDatabaseName("ux_generations_account_id_number");
            // Hesabın tek açık kuşağı.
            e.HasIndex(g => g.AccountId).IsUnique().HasFilter("ended_at IS NULL").HasDatabaseName("ux_generations_open");
            e.HasOne<Account>().WithMany().HasForeignKey(g => g.AccountId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<InventoryItem>().WithMany().HasForeignKey(g => g.HeirloomItemId).OnDelete(DeleteBehavior.SetNull);
        });

        model.Entity<GenerationStats>(e =>
        {
            e.ToTable("generation_stats", t =>
            {
                t.HasCheckConstraint("ck_generation_stats_non_negative",
                    "total_rerolls >= 0 AND heroes_melted >= 0 AND heroes_buried >= 0 AND lies >= 0 AND bargains >= 0");
            });
            e.HasKey(s => s.GenerationId);
            OwnedByGeneration(e);
        });

        model.Entity<Karalik>(e =>
        {
            e.ToTable("karalik", t =>
            {
                t.HasCheckConstraint("ck_karalik_value", "value BETWEEN 0 AND 100");
                t.HasCheckConstraint("ck_karalik_recorded_changes", "recorded_changes >= 0");
            });
            e.HasKey(k => k.GenerationId);
            e.Property(k => k.Value);
            e.Property(k => k.RecordedChanges);
            e.Ignore(k => k.Tier);
            OwnedByGeneration(e);
        });

        model.Entity<KaralikLogEntry>(e =>
        {
            e.ToTable("karalik_log", t =>
            {
                t.HasCheckConstraint("ck_karalik_log_before", "before BETWEEN 0 AND 100");
                t.HasCheckConstraint("ck_karalik_log_after", "after BETWEEN 0 AND 100");
                t.HasCheckConstraint("ck_karalik_log_sequence", "sequence >= 0");
            });
            e.HasKey(l => l.Id);
            e.Property(l => l.Subject).HasMaxLength(64);
            e.Property(l => l.Delta);
            e.Property(l => l.Before);
            e.Property(l => l.After);
            e.HasIndex(l => new { l.GenerationId, l.Sequence }).IsUnique().HasDatabaseName("ux_karalik_log_generation_id_sequence");
            OwnedByGeneration(e);
        });

        model.Entity<Hero>(e =>
        {
            e.ToTable("heroes", t =>
            {
                t.HasCheckConstraint("ck_heroes_trust", "trust BETWEEN 0 AND 5");
                t.HasCheckConstraint("ck_heroes_status", "status BETWEEN 0 AND 5");
                t.HasCheckConstraint("ck_heroes_fallen_layer", "status <> 4 OR fallen_layer_id IS NOT NULL");
                t.HasCheckConstraint("ck_heroes_class", "class BETWEEN 0 AND 3");
            });
            e.HasKey(h => h.Id);
            e.Property(h => h.Id).ValueGeneratedNever();
            e.Property(h => h.ContentId).HasMaxLength(64);
            e.Property(h => h.FallenLayerId).HasMaxLength(64);
            e.Property(h => h.Name).HasMaxLength(64);
            e.Ignore(h => h.IsGone);
            e.Ignore(h => h.InRoster);
            OwnedByGeneration(e);
        });

        model.Entity<GraveyardEntry>(e =>
        {
            e.ToTable("graveyard", t =>
            {
                t.HasCheckConstraint("ck_graveyard_death_layer", "death_layer BETWEEN 1 AND 9");
                t.HasCheckConstraint("ck_graveyard_memory_bonus", "memory_bonus_permille >= 0");
            });
            e.HasKey(g => g.Id);
            e.Property(g => g.Id).ValueGeneratedNever();
            e.Property(g => g.DedicatedToMaiden).HasMaxLength(64);
            e.Ignore(g => g.IsDedicated);
            e.HasIndex(g => g.HeroId).IsUnique().HasDatabaseName("ux_graveyard_hero_id");
            e.HasOne<Hero>().WithMany().HasForeignKey(g => g.HeroId).OnDelete(DeleteBehavior.NoAction);
            OwnedByGeneration(e);
        });

        model.Entity<StoryChoice>(e =>
        {
            e.ToTable("story_choices", t =>
            {
                t.HasCheckConstraint("ck_story_choices_choice", "choice IN ('kat3', 'kat6', 'kat8', 'final')");
                t.HasCheckConstraint("ck_story_choices_outcome", "outcome <> ''");
            });
            e.HasKey(c => c.Id);
            e.Property(c => c.Id).ValueGeneratedNever();
            e.Property(c => c.Choice).HasMaxLength(8).HasConversion(v => StoryChoice.CanonId(v), v => StoryChoice.FromCanonId(v));
            e.Property(c => c.Outcome).HasMaxLength(64);
            e.HasIndex(c => new { c.GenerationId, c.Choice }).IsUnique().HasDatabaseName("ux_story_choices_generation_id_choice");
            OwnedByGeneration(e);
        });

        model.Entity<TamuLord>(e =>
        {
            e.ToTable("tamu_lords", t =>
            {
                t.HasCheckConstraint("ck_tamu_lords_layer", "layer BETWEEN 1 AND 9");
                t.HasCheckConstraint("ck_tamu_lords_kind", "kind BETWEEN 0 AND 2");
                t.HasCheckConstraint("ck_tamu_lords_player_data_source", "kind <> 1 OR source_generation_id IS NOT NULL");
                t.HasCheckConstraint("ck_tamu_lords_written_source", "kind <> 0 OR source_generation_id IS NULL");
            });
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedNever();
            e.HasIndex(l => new { l.AccountId, l.Layer }).IsUnique().HasDatabaseName("ux_tamu_lords_account_id_layer");
            e.HasOne<Account>().WithMany().HasForeignKey(l => l.AccountId).OnDelete(DeleteBehavior.Cascade);
            // Bileşik ve boş olabilir: kaynak kuşak boşsa denetlenmez. SET NULL account_id'yi de boşaltacağı için NO ACTION.
            e.HasOne<Generation>().WithMany().HasForeignKey(l => new { l.AccountId, l.SourceGenerationId })
                .HasPrincipalKey(g => new { g.AccountId, g.Id }).OnDelete(DeleteBehavior.NoAction);
        });

        model.Entity<InventoryItem>(e =>
        {
            e.ToTable("items", t =>
            {
                t.HasCheckConstraint("ck_items_reroll_count", "reroll_count >= 0");
                t.HasCheckConstraint("ck_items_rarity", "rarity BETWEEN 0 AND 4");
                t.HasCheckConstraint("ck_items_slot", "slot BETWEEN 0 AND 2");
            });
            e.HasKey(i => i.Id);
            e.Property(i => i.Id).ValueGeneratedNever();
            e.Property(i => i.InstanceId).HasConversion(v => unchecked((long)v), v => unchecked((ulong)v));
            e.Property(i => i.SourceLayer).HasMaxLength(64);
            e.Property(i => i.BaseItemId).HasMaxLength(64);
            e.Property(i => i.TraceAncestor).HasMaxLength(64);
            e.Property(i => i.TraceHero).HasMaxLength(64);
            e.Property(i => i.SetId).HasMaxLength(64);
            e.Property(i => i.Affixes).HasColumnType("jsonb").HasConversion(
                v => AffixJson.Write(v), v => AffixJson.Read(v),
                new ValueComparer<IReadOnlyList<ItemAffix>>((a, b) => a!.SequenceEqual(b!), v => AffixJson.Hash(v), v => v.ToArray()));
            e.HasIndex(i => new { i.AccountId, i.InstanceId }).IsUnique().HasDatabaseName("ux_items_account_id_instance_id");
            e.HasOne<Hero>().WithMany().HasForeignKey(i => i.EquippedHeroId).OnDelete(DeleteBehavior.SetNull);
            OwnedByGeneration(e);
        });

        model.Entity<WorldFlag>(e =>
        {
            e.ToTable("world_flags", t => t.HasCheckConstraint("ck_world_flags_key", "key ~ '^[a-z0-9_.:-]{1,64}$'"));
            e.HasKey(f => new { f.AccountId, f.Key });
            e.Property(f => f.Key).HasMaxLength(64);
            e.Property(f => f.Value).HasMaxLength(1024);
            e.HasOne<Account>().WithMany().HasForeignKey(f => f.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<AccountResources>(e =>
        {
            e.ToTable("account_resources", t => t.HasCheckConstraint("ck_account_resources_incense", "incense_balance >= 0"));
            e.HasKey(r => r.AccountId);
            e.HasOne<Account>().WithOne().HasForeignKey<AccountResources>(r => r.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<DailyBudget>(e =>
        {
            e.ToTable("daily_budgets", t =>
            {
                t.HasCheckConstraint("ck_daily_budgets_queue_index", "queue_index >= 0");
                t.HasCheckConstraint("ck_daily_budgets_used_minutes", "used_minutes BETWEEN 0 AND 1440");
            });
            e.HasKey(b => new { b.AccountId, b.QueueIndex });
            e.HasOne<Account>().WithMany().HasForeignKey(b => b.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<OrdinaryExpedition>(e =>
        {
            e.ToTable("ordinary_expeditions", t =>
            {
                t.HasCheckConstraint("ck_ordinary_expeditions_number", "number >= 0");
                t.HasCheckConstraint("ck_ordinary_expeditions_descent_number", "descent_number >= 0");
                t.HasCheckConstraint("ck_ordinary_expeditions_duration", "duration_minutes > 0");
                t.HasCheckConstraint("ck_ordinary_expeditions_effective", "effective_minutes BETWEEN 1 AND duration_minutes");
                t.HasCheckConstraint("ck_ordinary_expeditions_elapsed", "minutes_elapsed BETWEEN 0 AND effective_minutes");
                t.HasCheckConstraint("ck_ordinary_expeditions_start_depth", "start_depth BETWEEN 0 AND 10000");
                t.HasCheckConstraint("ck_ordinary_expeditions_depth", "depth BETWEEN start_depth AND 10000");
                t.HasCheckConstraint("ck_ordinary_expeditions_progress", "kills >= 0 AND embers >= 0");
            });
            e.HasKey(x => new { x.AccountId, x.QueueIndex });
            e.Property(x => x.LayerId).HasMaxLength(64);
            e.Property(x => x.Team).HasColumnType("jsonb").HasConversion(JsonColumn<IReadOnlyList<MemberSnapshot>>.Converter, JsonColumn<IReadOnlyList<MemberSnapshot>>.Comparer);
            e.Property(x => x.Loot).HasColumnType("jsonb").HasConversion(JsonColumn<IReadOnlyList<ItemSnapshot>>.Converter, JsonColumn<IReadOnlyList<ItemSnapshot>>.Comparer);
            e.HasIndex(x => new { x.GenerationId, x.Number }).IsUnique().HasDatabaseName("ux_ordinary_expeditions_generation_id_number");
            e.HasOne<DailyBudget>().WithOne().HasForeignKey<OrdinaryExpedition>(x => new { x.AccountId, x.QueueIndex }).OnDelete(DeleteBehavior.Cascade);
            OwnedByGeneration(e);
        });

        model.Entity<DeepExpedition>(e =>
        {
            e.ToTable("deep_expeditions", t =>
            {
                t.HasCheckConstraint("ck_deep_expeditions_number", "number >= 0");
                t.HasCheckConstraint("ck_deep_expeditions_descent_number", "descent_number >= 0");
                t.HasCheckConstraint("ck_deep_expeditions_start_depth", "start_depth BETWEEN 0 AND 10000");
                t.HasCheckConstraint("ck_deep_expeditions_telling", "telling BETWEEN 0 AND 1");
                t.HasCheckConstraint("ck_deep_expeditions_start_minute", "start_minute >= 0");
            });
            // Hesap başına tek derin sefer yuvası: birincil anahtar hesaptır.
            e.HasKey(x => x.AccountId);
            e.Property(x => x.LayerId).HasMaxLength(64);
            e.Property(x => x.Team).HasColumnType("jsonb").HasConversion(JsonColumn<IReadOnlyList<MemberSnapshot>>.Converter, JsonColumn<IReadOnlyList<MemberSnapshot>>.Comparer);
            e.HasIndex(x => new { x.GenerationId, x.Number }).IsUnique().HasDatabaseName("ux_deep_expeditions_generation_id_number");
            OwnedByGeneration(e);
        });

        // F2-06: kat ilerlemesi, (kuşak, iniş, kat) başına bir satır.
        model.Entity<FloorProgress>(e =>
        {
            e.ToTable("floor_progress", t =>
            {
                t.HasCheckConstraint("ck_floor_progress_depth", "depth BETWEEN 0 AND 10000");
                t.HasCheckConstraint("ck_floor_progress_descent_number", "descent_number >= 0");
                t.HasCheckConstraint("ck_floor_progress_boss_sessions", "boss_sessions_started >= 0");
                t.HasCheckConstraint("ck_floor_progress_boss_defeated", "NOT boss_defeated OR depth = 10000");
            });
            e.HasKey(x => new { x.GenerationId, x.DescentNumber, x.LayerId });
            e.Property(x => x.LayerId).HasMaxLength(64);
            OwnedByGeneration(e);
        });

        // F2-06: boss oturumları. Açık olan (status 0) hesap başına en fazla bir; kapananlar geçmiş olarak kalır.
        model.Entity<BossSession>(e =>
        {
            e.ToTable("boss_sessions", t =>
            {
                t.HasCheckConstraint("ck_boss_sessions_status", "status BETWEEN 0 AND 5");
                t.HasCheckConstraint("ck_boss_sessions_floor", "floor BETWEEN 1 AND 9");
                t.HasCheckConstraint("ck_boss_sessions_number", "number >= 0");
                t.HasCheckConstraint("ck_boss_sessions_descent_number", "descent_number >= 0");
                t.HasCheckConstraint("ck_boss_sessions_closed", "(status = 0) = (closed_at IS NULL)");
                t.HasCheckConstraint("ck_boss_sessions_expires", "expires_at > opened_at");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.LayerId).HasMaxLength(64);
            e.Property(x => x.BossId).HasMaxLength(64);
            e.Property(x => x.ResultHash).HasMaxLength(64);
            e.Property(x => x.Error).HasMaxLength(64);
            e.Ignore(x => x.IsOpen);
            e.Property(x => x.Team).HasColumnType("jsonb").HasConversion(JsonColumn<IReadOnlyList<MemberSnapshot>>.Converter, JsonColumn<IReadOnlyList<MemberSnapshot>>.Comparer);
            e.HasIndex(x => x.AccountId).IsUnique().HasFilter("status = 0").HasDatabaseName("ux_boss_sessions_open");
            e.HasIndex(x => new { x.GenerationId, x.DescentNumber, x.LayerId, x.Number }).IsUnique()
                .HasDatabaseName("ux_boss_sessions_generation_id_descent_number_layer_id_number");
            OwnedByGeneration(e);
        });

        // F3-08: ata yüzleşmeleri; kuşağın her inişinde her ata için bir kez. Satırlar içerik kimlikleridir (yzl_…).
        model.Entity<Confrontation>(e =>
        {
            e.ToTable("confrontations", t =>
            {
                t.HasCheckConstraint("ck_confrontations_kind", "kind BETWEEN 0 AND 1");
                t.HasCheckConstraint("ck_confrontations_descent_number", "descent_number >= 0");
                t.HasCheckConstraint("ck_confrontations_lines", "cardinality(lines) >= 1 AND cardinality(summary) >= 1");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.BossId).HasMaxLength(64);
            e.HasIndex(x => new { x.GenerationId, x.DescentNumber, x.BossId }).IsUnique()
                .HasDatabaseName("ux_confrontations_generation_id_descent_number_boss_id");
            e.HasIndex(x => x.SessionId).IsUnique().HasDatabaseName("ux_confrontations_session_id");
            e.HasOne<BossSession>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
            OwnedByGeneration(e);
        });

        // F2-08: kapı ve gün durumu (hesap başına bir satır).
        model.Entity<LodgeState>(e =>
        {
            e.ToTable("lodge_state", t =>
            {
                t.HasCheckConstraint("ck_lodge_state_returns", "returns >= 0");
                t.HasCheckConstraint("ck_lodge_state_door_heroes", "door_heroes >= 0");
            });
            e.HasKey(x => x.AccountId);
            e.HasOne<Account>().WithOne().HasForeignKey<LodgeState>(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        // F2-08: günlük sayaçlar, (hesap, oyun günü) başına bir satır. Yeni gün yeni satırdır.
        model.Entity<DailyCounters>(e =>
        {
            e.ToTable("daily_counters", t =>
            {
                t.HasCheckConstraint("ck_daily_counters_daily_hero", "daily_hero BETWEEN 0 AND 1");
                t.HasCheckConstraint("ck_daily_counters_ads", "ads BETWEEN 0 AND 3");
                t.HasCheckConstraint("ck_daily_counters_lamp_incense", "lamp_incense BETWEEN 0 AND 1");
            });
            e.HasKey(x => new { x.AccountId, x.GameDay });
            e.Ignore(x => x.AdsLeft);
            e.Ignore(x => x.LampIncenseLeft);
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        // F2-08: kapıya gelen şablon kahramanlar. Günlük kahraman (hesap, gün) başına bir, alt sınır kahramanı dönüş başına bir.
        model.Entity<DoorHero>(e =>
        {
            e.ToTable("door_heroes", t =>
            {
                t.HasCheckConstraint("ck_door_heroes_kind", "kind BETWEEN 0 AND 2");
                t.HasCheckConstraint("ck_door_heroes_return_order", "return_order >= 0 AND (kind = 1 OR return_order = 0)");
                t.HasCheckConstraint("ck_door_heroes_status", "status BETWEEN 0 AND 3");
                t.HasCheckConstraint("ck_door_heroes_class", "class BETWEEN 0 AND 3");
                t.HasCheckConstraint("ck_door_heroes_number", "number >= 1");
                t.HasCheckConstraint("ck_door_heroes_return", "(kind = 1) = (return_number IS NOT NULL)");
                t.HasCheckConstraint("ck_door_heroes_resolved", "(status = 0) = (resolved_at IS NULL)");
                t.HasCheckConstraint("ck_door_heroes_accepted", "(status = 1) = (hero_id IS NOT NULL)");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.TemplateId).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(64);
            e.Property(x => x.Profession).HasMaxLength(128);
            e.Property(x => x.Wish).HasMaxLength(256);
            e.Property(x => x.Origin).HasMaxLength(512);
            e.Ignore(x => x.IsWaiting);
            e.Ignore(x => x.ContentId);
            e.HasIndex(x => new { x.AccountId, x.Number }).IsUnique().HasDatabaseName("ux_door_heroes_account_id_number");
            e.HasIndex(x => new { x.AccountId, x.GameDay }).IsUnique().HasFilter("kind = 0").HasDatabaseName("ux_door_heroes_daily");
            // Dönüş başına bir alt sınır kahramanı; girişten sonraki ilk dönüşte temel kadronun kalanı sırayla (F3-04).
            e.HasIndex(x => new { x.AccountId, x.ReturnNumber, x.ReturnOrder }).IsUnique().HasFilter("kind = 1")
                .HasDatabaseName("ux_door_heroes_floor");
            // Girişin hikâyeli kahramanı kuşak başına bir kez gelir.
            e.HasIndex(x => x.GenerationId).IsUnique().HasFilter("kind = 2").HasDatabaseName("ux_door_heroes_intro");
            e.HasOne<Hero>().WithMany().HasForeignKey(x => x.HeroId).OnDelete(DeleteBehavior.NoAction);
            OwnedByGeneration(e);
        });

        // F3-04: Ledger of Debt. Defter kola aittir (kuşaklar boyunca); sayfa ve Paid satırı yazıldığı kuşağa da bağlıdır.
        // F3-07: sayfa metni sunucuda tutulmaz; ata anısı sayfası anının içerik kimliğini taşır, anı kol boyunca bir kez yazılır.
        model.Entity<LedgerPage>(e =>
        {
            e.ToTable("ledger_pages", t =>
            {
                t.HasCheckConstraint("ck_ledger_pages_number", "number >= 1");
                t.HasCheckConstraint("ck_ledger_pages_kind", "kind BETWEEN 0 AND 0");
                t.HasCheckConstraint("ck_ledger_pages_memory", "kind <> 0 OR (memory_id IS NOT NULL AND ancestor IS NOT NULL)");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Ancestor).HasMaxLength(64);
            e.Property(x => x.MemoryId).HasMaxLength(64);
            e.HasIndex(x => new { x.AccountId, x.Number }).IsUnique().HasDatabaseName("ux_ledger_pages_account_id_number");
            e.HasIndex(x => new { x.AccountId, x.MemoryId }).IsUnique().HasFilter("memory_id IS NOT NULL").HasDatabaseName("ux_ledger_pages_memory");
            OwnedByGeneration(e);
        });

        model.Entity<LedgerPaidRow>(e =>
        {
            e.ToTable("ledger_paid", t =>
            {
                t.HasCheckConstraint("ck_ledger_paid_number", "number >= 1");
                t.HasCheckConstraint("ck_ledger_paid_source", "source BETWEEN 0 AND 2");
                // Elle eritilen eşya yuvası ve nadirliğiyle anılır; eritilen kahraman adıyla. F3-07'den önceki ilk eritme
                // satırlarında eşya bilgisi yoktur (eşya silinmişti).
                t.HasCheckConstraint("ck_ledger_paid_item", "source <> 1 OR (slot IS NOT NULL AND rarity IS NOT NULL)");
                t.HasCheckConstraint("ck_ledger_paid_hero", "(source = 2) = (hero_name IS NOT NULL)");
                t.HasCheckConstraint("ck_ledger_paid_slot", "slot BETWEEN 0 AND 2");
                t.HasCheckConstraint("ck_ledger_paid_rarity", "rarity BETWEEN 0 AND 4");
                t.HasCheckConstraint("ck_ledger_paid_page", "page_number >= 1");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.ItemId).HasMaxLength(64);
            e.Property(x => x.HeroName).HasMaxLength(64);
            e.HasIndex(x => new { x.AccountId, x.Number }).IsUnique().HasDatabaseName("ux_ledger_paid_account_id_number");
            // Girişin ilk eritmesi kuşak başına bir satır yazar.
            e.HasIndex(x => x.GenerationId).IsUnique().HasFilter("source = 0").HasDatabaseName("ux_ledger_paid_first_melt");
            OwnedByGeneration(e);
        });

        model.Entity<ActionRecord>(e =>
        {
            e.ToTable("action_requests", t => t.HasCheckConstraint("ck_action_requests_status", "status BETWEEN 0 AND 2"));
            e.HasKey(x => new { x.AccountId, x.RequestId });
            e.Property(x => x.Action).HasMaxLength(32);
            // json (jsonb değil): yinelenen isteğe ilk yanıt bayt bayt aynı döner; jsonb anahtar sırasını değiştirir.
            e.Property(x => x.Body).HasColumnType("json");
            e.HasIndex(x => x.CreatedAt).HasDatabaseName("ix_action_requests_created_at");
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        SnakeCaseColumns(model);
    }

    private static void OwnedByGeneration<T>(EntityTypeBuilder<T> e)
        where T : class
    {
        e.HasOne<Account>().WithMany().HasForeignKey("AccountId").OnDelete(DeleteBehavior.Cascade);
        e.HasOne<Generation>().WithMany().HasForeignKey("AccountId", "GenerationId")
            .HasPrincipalKey(nameof(Generation.AccountId), nameof(Generation.Id)).OnDelete(DeleteBehavior.Cascade);
    }

    /// <summary>Adı elle verilmemiş sütunlara snake_case ad (EmbersX → embers_x).</summary>
    private static void SnakeCaseColumns(ModelBuilder model)
    {
        foreach (var entity in model.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties())
            {
                if (property.GetColumnName() == property.Name)
                {
                    property.SetColumnName(ToSnakeCase(property.Name));
                }
            }
        }
    }

    internal static string ToSnakeCase(string name)
    {
        var sb = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
                {
                    sb.Append('_');
                }

                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}

/// <summary>items.affixes: [{"affix":"affix_0001","value":1250000}] (değer ham Fixed).</summary>
internal static class AffixJson
{
    private sealed record Row(string Affix, long Value);

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static string Write(IReadOnlyList<ItemAffix> affixes) =>
        JsonSerializer.Serialize(affixes.Select(a => new Row(a.AffixId, a.ValueRaw)), Options);

    public static IReadOnlyList<ItemAffix> Read(string json) =>
        (JsonSerializer.Deserialize<Row[]>(json, Options) ?? Array.Empty<Row>()).Select(r => new ItemAffix(r.Affix, r.Value)).ToArray();

    public static int Hash(IReadOnlyList<ItemAffix> affixes) => affixes.Aggregate(0, (h, a) => HashCode.Combine(h, a));
}

/// <summary>Anlık görüntü sütunları (sefer takımı, ganimet): System.Text.Json, snake_case.</summary>
internal static class JsonColumn<T>
    where T : class
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<T, string> Converter =
        new(v => JsonSerializer.Serialize(v, Options), v => JsonSerializer.Deserialize<T>(v, Options)!);

    public static readonly ValueComparer<T> Comparer =
        new((a, b) => JsonSerializer.Serialize(a, Options) == JsonSerializer.Serialize(b, Options),
            v => JsonSerializer.Serialize(v, Options).GetHashCode(), v => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(v, Options), Options)!);
}
