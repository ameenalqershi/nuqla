using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
namespace Nuqla.Infrastructure.Persistence;

public sealed class EfUnitOfWork(NuqlaDbContext db) : IUnitOfWork
{
    public async Task<IWorkTransaction> BeginAsync(string lockKey, CancellationToken ct)
    {
        if (db.Database.ProviderName is null) throw new AppFault(503, "storage_unavailable", "الخدمة غير جاهزة حاليًا");
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
            return new WorkTransaction(db, transaction);
        }
        catch { await transaction.DisposeAsync(); throw; }
    }
    public async Task SaveAsync(CancellationToken ct) => await db.SaveChangesAsync(ct);
    private sealed class WorkTransaction(NuqlaDbContext db, IDbContextTransaction transaction) : IWorkTransaction
    {
        public async Task CommitAsync(CancellationToken ct)
        { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); }
        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
