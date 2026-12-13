using System.Data;
using Microsoft.EntityFrameworkCore;
namespace Nuqla.Infrastructure.Persistence;

public static class DatabaseMigrator
{
    /// <summary>Serialize schema changes before EF reads migration history, including first deployment.</summary>
    public static async Task MigrateAsync(NuqlaDbContext db, CancellationToken ct = default)
    {
        var opened = db.Database.GetDbConnection().State != ConnectionState.Open;
        if (opened) await db.Database.OpenConnectionAsync(ct);
        var locked = false;
        try
        {
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_lock(7315410697731881)", ct);
            locked = true;
            await db.Database.MigrateAsync(ct);
        }
        finally
        {
            try
            {
                if (locked && db.Database.GetDbConnection().State == ConnectionState.Open)
                    await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_unlock(7315410697731881)", CancellationToken.None);
            }
            finally { if (opened) await db.Database.CloseConnectionAsync(); }
        }
    }
}
