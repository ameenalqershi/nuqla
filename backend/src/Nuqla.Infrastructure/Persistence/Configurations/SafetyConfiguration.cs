using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Safety;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Safety;

namespace Nuqla.Infrastructure.Persistence.Configurations;

public static class SafetyConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var grant = model.Entity<TripShareGrant>();
        TripShareGrantMapping.Configure(grant);
        grant.HasOne<TripLifecycle>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        grant.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.IssuerId).OnDelete(DeleteBehavior.Restrict);
        var incident = model.Entity<Incident>();
        incident.ToTable("incidents", "safety", t =>
        {
            t.HasCheckConstraint("ck_incident_reporter", "(\"ReporterId\" IS NULL) = (\"Category\" = 'routeDeviation') AND (\"ReporterId\" IS NULL) = (\"ReporterRole\" IS NULL)");
            t.HasCheckConstraint("ck_incident_place", "(\"Latitude\" IS NULL) = (\"Longitude\" IS NULL)");
            t.HasCheckConstraint("ck_incident_resolved", "\"Status\" <> 2 OR (\"AssignedStaffId\" IS NOT NULL AND \"DecisionReason\" IS NOT NULL)");
        });
        incident.HasKey(x => x.Id);
        incident.Property(x => x.Id).ValueGeneratedNever();
        incident.Property(x => x.Number).UseIdentityAlwaysColumn();
        incident.HasIndex(x => x.Number).IsUnique();
        incident.Property(x => x.Category).HasMaxLength(32);
        incident.Property(x => x.Description).HasMaxLength(2000);
        incident.Property(x => x.ReporterRole).HasMaxLength(16);
        incident.Property(x => x.DecisionReason).HasMaxLength(64);
        incident.Property(x => x.DecisionNotes).HasMaxLength(2000);
        incident.Property(x => x.Version).IsConcurrencyToken();
        incident.Ignore(x => x.Reference);
        incident.HasIndex(x => new { x.CreatedAt, x.Id });
        // One automatic alert per trip, whichever server notices first.
        incident.HasIndex(x => x.TripId).IsUnique().HasFilter("\"Category\" = 'routeDeviation'");
        incident.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.ReporterId).OnDelete(DeleteBehavior.Restrict);
        incident.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.AssignedStaffId).OnDelete(DeleteBehavior.Restrict);
        incident.HasOne<TripLifecycle>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
    }
}
