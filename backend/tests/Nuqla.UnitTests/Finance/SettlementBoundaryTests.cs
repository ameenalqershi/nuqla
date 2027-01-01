using Nuqla.Domain.Finance;

namespace Nuqla.UnitTests.Finance;

/// <summary>A settlement refuses amounts nobody could pay, and lines larger than its own totals.</summary>
public sealed class SettlementBoundaryTests
{
    private static readonly DateTimeOffset To = new(2026, 12, 18, 21, 0, 0, TimeSpan.Zero);
    private static readonly Guid Captain = Guid.NewGuid();

    private static CashSettlementDraft Draft(long gross, long commission, int trips = 2, long discount = 0, long bonus = 0) =>
        new(Captain, Guid.NewGuid(), 1, To.AddDays(-7), To, To, gross, commission, trips, discount, bonus);

    private static CashSettlementLine Line(CashSettlementDraft draft, long gross, long commission, long discount) =>
        new(draft, Guid.NewGuid(), Captain, gross, commission, To.AddDays(-1), discount);

    [Fact]
    public void An_amount_due_always_has_a_magnitude()
    {
        var most = Draft(long.MaxValue, 0, bonus: long.MaxValue);
        Assert.Equal(long.MaxValue, Math.Abs(most.DueMinor));
        // One unit more is long.MinValue, whose magnitude does not exist.
        Assert.Throws<ArgumentException>(() => Draft(long.MaxValue, 0, discount: 1, bonus: long.MaxValue));
        Assert.Throws<ArgumentException>(() => Draft(long.MaxValue, 0, discount: long.MaxValue, bonus: long.MaxValue));
        Assert.Equal(-long.MaxValue, Draft(long.MaxValue, 1, discount: 1, bonus: long.MaxValue).DueMinor);
    }

    [Theory]
    [InlineData(1001, 100, 50)]
    [InlineData(1000, 101, 50)]
    [InlineData(1000, 100, 51)]
    public void A_line_never_exceeds_the_settlement_totals(long gross, long commission, long discount)
    {
        var draft = Draft(1000, 100, discount: 50);
        Assert.Throws<ArgumentException>(() => Line(draft, gross, commission, discount));
        Assert.Equal(1000, Line(draft, 1000, 100, 50).GrossMinor);
    }

    /// <summary>PostgreSQL keeps microseconds, so a period inside one of them is empty once it is stored (#202).</summary>
    [Fact]
    public void A_period_that_is_empty_once_stored_is_no_period()
    {
        CashSettlementDraft Of(DateTimeOffset from, DateTimeOffset to) => new(Captain, Guid.NewGuid(), 1, from, to, To, 1000, 100, 1);
        Assert.Throws<ArgumentException>(() => Of(To.AddTicks(-9), To.AddTicks(-1)));
        Assert.Throws<ArgumentException>(() => Of(To.AddTicks(-10), To.AddTicks(-1)));
        var shortest = Of(To.AddTicks(-11), To.AddTicks(-1));
        Assert.Equal((To.AddTicks(-20), To.AddTicks(-10)), (shortest.PeriodFrom, shortest.PeriodTo));
        // A line is compared as it will be stored too: inside the first microsecond, not in the one that ends the period.
        Assert.Equal(To.AddTicks(-20), new CashSettlementLine(shortest, Guid.NewGuid(), Captain, 1000, 100, To.AddTicks(-11)).ConfirmedAt);
        Assert.Throws<ArgumentException>(() => new CashSettlementLine(shortest, Guid.NewGuid(), Captain, 1000, 100, To.AddTicks(-10)));
    }
}
