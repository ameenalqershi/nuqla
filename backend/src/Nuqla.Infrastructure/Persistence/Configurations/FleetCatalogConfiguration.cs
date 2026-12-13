using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Fleet;

namespace Nuqla.Infrastructure.Persistence.Configurations;

/// <summary>Explicit registration pending coordinated production migration.</summary>
public static class FleetCatalogConfiguration
{
    public static void Configure(ModelBuilder model, string schema = "fleet")
    {
        var c = model.Entity<FleetCategory>();
        c.ToTable("vehicle_categories", schema, t =>
        {
            t.HasCheckConstraint("ck_category_seats", "\"Seats\" > 0");
            t.HasCheckConstraint("ck_category_version", "\"Version\" > 0");
            t.HasCheckConstraint("ck_category_name", "length(btrim(\"Name\")) > 0");
        });
        c.HasKey(x => x.Id);
        c.Property(x => x.Id).ValueGeneratedNever();
        c.Property(x => x.Version).IsConcurrencyToken();
        c.Property(x => x.Name).HasMaxLength(120);
        c.Property(x => x.Requirements).HasMaxLength(2000);

        var v = model.Entity<RegisteredVehicle>();
        v.ToTable("vehicles", schema, t =>
        {
            t.HasCheckConstraint("ck_vehicle_capacity", "\"Seats\" > 0");
            t.HasCheckConstraint("ck_vehicle_year", "\"ManufactureYear\" BETWEEN 1900 AND 2100");
            t.HasCheckConstraint("ck_vehicle_version", "\"DetailsVersion\" BETWEEN 1 AND \"Version\"");
            t.HasCheckConstraint("ck_vehicle_status", "\"Approval\" IN ('Pending','Approved','Rejected','Disabled')");
            t.HasCheckConstraint("ck_vehicle_approval_revision", "(\"Approval\" = 'Approved') = (\"ApprovedCategoryVersion\" IS NOT NULL)");
            t.HasCheckConstraint("ck_vehicle_category_revision", "\"ApprovedCategoryVersion\" IS NULL OR \"ApprovedCategoryVersion\" > 0");
            t.HasCheckConstraint("ck_vehicle_required_text", "length(btrim(\"Make\")) > 0 AND length(btrim(\"Model\")) > 0 AND length(btrim(\"Plate\")) > 0 AND length(btrim(\"Color\")) > 0");
        });
        v.HasKey(x => x.Id);
        v.Property(x => x.Id).ValueGeneratedNever();
        v.Property(x => x.Version).IsConcurrencyToken();
        v.Property(x => x.Approval).HasConversion<string>().HasMaxLength(16);
        v.Property(x => x.Make).HasMaxLength(100);
        v.Property(x => x.Model).HasMaxLength(100);
        v.Property(x => x.Plate).HasMaxLength(64);
        v.Property(x => x.Color).HasMaxLength(64);
        v.HasIndex(x => x.CaptainId).IsUnique();
        v.HasOne<FleetCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
    }
}
