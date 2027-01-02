using ErlikBorcu.Domain.Accounts;
using ErlikBorcu.Domain.Game;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ErlikBorcu.Infrastructure.Persistence;

/// <summary>
/// Sunucu veritabanı. Tablo ve sütun adları snake_case. Kimlik tabloları F2-01'de, oyun verisi F2-02'de
/// (<see cref="GameModel"/>).
/// Migration ekle: <c>dotnet ef migrations add Ad --project server/ErlikBorcu.Infrastructure --output-dir Persistence/Migrations</c>
/// </summary>
public sealed class ErlikDbContext : DbContext
{
    public ErlikDbContext(DbContextOptions<ErlikDbContext> options)
        : base(options)
    {
    }

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<GuestCredential> GuestCredentials => Set<GuestCredential>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Generation> Generations => Set<Generation>();

    public DbSet<GenerationStats> GenerationStats => Set<GenerationStats>();

    public DbSet<Hero> Heroes => Set<Hero>();

    public DbSet<GraveyardEntry> Graveyard => Set<GraveyardEntry>();

    public DbSet<StoryChoice> StoryChoices => Set<StoryChoice>();

    public DbSet<TamuLord> TamuLords => Set<TamuLord>();

    public DbSet<InventoryItem> Items => Set<InventoryItem>();

    public DbSet<WorldFlag> WorldFlags => Set<WorldFlag>();

    public DbSet<AccountResources> AccountResources => Set<AccountResources>();

    public DbSet<DailyBudget> DailyBudgets => Set<DailyBudget>();

    public DbSet<ErlikBorcu.Domain.Game.Expeditions.OrdinaryExpedition> OrdinaryExpeditions => Set<ErlikBorcu.Domain.Game.Expeditions.OrdinaryExpedition>();

    public DbSet<ErlikBorcu.Domain.Game.Expeditions.DeepExpedition> DeepExpeditions => Set<ErlikBorcu.Domain.Game.Expeditions.DeepExpedition>();

    public DbSet<FloorProgress> FloorProgress => Set<FloorProgress>();

    public DbSet<BossSession> BossSessions => Set<BossSession>();

    public DbSet<LodgeState> LodgeStates => Set<LodgeState>();

    public DbSet<DailyCounters> DailyCounters => Set<DailyCounters>();

    public DbSet<DoorHero> DoorHeroes => Set<DoorHero>();

    public DbSet<LedgerPage> LedgerPages => Set<LedgerPage>();

    public DbSet<LedgerPaidRow> LedgerPaid => Set<LedgerPaidRow>();

    public DbSet<Confrontation> Confrontations => Set<Confrontation>();

    /// <summary>Yinelenen istek kaydı: eylemin istek kimliği ve verilen yanıt.</summary>
    internal DbSet<ActionRecord> ActionRequests => Set<ActionRecord>();

    // Karalık tabloları dışarıya açılmaz (kanon: sayı istemciye gitmez). Api'nin bunlara erişmediği ArchitectureTests'te denetlenir.
    internal DbSet<Karalik> Karalik => Set<Karalik>();

    internal DbSet<KaralikLogEntry> KaralikLog => Set<KaralikLogEntry>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Account>(e =>
        {
            e.ToTable("accounts");
            e.HasKey(a => a.Id);
            e.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(a => a.CreatedAt).HasColumnName("created_at");
        });

        // Hesap başına bir misafir kimliği. F8-01'de bağlı kimlikler (Play Games, Game Center, Steam) kendi tablolarında
        // aynı accounts.id'ye bağlanır.
        model.Entity<GuestCredential>(e =>
        {
            e.ToTable("guest_credentials");
            e.HasKey(g => g.AccountId);
            e.Property(g => g.AccountId).HasColumnName("account_id").ValueGeneratedNever();
            e.Property(g => g.SecretHash).HasColumnName("secret_hash").IsRequired();
            e.Property(g => g.CreatedAt).HasColumnName("created_at");
            e.HasIndex(g => g.SecretHash).IsUnique().HasDatabaseName("ux_guest_credentials_secret_hash");
            e.HasOne<Account>().WithOne().HasForeignKey<GuestCredential>(g => g.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(t => t.Id);
            e.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(t => t.AccountId).HasColumnName("account_id");
            e.Property(t => t.FamilyId).HasColumnName("family_id");
            e.Property(t => t.TokenHash).HasColumnName("token_hash").IsRequired();
            e.Property(t => t.CreatedAt).HasColumnName("created_at");
            e.Property(t => t.ExpiresAt).HasColumnName("expires_at");
            e.Property(t => t.RevokedAt).HasColumnName("revoked_at");
            e.Property(t => t.RevokedReason).HasColumnName("revoked_reason");
            e.Property(t => t.ReplacedById).HasColumnName("replaced_by_id");
            e.HasIndex(t => t.TokenHash).IsUnique().HasDatabaseName("ux_refresh_tokens_token_hash");
            e.HasIndex(t => t.FamilyId).HasDatabaseName("ix_refresh_tokens_family_id");
            e.HasIndex(t => t.AccountId).HasDatabaseName("ix_refresh_tokens_account_id");
            e.HasOne<Account>().WithMany().HasForeignKey(t => t.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        GameModel.Configure(model);
    }
}

/// <summary>Yalnızca <c>dotnet ef</c> için; veritabanına bağlanmaz.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ErlikDbContext>
{
    public ErlikDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ErlikDbContext>().UseNpgsql("Host=localhost;Database=erlik_design").Options);
}
