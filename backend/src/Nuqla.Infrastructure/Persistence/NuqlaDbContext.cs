using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Pricing;

namespace Nuqla.Infrastructure.Persistence;

public sealed class NuqlaDbContext(DbContextOptions<NuqlaDbContext> options) : DbContext(options)
{
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public static void Configure(DbContextOptionsBuilder options, string connectionString)
        => options.UseNpgsql(connectionString, postgres => postgres.MigrationsHistoryTable("__ef_migrations", "foundation"));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NuqlaDbContext).Assembly);
        Configurations.GeographyConfiguration.Apply(modelBuilder);
        Configurations.PromotionConfiguration.Configure(modelBuilder);
        Configurations.SupportConfiguration.Configure(modelBuilder);
        Configurations.ReportingConfiguration.Configure(modelBuilder);
        Configurations.CaptainOnboardingConfiguration.Configure(modelBuilder);
        Configurations.ResourceAuthorizationConfiguration.Apply(modelBuilder);
        Configurations.StaffConfiguration.Apply(modelBuilder);
        Configurations.SafetyConfiguration.Apply(modelBuilder);
        Configurations.AccountPrivacyConfiguration.Apply(modelBuilder);
        Configurations.CaptainExpenseConfiguration.Apply(modelBuilder);
        Configurations.StaffSecurityConfiguration.Apply(modelBuilder);
        Configurations.TripConfiguration.Apply(modelBuilder);
        Configurations.DispatchConfiguration.Apply(modelBuilder);
        Configurations.WalletLedgerConfiguration.Apply(modelBuilder);
        Configurations.PaymentConfiguration.Apply(modelBuilder);
        Configurations.FinanceConfiguration.Apply(modelBuilder);
        Configurations.ElectronicMoneyConfiguration.Apply(modelBuilder);
        Configurations.AdministrationConfiguration.Apply(modelBuilder);
        // Cross-module integrity belongs to the serial shared model, not the
        // standalone module mapping. Preserve exact owner and immutable gross fare.
        modelBuilder.Entity<FareQuote>()
            .HasAlternateKey(q => new { q.Id, q.RiderId, q.AmountMinorUnits });
        modelBuilder.Entity<QuotedCoupon>().HasOne<FareQuote>().WithMany()
            .HasForeignKey(b => new { b.QuoteId, b.RiderId, b.GrossFareMinor })
            .HasPrincipalKey(q => new { q.Id, q.RiderId, q.AmountMinorUnits })
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CouponRedemption>().HasOne<QuotedCoupon>().WithMany()
            .HasForeignKey(r => new { r.QuoteId, r.RiderId, r.GrossFareMinor })
            .HasPrincipalKey(b => new { b.QuoteId, b.RiderId, b.GrossFareMinor })
            .OnDelete(DeleteBehavior.Restrict);
        Configurations.FleetCatalogConfiguration.Configure(modelBuilder);
        Configurations.FleetDutyConfiguration.Configure(modelBuilder.Entity<Nuqla.Infrastructure.Fleet.FleetDutyRecord>());
        var outbox = modelBuilder.Entity<OutboxMessage>();
        outbox.ToTable("outbox_messages", "foundation");
        outbox.HasKey(x => x.Id);
        outbox.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        outbox.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(160).IsRequired();
        outbox.Property(x => x.Payload).HasColumnName("payload").HasColumnType("jsonb").IsRequired();
        outbox.Property(x => x.OccurredAt).HasColumnName("occurred_at");
        outbox.Property(x => x.PublishedAt).HasColumnName("published_at");
        outbox.HasIndex(x => new { x.OccurredAt, x.Id }).HasFilter("published_at IS NULL");

        var requests = modelBuilder.Entity<IdempotencyRecord>();
        requests.ToTable("idempotency_records", "foundation", t =>
        {
            t.HasCheckConstraint("ck_idempotency_status", "status_code BETWEEN 200 AND 299");
            t.HasCheckConstraint("ck_idempotency_expiration", "expires_at > created_at");
            t.HasCheckConstraint("ck_idempotency_hash", "request_hash ~ '^[0-9a-f]{64}$'");
            t.HasCheckConstraint("ck_idempotency_key", "length(request_key) BETWEEN 16 AND 128");
        });
        requests.HasKey(x => new { x.ActorId, x.OperationId, x.Key });
        requests.Property(x => x.ActorId).HasColumnName("actor_id");
        requests.Property(x => x.OperationId).HasColumnName("operation_id").HasMaxLength(128);
        requests.Property(x => x.Key).HasColumnName("request_key").HasMaxLength(128);
        requests.Property(x => x.RequestHash).HasColumnName("request_hash").HasMaxLength(64).IsRequired();
        requests.Property(x => x.StatusCode).HasColumnName("status_code");
        requests.Property(x => x.ResponseJson).HasColumnName("response_json").HasColumnType("jsonb").IsRequired();
        requests.Property(x => x.CreatedAt).HasColumnName("created_at");
        requests.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        // Only answers that are still stored: the erased ones stay for ever and would only slow the cleaner.
        requests.HasIndex(x => x.ExpiresAt).HasFilter("response_json <> 'null'::jsonb");
    }
}
