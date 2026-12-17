using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Identity;

namespace Nuqla.Infrastructure.Persistence.Configurations;

internal static class CaptainExpenseConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var expense = model.Entity<CaptainExpense>();
        expense.ToTable("captain_expenses", "finance", t =>
        {
            t.HasCheckConstraint("ck_captain_expense_amount", $"\"AmountMinor\" BETWEEN 1 AND {CaptainExpense.MaximumMinor}");
            t.HasCheckConstraint("ck_captain_expense_category", $"\"Category\" IN ({string.Join(',', CaptainExpense.Categories.Select(c => $"'{c}'"))})");
        });
        expense.HasKey(x => x.Id); expense.Property(x => x.Id).ValueGeneratedNever();
        expense.Property(x => x.Category).HasMaxLength(20); expense.Property(x => x.Notes).HasMaxLength(500);
        expense.HasIndex(x => new { x.CaptainId, x.IncurredAt, x.Id });
        expense.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.CaptainId).OnDelete(DeleteBehavior.Restrict);
    }
}
