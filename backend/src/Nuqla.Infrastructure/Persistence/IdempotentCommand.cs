using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Contracts.V1;

namespace Nuqla.Infrastructure.Persistence;

public sealed class IdempotentCommand(NuqlaDbContext db, IUnitOfWork work, TimeProvider clock) : IIdempotentCommand
{
    public Task<T> ExecuteAsync<T>(Guid actor, string operation, string key, object payload,
        string resourceLock, Func<Task<T>> execute, CancellationToken ct) =>
        ExecuteAsync(actor, operation, key, payload, resourceLock, () => Task.CompletedTask, execute, ct);

    public async Task<T> ExecuteAsync<T>(Guid actor, string operation, string key, object payload,
        string resourceLock, Func<Task> authorize, Func<Task<T>> execute, CancellationToken ct)
    {
        if (!Regex.IsMatch(key, @"\A[!-~]{16,128}\z"))
            throw AppFault.Invalid("يلزم مفتاح طلب صالح لمنع تكرار العملية");
        var options = ContractJson.CreateOptions();
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, options))));
        await using var transaction = await work.BeginAsync("idempotency:" + actor + ":" + operation + ":" + key, ct);
        var previous = await db.IdempotencyRecords.FindAsync([actor, operation, key], ct);
        if (previous is not null)
        {
            if (previous.RequestHash != hash)
                throw new AppFault(409, "idempotency_conflict", "استُخدم مفتاح الطلب لبيانات مختلفة");
            await authorize();
            return JsonSerializer.Deserialize<T>(previous.AnswerAt(clock.GetUtcNow()), options)!;
        }
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({resourceLock}, 0))", ct);
        await authorize();
        var result = await execute();
        var now = clock.GetUtcNow();
        db.IdempotencyRecords.Add(new IdempotencyRecord(actor, operation, key, hash, 200,
            JsonSerializer.Serialize(result, options), now, now.AddDays(30)));
        await transaction.CommitAsync(ct);
        return result;
    }
}
