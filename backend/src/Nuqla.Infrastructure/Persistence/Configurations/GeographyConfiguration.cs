using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Geography;

namespace Nuqla.Infrastructure.Persistence.Configurations;

/// <summary>Explicit opt-in until the shared migration reservation is handed off.
/// Register Apply in NuqlaDbContext and generate a reviewed migration together.
/// Do not auto-discover this mapping before the migration snapshot is updated.</summary>
public static class GeographyConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var locations = model.Entity<CaptainLocationRow>();
        locations.ToTable("captain_locations", "geography", t =>
        {
            t.HasCheckConstraint("ck_captain_location_lat", "\"Latitude\" BETWEEN -90 AND 90");
            t.HasCheckConstraint("ck_captain_location_lon", "\"Longitude\" BETWEEN -180 AND 180");
            t.HasCheckConstraint("ck_captain_location_accuracy", "\"AccuracyMeters\" >= 0 AND \"AccuracyMeters\" < 'Infinity'::float8");
            t.HasCheckConstraint("ck_captain_location_sequence", "\"Sequence\" >= 0");
            t.HasCheckConstraint("ck_captain_location_heading", "\"HeadingDegrees\" IS NULL OR (\"HeadingDegrees\" >= 0 AND \"HeadingDegrees\" < 360)");
            t.HasCheckConstraint("ck_captain_location_speed", "\"SpeedMetersPerSecond\" IS NULL OR (\"SpeedMetersPerSecond\" >= 0 AND \"SpeedMetersPerSecond\" < 'Infinity'::float8)");
        });
        locations.HasKey(x => x.CaptainId);
        locations.Property(x => x.CaptainId).ValueGeneratedNever();
        locations.Property(x => x.Sequence).IsConcurrencyToken();
        locations.HasIndex(x => x.RecordedAt);
        locations.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.CaptainId).OnDelete(DeleteBehavior.Cascade);

        var zones = model.Entity<ServiceZoneRow>();
        zones.ToTable("service_zones", "geography", t =>
        {
            t.HasCheckConstraint("ck_service_zone_version", "\"Version\" >= 1");
            t.HasCheckConstraint("ck_service_zone_multiplier", "\"PriceMultiplierBasisPoints\" BETWEEN 1 AND 100000");
            t.HasCheckConstraint("ck_service_zone_name", "length(btrim(\"Name\")) BETWEEN 1 AND 200");
            t.HasCheckConstraint("ck_service_zone_city", "\"CityId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
            t.HasCheckConstraint("ck_service_zone_polygon", "CASE WHEN jsonb_typeof(\"PolygonJson\") = 'array' THEN jsonb_array_length(\"PolygonJson\") BETWEEN 3 AND 512 ELSE FALSE END");
        });
        zones.HasKey(x => x.Id);
        zones.Property(x => x.Id).ValueGeneratedNever();
        zones.Property(x => x.Name).HasMaxLength(200).IsRequired();
        zones.Property(x => x.PolygonJson).HasColumnType("jsonb").IsRequired();
        zones.Property(x => x.Version).IsConcurrencyToken();
        zones.HasIndex(x => new { x.CityId, x.Id });
    }
}
