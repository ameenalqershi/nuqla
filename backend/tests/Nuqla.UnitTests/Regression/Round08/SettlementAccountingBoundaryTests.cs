using Nuqla.Domain.Finance;

namespace Nuqla.UnitTests.Regression.Round08;

public sealed class SettlementAccountingBoundaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static Guid G() => Guid.NewGuid();
    private static CashSettlementDraft Draft(long gross = 1000, long commission = 100,
        long discount = 50, long bonus = 0) => new(G(), G(), 1, Now.AddDays(-7), Now, Now, gross, commission, 2, discount, bonus);

    // The wire projection represents money due as a nonnegative amount and a direction.
    // Int64.MinValue cannot be represented that way; the preparation service already rejects it.
    [Fact]
    public void DraftRejectsNegativeDueWhoseMagnitudeCannotFitMoney()
    {
        Assert.Throws<ArgumentException>(() => Draft(long.MaxValue, 0, 1, long.MaxValue));
    }

    // Internal domain hardening: a single line cannot exceed the immutable header totals.
    // The database's deferred aggregate guard is a separate layer.
    [Theory]
    [InlineData(1001, 100, 50)]
    [InlineData(500, 101, 50)]
    [InlineData(500, 100, 51)]
    public void IndividualLineCannotExceedAnyHeaderTotal(long gross, long commission, long discount)
    {
        var draft = Draft();
        Assert.Throws<ArgumentException>(() => new CashSettlementLine(draft, G(), draft.CaptainId,
            gross, commission, draft.PeriodFrom, discount));
    }

    [Theory]
    [InlineData(500, 50, 25)]
    [InlineData(1000, 100, 50)]
    public void ConsistentLineCanBeRepresented(long gross, long commission, long discount)
    {
        var draft = Draft();
        var line = new CashSettlementLine(draft, G(), draft.CaptainId, gross, commission, draft.PeriodFrom, discount);
        Assert.Equal((gross, commission, discount), (line.GrossMinor, line.CommissionMinor, line.DiscountMinor));
    }

    [Fact]
    public void MaximumRepresentableDebtRetainsItsDirection()
    {
        var draft = Draft(long.MaxValue, 0, 0, long.MaxValue);
        Assert.Equal(-long.MaxValue, draft.DueMinor);
        Assert.Equal(long.MaxValue, Math.Abs(draft.DueMinor));
    }

    [Fact]
    public void DebtBeyondInt64CannotWrapIntoAnOppositePayment()
    {
        Assert.Throws<ArgumentException>(() => Draft(long.MaxValue, 0, 2, long.MaxValue));
    }

    [Fact]
    public void ZeroDueDoesNotInventACommissionOrWalletMovement()
    {
        var draft = Draft(1000, 100, 50, 50);
        Assert.Equal(0L, draft.DueMinor);
        Assert.Equal(900L, draft.NetMinor);
    }
}
