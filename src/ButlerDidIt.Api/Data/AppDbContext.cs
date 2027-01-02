using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ButlerDidIt.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options), IDataProtectionKeyContext
{
    /// <summary>The sign-in encryption keys, when DataProtection:Store=Database (so every server shares them).</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<ThemeEntity> Themes => Set<ThemeEntity>();
    public DbSet<ScenarioEntity> Scenarios => Set<ScenarioEntity>();
    public DbSet<Party> Parties => Set<Party>();
    public DbSet<Seat> Seats => Set<Seat>();
    public DbSet<Spectator> Spectators => Set<Spectator>();
    public DbSet<PlayerNote> PlayerNotes => Set<PlayerNote>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<AiProviderEntity> AiProviders => Set<AiProviderEntity>();
    public DbSet<AiRoleEntity> AiRoles => Set<AiRoleEntity>();
    public DbSet<AiModelPriceEntity> AiModelPrices => Set<AiModelPriceEntity>();
    public DbSet<AiUsageEntity> AiUsage => Set<AiUsageEntity>();
    public DbSet<GenerationJobEntity> GenerationJobs => Set<GenerationJobEntity>();
    public DbSet<ScenarioMediaEntity> ScenarioMedia => Set<ScenarioMediaEntity>();
    public DbSet<MediaJobEntity> MediaJobs => Set<MediaJobEntity>();
    public DbSet<EscapeResult> EscapeResults => Set<EscapeResult>();
    public DbSet<EscapeRoomEntity> EscapeRooms => Set<EscapeRoomEntity>();
    public DbSet<InviteEntity> Invites => Set<InviteEntity>();
    public DbSet<AccessGrantEntity> AccessGrants => Set<AccessGrantEntity>();
    public DbSet<HiddenContentEntity> HiddenContent => Set<HiddenContentEntity>();
    public DbSet<PlayRecord> PlayRecords => Set<PlayRecord>();
    public DbSet<PlayFeedback> PlayFeedback => Set<PlayFeedback>();
    public DbSet<SiteSettingsEntity> SiteSettings => Set<SiteSettingsEntity>();
    public DbSet<BillingEventEntity> BillingEvents => Set<BillingEventEntity>();
    public DbSet<AlertEntity> Alerts => Set<AlertEntity>();
    public DbSet<GameStartEntity> GameStarts => Set<GameStartEntity>();
    public DbSet<ParlorDeckEntity> ParlorDecks => Set<ParlorDeckEntity>();
    public DbSet<SeenCardEntity> SeenCards => Set<SeenCardEntity>();
    public DbSet<ParlorSeasonEntity> ParlorSeasons => Set<ParlorSeasonEntity>();
    public DbSet<SeasonResultEntity> SeasonResults => Set<SeasonResultEntity>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // A host's party settings: one small document, read and written whole (#102).
        b.Entity<AppUser>().Property(u => u.Preferences).HasColumnType("jsonb");

        // The admin hub's own settings: one row, whose id is always 1, so it's never generated.
        b.Entity<SiteSettingsEntity>().Property(s => s.Id).ValueGeneratedNever();

        // Leaderboards read one room's escapes, best score first.
        b.Entity<EscapeResult>().HasIndex(r => new { r.RoomId, r.Escaped, r.Score });
        b.Entity<EscapeResult>().HasIndex(r => r.PartyId).IsUnique(); // one result per party
        b.Entity<EscapeResult>().Property(r => r.Difficulty).HasConversion<string>().HasMaxLength(20);
        b.Entity<EscapeRoomEntity>().HasIndex(r => r.OwnerUserId);
        b.Entity<EscapeRoomEntity>().Property(r => r.Document).HasColumnType("jsonb");
        b.Entity<EscapeRoomEntity>().Property(r => r.ContentRating).HasConversion<string>().HasMaxLength(20);

        // Parlor decks (#164): a host's own, and which of ours their parties have had.
        b.Entity<ParlorDeckEntity>(e =>
        {
            e.HasIndex(x => x.OwnerUserId);
            e.Property(x => x.Document).HasColumnType("jsonb");
            e.Property(x => x.Rating).HasConversion<string>().HasMaxLength(20);
        });
        b.Entity<SeenCardEntity>().HasIndex(c => new { c.HostUserId, c.Text });

        // Season standings (#167). A result goes with its season, and with its party (only an account's deletion gets that far).
        b.Entity<ParlorSeasonEntity>().HasIndex(s => s.HostUserId);
        b.Entity<SeasonResultEntity>(e =>
        {
            e.HasIndex(r => new { r.SeasonId, r.Number });
            e.HasIndex(r => r.PartyId);
            e.Property(r => r.Feats).HasColumnType("jsonb").HasDefaultValue("{}"); // the evenings from before it was counted
            e.HasOne<ParlorSeasonEntity>().WithMany().HasForeignKey(r => r.SeasonId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Party>().WithMany().HasForeignKey(r => r.PartyId).OnDelete(DeleteBehavior.Cascade);
        });

        // Documents are stored as jsonb rather than text: Postgres validates the
        // JSON and lets you query inside it, e.g.
        //   SELECT state->>'phase' FROM "Parties";
        b.Entity<ThemeEntity>().Property(t => t.Document).HasColumnType("jsonb");
        b.Entity<ScenarioEntity>().Property(s => s.Document).HasColumnType("jsonb");
        b.Entity<ScenarioEntity>().Property(s => s.ContentRating).HasConversion<string>().HasMaxLength(20);
        b.Entity<ScenarioEntity>().Property(s => s.Source).HasConversion<string>().HasMaxLength(20);

        b.Entity<Party>(p =>
        {
            p.Property(x => x.State).HasColumnType("jsonb");
            p.Property(x => x.Mode).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.ContentLevel).HasConversion<string>().HasMaxLength(20);
            p.HasIndex(x => x.Code).IsUnique();
            p.HasIndex(x => x.HostUserId);
            p.HasIndex(x => x.NextDueAt);
            p.HasIndex(x => new { x.Status, x.UpdatedAt }); // the retention job's queries
            p.HasIndex(x => x.RecapSlug).IsUnique();
            p.HasMany(x => x.Seats).WithOne(s => s.Party).HasForeignKey(s => s.PartyId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Seat>().HasIndex(s => s.TokenHash).IsUnique();
        b.Entity<Spectator>(s =>
        {
            s.HasIndex(x => x.TokenHash).IsUnique();
            s.HasIndex(x => x.PartyId);
            s.HasOne(x => x.Party).WithMany().HasForeignKey(x => x.PartyId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<InviteEntity>().HasIndex(i => i.TokenHash).IsUnique();
        b.Entity<AccessGrantEntity>(e =>
        {
            e.HasIndex(x => x.UserId); // every access check reads one host's grants
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            // One grant per subscription or pass, however many servers handle its webhooks at once. (Postgres lets any
            // number of rows share a null in a unique column, so the grants nobody paid for don't collide.)
            e.HasIndex(x => x.ExternalId).IsUnique();
        });
        // Payments (#101): a webhook finds its host by the provider's customer id.
        b.Entity<AppUser>().HasIndex(u => u.BillingCustomerId).IsUnique();
        b.Entity<BillingEventEntity>().HasIndex(e => e.ReceivedAt);
        b.Entity<BillingEventEntity>().HasIndex(e => new { e.Type, e.ReceivedAt });
        b.Entity<AlertEntity>().HasIndex(a => new { a.Kind, a.RaisedAt });
        // The admin's billing tab counts one host's games since each payment (#147).
        b.Entity<GameStartEntity>(e =>
        {
            e.HasIndex(x => new { x.HostUserId, x.At });
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        });
        b.Entity<MediaAsset>().HasIndex(m => m.ContentHash).IsUnique();
        b.Entity<MediaAsset>().Property(m => m.Kind).HasConversion<string>().HasMaxLength(20);
        b.Entity<MediaAsset>().HasIndex(m => m.PartyId);
        b.Entity<MediaAsset>().HasIndex(m => m.OwnerUserId);
        b.Entity<ScenarioEntity>().HasIndex(s => s.OwnerUserId);
        b.Entity<ScenarioEntity>().HasIndex(s => s.VariantOf);
        b.Entity<HiddenContentEntity>(e =>
        {
            // One row per hidden room or mystery; the key is also the lookup.
            e.HasKey(x => new { x.Kind, x.ContentId });
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        });

        // Insights (#130): one record per game, one verdict per guest and game; both read by what was played.
        b.Entity<PlayRecord>(e =>
        {
            e.HasKey(x => new { x.PartyId, x.Round });
            e.HasIndex(x => new { x.Kind, x.ContentId });
            e.HasIndex(x => x.HostUserId);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Difficulty).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Details).HasColumnType("jsonb");
        });
        b.Entity<PlayFeedback>(e =>
        {
            e.HasKey(x => new { x.PartyId, x.SeatId, x.ContentId });
            e.HasIndex(x => new { x.Kind, x.ContentId });
            e.HasIndex(x => x.HostUserId);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Difficulty).HasConversion<string>().HasMaxLength(20);
        });

        b.Entity<AiProviderEntity>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.Name).IsUnique();
        });
        b.Entity<AiRoleEntity>(e =>
        {
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            // A provider in use by a role can't be deleted by accident.
            e.HasOne(x => x.Provider).WithMany().HasForeignKey(x => x.ProviderId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<AiModelPriceEntity>(e =>
        {
            e.Property(x => x.InputPerMillion).HasPrecision(12, 4);
            e.Property(x => x.OutputPerMillion).HasPrecision(12, 4);
            e.Property(x => x.PerRequest).HasPrecision(12, 4);
        });
        b.Entity<ScenarioMediaEntity>(e =>
        {
            e.HasKey(x => new { x.ScenarioId, x.Key });
            // "Does any other room still use this file?" before an upload is deleted.
            e.HasIndex(x => x.AssetId);
        });
        b.Entity<MediaJobEntity>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => x.ScenarioId);
        });
        b.Entity<AiUsageEntity>(e =>
        {
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ProviderKind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.CostUsd).HasPrecision(14, 6);
            // Budget checks sum one host's spend this month, so index exactly that.
            e.HasIndex(x => new { x.HostUserId, x.At });
            e.HasIndex(x => x.At);
        });
        b.Entity<GenerationJobEntity>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Request).HasColumnType("jsonb");
            e.Property(x => x.Warnings).HasColumnType("jsonb");
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => x.HostUserId);
        });
    }
}
