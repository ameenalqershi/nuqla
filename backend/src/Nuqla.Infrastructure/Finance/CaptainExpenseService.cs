using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Finance;

/// <summary>The captain's own record of costs, next to what their cash trips left them.</summary>
public sealed class CaptainExpenseService(NuqlaDbContext db, IIdempotentCommand commands, TimeProvider clock)
{
    private const int MaximumPerCaptain = 5000;
    private static readonly TimeSpan Yemen = TimeSpan.FromHours(3);

    public Task<Expense> AddAsync(AuthenticatedActor actor, ExpenseInput input, string key, CancellationToken ct)
    {
        RequireCaptain(actor);
        var notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim();
        if (input.Amount.Currency != "YER" || input.Amount.MinorUnits is < 1 or > CaptainExpense.MaximumMinor) throw AppFault.Invalid("أدخل مبلغ المصروف");
        if (!CaptainExpense.Categories.Contains(input.Category, StringComparer.Ordinal)) throw AppFault.Invalid("اختر فئة المصروف");
        if (notes is { Length: > 500 }) throw AppFault.Invalid("الملاحظات طويلة");
        return commands.ExecuteAsync(actor.Id, "addExpense", key, input, "expenses:" + actor.Id, async () =>
        {
            var now = clock.GetUtcNow();
            if (input.IncurredAt > now || input.IncurredAt < now.AddYears(-1)) throw AppFault.Invalid("اختر تاريخًا خلال آخر سنة");
            if (await Own(actor).CountAsync(ct) >= MaximumPerCaptain) throw new AppFault(409, "state_conflict", "بلغت الحد الأقصى للمصروفات المسجلة");
            var expense = new CaptainExpense(actor.Id, input.Amount.MinorUnits, input.Category, input.IncurredAt, notes, now);
            db.Add(expense);
            return Map(expense);
        }, ct);
    }

    /// <summary>Newest first.</summary>
    public async Task<ExpensePage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        RequireCaptain(actor);
        if (limit is < 1 or > 100) throw AppFault.Invalid("حد الصفحة غير صالح");
        var rows = Own(actor);
        if (cursor is not null)
        {
            var last = Guid.TryParseExact(cursor, "N", out var id) ? await Own(actor).SingleOrDefaultAsync(x => x.Id == id, ct) : null;
            if (last is null) throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            rows = rows.Where(x => x.IncurredAt < last.IncurredAt || x.IncurredAt == last.IncurredAt &&
                (x.CreatedAt < last.CreatedAt || x.CreatedAt == last.CreatedAt && x.Id.CompareTo(last.Id) < 0));
        }
        var page = await rows.OrderByDescending(x => x.IncurredAt).ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(limit + 1).ToListAsync(ct);
        return new(page.Take(limit).Select(Map).ToArray(), page.Count > limit ? page[limit - 1].Id.ToString("N") : null);
    }

    /// <summary>This month in Yemen unless a period is given. The net is the fares of confirmed cash trips
    /// less the commission and these costs, so a month of repairs may end below zero. A given period stops before
    /// its end, so what lies on the border of two periods belongs to the later one only.</summary>
    public async Task<ExpenseSummary> SummaryAsync(AuthenticatedActor actor, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        RequireCaptain(actor);
        if (from is null != to is null) throw AppFault.Invalid("حدد بداية ونهاية الفترة معًا");
        var now = clock.GetUtcNow(); var local = now.ToOffset(Yemen);
        var begin = (from ?? new DateTimeOffset(local.Year, local.Month, 1, 0, 0, 0, Yemen)).ToUniversalTime();
        var end = (to ?? now).ToUniversalTime();
        // Without a period, what happens at this moment is part of the month so far.
        var stop = to is null ? end.AddTicks(TimeSpan.TicksPerMicrosecond) : end;
        if (begin > end || end - begin > TimeSpan.FromDays(366)) throw AppFault.Invalid("الفترة المالية غير صالحة");
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var spent = await Own(actor).Where(x => x.IncurredAt >= begin && x.IncurredAt < stop).SumAsync(x => x.AmountMinor, ct);
        var earned = await db.Set<TripLifecycle>().AsNoTracking().Where(t => t.CaptainId == actor.Id && t.Status == TripLifecycleStatus.Completed &&
            t.PaymentMethodId == InitialCashPolicy.MethodId && t.CashConfirmedAt >= begin && t.CashConfirmedAt < stop)
            .SumAsync(t => t.FinalFareMinor!.Value - t.FinalCommissionMinor!.Value, ct);
        await tx.CommitAsync(ct);
        return new(new(spent, "YER"), new(earned - spent, "YER"), begin, end);
    }

    public async Task DeleteAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        RequireCaptain(actor);
        if (await db.Set<CaptainExpense>().Where(x => x.Id == id && x.CaptainId == actor.Id).ExecuteDeleteAsync(ct) == 0) throw AppFault.Missing();
    }

    private IQueryable<CaptainExpense> Own(AuthenticatedActor actor) => db.Set<CaptainExpense>().AsNoTracking().Where(x => x.CaptainId == actor.Id);
    private static void RequireCaptain(AuthenticatedActor actor) { if (actor.Role != "captain" || actor.Id == Guid.Empty) throw AppFault.Forbidden(); }
    private static Expense Map(CaptainExpense x) => new(x.Id, new(x.AmountMinor, "YER"), x.Category, x.IncurredAt, x.Notes);
}
