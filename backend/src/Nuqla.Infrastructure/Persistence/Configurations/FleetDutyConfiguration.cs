using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nuqla.Infrastructure.Fleet;

namespace Nuqla.Infrastructure.Persistence.Configurations;

/// <summary>Explicit registration pending coordinated migration. Not automatically
/// discovered by NuqlaDbContext until the migration/snapshot can be committed together.</summary>
public static class FleetDutyConfiguration
{
    public static void Configure(EntityTypeBuilder<FleetDutyRecord> b, string schema = "fleet")
    {
        b.ToTable("captain_duty", schema, t =>
        {
            t.HasCheckConstraint("ck_duty_version", "\"Version\" > 0");
            t.HasCheckConstraint("ck_duty_changed", "\"ChangedVersion\" BETWEEN 1 AND \"Version\"");
            t.HasCheckConstraint("ck_duty_state", "\"State\" IN ('Offline','Online','Break','Busy')");
            t.HasCheckConstraint("ck_duty_trip", "(\"State\" = 'Busy') = (\"AssignedTrip\" IS NOT NULL)");
            t.HasCheckConstraint("ck_duty_presence", "(\"State\" = 'Offline') = (\"LastHeartbeat\" IS NULL)");
            t.HasCheckConstraint("ck_duty_vehicle", "(\"State\" = 'Offline') = (\"VehicleId\" IS NULL)");
            t.HasCheckConstraint("ck_duty_break", "(\"State\" = 'Break' AND \"BreakUntil\" IS NOT NULL AND \"ResumeMode\" IN ('Manual','Automatic') AND \"ResumeMode\" IS NOT NULL) OR (\"State\" <> 'Break' AND \"BreakUntil\" IS NULL AND \"ResumeMode\" IS NULL)");
            t.HasCheckConstraint("ck_duty_home", "(\"HomeLatitude\" IS NULL AND \"HomeLongitude\" IS NULL AND \"HomeUntil\" IS NULL) OR (\"State\" = 'Online' AND \"HomeLatitude\" IS NOT NULL AND \"HomeLatitude\" BETWEEN -90 AND 90 AND \"HomeLongitude\" IS NOT NULL AND \"HomeLongitude\" BETWEEN -180 AND 180 AND \"HomeUntil\" IS NOT NULL)");
        });
        b.HasKey(x => x.CaptainId);
        b.Property(x => x.CaptainId).ValueGeneratedNever();
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.ResumeMode).HasConversion<string>().HasMaxLength(16);
        b.HasIndex(x => x.AssignedTrip).IsUnique().HasFilter("\"AssignedTrip\" IS NOT NULL");
    }
}

public sealed class DutyObservationConfiguration : IEntityTypeConfiguration<DutyObservation>
{
    public void Configure(EntityTypeBuilder<DutyObservation> b)
    {
        b.ToTable("duty_observations","fleet",t=>
        {
            t.HasCheckConstraint("ck_duty_observation_shape","""
                "Version" > 0 AND "State" IN ('Offline','Online','Busy','Break')
                AND (("State" = 'Offline') = ("LastHeartbeat" IS NULL))
                """);
        });
        b.HasKey(x=>new{x.CaptainId,x.Version});
        b.Property(x=>x.Version).ValueGeneratedNever();
        b.Property(x=>x.State).HasConversion<string>().HasMaxLength(16);
        b.HasIndex(x=>new{x.CaptainId,x.ObservedAt,x.Version});
        b.HasOne<FleetDutyRecord>().WithMany().HasForeignKey(x=>x.CaptainId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CaptainProjectionStampConfiguration : IEntityTypeConfiguration<CaptainProjectionStamp>
{
    public void Configure(EntityTypeBuilder<CaptainProjectionStamp> b)
    {
        b.ToTable("captain_projection_stamps","fleet",t=>t.HasCheckConstraint("ck_captain_projection_stamp",
            """ "Version">0 AND "Fingerprint" ~ '^[0-9a-f]{64}$' """));
        b.HasKey(x=>x.CaptainId);b.Property(x=>x.CaptainId).ValueGeneratedNever();
        b.Property(x=>x.Version).IsConcurrencyToken();b.Property(x=>x.Fingerprint).HasMaxLength(64);
        b.HasOne<Nuqla.Domain.Identity.UserAccount>().WithMany().HasForeignKey(x=>x.CaptainId).OnDelete(DeleteBehavior.Restrict);
    }
}
