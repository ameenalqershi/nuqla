using Nuqla.Domain.Pricing;

namespace Nuqla.UnitTests.Pricing;

public sealed class FareCalculatorTests
{
    private static readonly Guid TariffId = Guid.NewGuid(), Zone = Guid.NewGuid(),
        Category = Guid.NewGuid(), Rider = Guid.NewGuid(), Pickup = Guid.NewGuid(), Destination = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 3, 0, 0, TimeSpan.Zero);

    private static FareTariff Tariff(long version = 1, long baseFare = 100, long perKm = 200,
        long perMinute = 60, long minimum = 0, long waiting = 30, int peak = 15000,
        int commission = 1250, bool enabled = true, DateTimeOffset? effective = null) =>
        new(TariffId, Zone, Category, version, baseFare, perKm, perMinute, minimum,
            waiting, peak, commission, effective ?? Now, enabled);

    private static FareQuote Quote(FareTariff tariff, long meters = 1500, int seconds = 90,
        bool peak = false, int seats = 4, TimeSpan? lifetime = null) =>
        FareCalculator.Issue(Rider, Pickup, Destination, Zone, Category, seats, meters,
            seconds, peak, tariff, Now, lifetime ?? TimeSpan.FromMinutes(5));

    [Fact]
    public void ServerComputesFareCommissionAndCaptainShareInYemeniMinorUnits()
    {
        var q = Quote(Tariff());
        Assert.Equal("YER", q.Currency);
        Assert.Equal(490L, q.AmountMinorUnits);
        Assert.Equal(61L, q.CommissionMinorUnits);
        Assert.Equal(429L, q.CaptainShareMinorUnits);
        Assert.Equal(1L, q.TariffVersion);
        Assert.Equal(Now.AddMinutes(5), q.ExpiresAt);
    }

    [Fact]
    public void QuoteDeadlinesMatchStoragePrecisionWithoutExtendingValidity()
    {
        var now = Now.AddTicks(7);
        var q = FareCalculator.Issue(Rider, Pickup, Destination, Zone, Category, 4, 1500, 90,
            false, Tariff(), now, TimeSpan.FromMinutes(5));
        Assert.Equal(Now, q.IssuedAt);
        Assert.Equal(Now.AddMinutes(5), q.ExpiresAt);
        Assert.Throws<ArgumentOutOfRangeException>(() => Quote(Tariff(), lifetime: TimeSpan.FromTicks(1)));
        q.MarkConsumed(Guid.NewGuid(), now);
        Assert.Equal(Now, q.ConsumedAt);
    }

    [Fact]
    public void PeakAndMinimumFareAreAppliedBeforeCommission()
    {
        var peak = Quote(Tariff(), peak: true);
        Assert.Equal(735L, peak.AmountMinorUnits);
        Assert.Equal(92L, peak.CommissionMinorUnits);
        var minimum = Quote(Tariff(minimum: 800), peak: true);
        Assert.Equal(800L, minimum.AmountMinorUnits);
        Assert.Equal(100L, minimum.CommissionMinorUnits);
    }

    [Theory]
    [InlineData(499, 0L)]
    [InlineData(500, 1L)]
    [InlineData(1500, 2L)]
    public void DistanceFractionsRoundOnceWithTiesUp(int meters, long expected)
    {
        Assert.Equal(expected, Quote(Tariff(baseFare: 0, perKm: 1, perMinute: 0), meters, 0).AmountMinorUnits);
    }

    [Fact]
    public void DistanceAndTimeFractionsAreCombinedBeforeRounding()
    {
        Assert.Equal(1L, Quote(Tariff(baseFare: 0, perKm: 1, perMinute: 1), 400, 24).AmountMinorUnits);
    }

    [Theory]
    [InlineData(0, 0L)]
    [InlineData(1, 1L)]
    [InlineData(59, 30L)]
    [InlineData(60, 30L)]
    public void WaitingUsesExactSeconds(int seconds, long expected) =>
        Assert.Equal(expected, FareCalculator.WaitingCharge(Tariff(), seconds));

    [Theory]
    [InlineData(0, 0L)]
    [InlineData(5000, 1L)]
    [InlineData(10000, 1L)]
    public void CommissionNeverExceedsFare(int bps, long expected)
    {
        var q = Quote(Tariff(baseFare: 1, perKm: 0, perMinute: 0, commission: bps));
        Assert.Equal(expected, q.CommissionMinorUnits);
        Assert.Equal(q.AmountMinorUnits, q.CommissionMinorUnits + q.CaptainShareMinorUnits);
    }

    [Fact]
    public void BookingRejectsExpiredStaleForeignOrInsufficientCapacityQuote()
    {
        var tariff = Tariff();
        var q = Quote(tariff);
        bool Book(Guid? rider = null, Guid? pickup = null, Guid? destination = null,
            Guid? zone = null, Guid? category = null, int seats = 4, int available = 4,
            FareTariff? current = null, DateTimeOffset? time = null) =>
            q.CanBook(rider ?? Rider, pickup ?? Pickup, destination ?? Destination, zone ?? Zone,
                category ?? Category, seats, available, current ?? tariff, time ?? Now);
        Assert.True(Book());
        Assert.True(Book(time: q.ExpiresAt.AddTicks(-1)));
        Assert.False(Book(time: q.ExpiresAt));
        Assert.False(Book(time: Now.AddTicks(-1)));
        Assert.False(Book(current: Tariff(version: 2)));
        Assert.False(Book(current: Tariff(enabled: false)));
        Assert.False(Book(current: Tariff(effective: Now.AddSeconds(1))));
        Assert.False(Book(rider: Guid.NewGuid()));
        Assert.False(Book(pickup: Guid.NewGuid()));
        Assert.False(Book(destination: Guid.NewGuid()));
        Assert.False(Book(zone: Guid.NewGuid()));
        Assert.False(Book(category: Guid.NewGuid()));
        Assert.False(Book(seats: 5));
        Assert.False(Book(seats: 0));
        Assert.False(Book(available: 3));
    }

    [Fact]
    public void ConsumedQuoteCannotBeBookedAgainAndCannotBeConsumedAtExpiry()
    {
        var tariff = Tariff();
        var q = Quote(tariff);
        Assert.Throws<ArgumentException>(() => q.MarkConsumed(Guid.Empty, Now));
        Assert.Throws<InvalidOperationException>(() => q.MarkConsumed(Guid.NewGuid(), q.ExpiresAt));
        Assert.Null(q.ConsumedBookingId);
        var bookingId = Guid.NewGuid();
        q.MarkConsumed(bookingId, Now);
        Assert.Equal(bookingId, q.ConsumedBookingId);
        Assert.Equal(Now, q.ConsumedAt);
        Assert.False(q.CanBook(Rider, Pickup, Destination, Zone, Category, 1, 4, tariff, Now));
        Assert.Throws<InvalidOperationException>(() => q.MarkConsumed(Guid.NewGuid(), Now));
    }

    [Fact]
    public void RejectsDisabledFutureOrWrongTariffAndInvalidInputs()
    {
        Assert.Throws<InvalidOperationException>(() => Quote(Tariff(enabled: false)));
        Assert.Throws<InvalidOperationException>(() => Quote(Tariff(effective: Now.AddSeconds(1))));
        Assert.Throws<InvalidOperationException>(() => FareCalculator.Issue(Rider, Pickup, Destination,
            Guid.NewGuid(), Category, 4, 1000, 60, false, Tariff(), Now, TimeSpan.FromMinutes(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Quote(Tariff(), meters: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Quote(Tariff(), seconds: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Quote(Tariff(), seats: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Quote(Tariff(), lifetime: TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => FareCalculator.WaitingCharge(Tariff(), -1));
    }

    [Fact]
    public void RejectsInvalidTariffAndFailsClosedOnOverflow()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Tariff(version: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Tariff(baseFare: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Tariff(perKm: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Tariff(perMinute: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Tariff(minimum: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Tariff(waiting: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Tariff(peak: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Tariff(commission: 10001));
        Assert.Throws<OverflowException>(() => Quote(Tariff(perKm: long.MaxValue), long.MaxValue));
        var max = Quote(Tariff(baseFare: long.MaxValue, perKm: 0, perMinute: 0, commission: 10000));
        Assert.Equal(long.MaxValue, max.AmountMinorUnits);
        Assert.Equal(long.MaxValue, max.CommissionMinorUnits);
        Assert.Equal(0L, max.CaptainShareMinorUnits);
    }
}
