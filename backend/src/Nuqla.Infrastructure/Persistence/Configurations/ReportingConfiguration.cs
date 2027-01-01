using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Reporting;

namespace Nuqla.Infrastructure.Persistence.Configurations;

/// <summary>Explicit opt-in only. The serial integration owner must activate this mapping
/// together with a reviewed migration. It is intentionally not assembly-discovered.</summary>
public static class ReportingConfiguration
{
    public static void Configure(ModelBuilder model, string schema = "reporting")
    {
        var exports = model.Entity<ReportExport>();
        exports.ToTable("exports", schema, t =>
        {
            t.HasCheckConstraint("ck_report_export_owner", "owner_id <> '00000000-0000-0000-0000-000000000000'");
            t.HasCheckConstraint("ck_report_export_format", "format IN ('csv','pdf')");
            t.HasCheckConstraint("ck_report_export_status", "status IN ('Queued','Running','Ready','Failed')");
            t.HasCheckConstraint("ck_report_export_ready",
                "(status = 'Ready' AND expires_at IS NOT NULL AND artifact_key IS NOT NULL AND ready_at IS NOT NULL AND ready_at < expires_at) OR (status <> 'Ready' AND expires_at IS NULL AND artifact_key IS NULL AND ready_at IS NULL)");
            t.HasCheckConstraint("ck_report_export_deleted",
                "artifact_deleted_at IS NULL OR (status = 'Ready' AND expires_at IS NOT NULL AND artifact_deleted_at >= expires_at)");
            t.HasCheckConstraint("ck_report_export_artifact",
                "artifact_key IS NULL OR artifact_key = 'report-exports/' || replace(owner_id::text, '-', '') || '/' || replace(id::text, '-', '') || '.' || format");
            t.HasCheckConstraint("ck_report_export_city", "city_id IS NULL OR status = 'Ready'");
        });
        exports.HasKey(x => x.Id);
        exports.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        exports.Property(x => x.OwnerId).HasColumnName("owner_id").IsRequired();
        exports.Property(x => x.Format).HasColumnName("format").HasMaxLength(3).IsRequired();
        exports.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(8).IsConcurrencyToken();
        exports.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        exports.Property(x => x.ReadyAt).HasColumnName("ready_at");
        exports.Property(x => x.ArtifactDeletedAt).HasColumnName("artifact_deleted_at");
        exports.Property(x => x.ArtifactKey).HasColumnName("artifact_key").HasMaxLength(128);
        exports.Property(x => x.CityId).HasColumnName("city_id");
        exports.Property(x => x.Selection).HasColumnName("selection").HasColumnType("jsonb")
            .HasConversion(v => Encode(v), v => Decode(v)).IsRequired();
        exports.HasIndex(x => new { x.OwnerId, x.Id });
        exports.HasIndex(x => new { x.Status, x.Id });
        exports.HasIndex(x => new { x.ExpiresAt, x.Id }).HasFilter("status = 'Ready' AND artifact_deleted_at IS NULL");
    }

    private static string Encode(ReportSelection value) => JsonSerializer.Serialize(value);
    private static ReportSelection Decode(string value) =>
        JsonSerializer.Deserialize<ReportSelection>(value) ?? throw new InvalidOperationException("Missing stored report selection.");
}
