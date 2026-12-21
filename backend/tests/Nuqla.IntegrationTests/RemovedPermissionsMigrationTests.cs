using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Persistence.Migrations;

namespace Nuqla.IntegrationTests;

/// <summary>Accounts and roles lose the permissions of the five operations that left the contract, and keep the rest.</summary>
public sealed class RemovedPermissionsMigrationTests
{
    [PostgresFact]
    public async Task Upgrade_takes_the_removed_permissions_off_accounts_and_roles_and_keeps_the_others()
    {
        const string previous = "20261220163409_PromotionCity";
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var pg = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", pg.Database ?? "", StringComparison.Ordinal);
        pg.Database = "nuqla_removed_permissions_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, pg.ConnectionString);
        await using var db = new NuqlaDbContext(options.Options);
        var created = false;
        try
        {
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            created = true;
            await db.GetService<IMigrator>().MigrateAsync(previous);
            var now = new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
            string[] kept = ["adm-01.getDashboard", "cus-02.listCities", "map-01.getFleetSnapshot"];
            var staff = new UserAccount(Guid.NewGuid(), "admin:rm-perm", "control", now);
            staff.SetPermissions([.. kept, .. RemoveUnservedPermissions.Removed]);
            var other = new UserAccount(Guid.NewGuid(), "admin:kept-perm", "control", now);
            other.SetPermissions(kept);
            var role = new StaffRoleRecord(Guid.NewGuid(), 1, "مشرف", "إدارة", false, [.. kept, "adm-01.getReportSummary", "map-01.getMapContext"]);
            db.AddRange(staff, other, role);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            await DatabaseMigrator.MigrateAsync(db);
            Assert.Contains(await db.Database.GetAppliedMigrationsAsync(), m => m.EndsWith("_RemoveUnservedPermissions", StringComparison.Ordinal));
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.Equal(kept, (await db.Set<UserAccount>().SingleAsync(a => a.Id == staff.Id)).Permissions.Order());
            Assert.Equal(kept, (await db.Set<UserAccount>().SingleAsync(a => a.Id == other.Id)).Permissions.Order());
            Assert.Equal(kept, (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Id == role.Id)).Permissions.Order());
            // A second run finds nothing left to change.
            await DatabaseMigrator.MigrateAsync(db);
            Assert.Equal(kept, (await db.Set<UserAccount>().AsNoTracking().SingleAsync(a => a.Id == staff.Id)).Permissions.Order());
        }
        finally
        {
            if (created) await db.Database.EnsureDeletedAsync();
        }
    }
}
