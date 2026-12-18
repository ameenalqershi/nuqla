using Nuqla.Domain.Geography;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;

namespace Nuqla.UnitTests.Trips;

/// <summary>Every trip state against every lifecycle command. Exactly the listed
/// moves may succeed; every other move must be refused without changing the trip.</summary>
public sealed class TripStateMachineTests
{
    private static readonly DateTimeOffset Booked = new(2026,12,18,6,0,0,TimeSpan.Zero);
    private static readonly Guid Policy = Guid.NewGuid();

    public enum Stage { Searching, Assigned, Arriving, Arrived, InProgress, Completed, CashConfirmed, Cancelled, NoShow }
    public enum Command { Assign, Release, Arriving, Arrived, Start, Complete, ConfirmCash, RiderCancel, CaptainCancel, NoShow }

    private static readonly Dictionary<Stage,Command[]> Allowed = new()
    {
        [Stage.Searching] = [Command.Assign, Command.RiderCancel],
        [Stage.Assigned] = [Command.Release, Command.Arriving, Command.Arrived, Command.RiderCancel, Command.CaptainCancel],
        [Stage.Arriving] = [Command.Release, Command.Arrived, Command.RiderCancel, Command.CaptainCancel],
        [Stage.Arrived] = [Command.Start, Command.RiderCancel, Command.CaptainCancel, Command.NoShow],
        [Stage.InProgress] = [Command.Complete],
        [Stage.Completed] = [Command.ConfirmCash],
        [Stage.CashConfirmed] = [],
        [Stage.Cancelled] = [],
        [Stage.NoShow] = [],
    };

    private static readonly Dictionary<(Stage,Command),TripLifecycleStatus> Lands = new()
    {
        [(Stage.Searching,Command.Assign)] = TripLifecycleStatus.Assigned,
        [(Stage.Assigned,Command.Release)] = TripLifecycleStatus.Searching,
        [(Stage.Arriving,Command.Release)] = TripLifecycleStatus.Searching,
        [(Stage.Assigned,Command.Arriving)] = TripLifecycleStatus.Arriving,
        [(Stage.Assigned,Command.Arrived)] = TripLifecycleStatus.Arrived,
        [(Stage.Arriving,Command.Arrived)] = TripLifecycleStatus.Arrived,
        [(Stage.Arrived,Command.Start)] = TripLifecycleStatus.InProgress,
        [(Stage.InProgress,Command.Complete)] = TripLifecycleStatus.Completed,
        [(Stage.Completed,Command.ConfirmCash)] = TripLifecycleStatus.Completed,
        [(Stage.Arrived,Command.NoShow)] = TripLifecycleStatus.NoShow,
    };

    public static TheoryData<Stage,Command> Every()
    {
        var data = new TheoryData<Stage,Command>();
        foreach (var stage in Enum.GetValues<Stage>())
            foreach (var command in Enum.GetValues<Command>()) data.Add(stage,command);
        return data;
    }

    public static TheoryData<Stage,Command> Permitted()
    {
        var data = new TheoryData<Stage,Command>();
        foreach (var (stage,commands) in Allowed)
            foreach (var command in commands) data.Add(stage,command);
        return data;
    }

    public static TheoryData<Stage,Command> CaptainMoves()
    {
        var data = new TheoryData<Stage,Command>();
        foreach (var (stage,commands) in Allowed)
            foreach (var command in commands.Where(c => c is not (Command.Assign or Command.RiderCancel)))
                data.Add(stage,command);
        return data;
    }

    [Theory]
    [MemberData(nameof(Every))]
    public void Only_listed_moves_succeed_and_refused_moves_change_nothing(Stage stage, Command command)
    {
        var journey = new Journey(cash: true).To(stage);
        var before = journey.Snapshot();
        if (Allowed[stage].Contains(command))
        {
            journey.Run(command);
            Assert.Equal(before.Version + 1, journey.Trip.Version);
            Assert.True(journey.Trip.UpdatedAt >= before.UpdatedAt);
            var expected = command is Command.RiderCancel or Command.CaptainCancel
                ? TripLifecycleStatus.Cancelled : Lands[(stage,command)];
            Assert.Equal(expected, journey.Trip.Status);
        }
        else
        {
            Assert.ThrowsAny<Exception>(() => journey.Run(command));
            Assert.Equal(before, journey.Snapshot());
        }
    }

    [Theory]
    [MemberData(nameof(Permitted))]
    public void A_stale_version_is_refused_for_every_permitted_move(Stage stage, Command command)
    {
        var journey = new Journey(cash: true).To(stage);
        var before = journey.Snapshot();
        Assert.ThrowsAny<Exception>(() => journey.Run(command, versionOffset: -1));
        Assert.ThrowsAny<Exception>(() => journey.Run(command, versionOffset: +1));
        Assert.Equal(before, journey.Snapshot());
        journey.Run(command);
        Assert.Equal(before.Version + 1, journey.Trip.Version);
    }

    [Theory]
    [MemberData(nameof(Permitted))]
    public void Time_cannot_run_backwards_for_any_permitted_move(Stage stage, Command command)
    {
        var journey = new Journey(cash: true).To(stage);
        var before = journey.Snapshot();
        Assert.ThrowsAny<Exception>(() => journey.Run(command, at: before.UpdatedAt.AddSeconds(-1)));
        Assert.Equal(before, journey.Snapshot());
    }

    [Theory]
    [MemberData(nameof(CaptainMoves))]
    public void Another_captain_or_the_rider_cannot_drive_the_trip(Stage stage, Command command)
    {
        foreach (var actor in new[] { Guid.NewGuid(), Journey.Rider, Guid.Empty })
        {
            var journey = new Journey(cash: true).To(stage);
            var before = journey.Snapshot();
            Assert.ThrowsAny<Exception>(() => journey.Run(command, captain: actor));
            Assert.Equal(before, journey.Snapshot());
        }
    }

    [Theory]
    [InlineData(Stage.Searching)]
    [InlineData(Stage.Assigned)]
    [InlineData(Stage.Arriving)]
    [InlineData(Stage.Arrived)]
    public void Electronic_trips_cannot_be_cancelled_released_or_reported_absent(Stage stage)
    {
        foreach (var command in new[] { Command.RiderCancel, Command.CaptainCancel, Command.Release, Command.NoShow })
        {
            var journey = new Journey(cash: false).To(stage);
            Assert.False(journey.Trip.CanCancelBeforeStart);
            var before = journey.Snapshot();
            Assert.ThrowsAny<Exception>(() => journey.Run(command));
            Assert.Equal(before, journey.Snapshot());
        }
    }

    [Fact]
    public void Electronic_trip_completes_but_never_takes_a_cash_confirmation()
    {
        var journey = new Journey(cash: false).To(Stage.Completed);
        Assert.Equal(TripLifecycleStatus.Completed, journey.Trip.Status);
        var before = journey.Snapshot();
        Assert.ThrowsAny<Exception>(() => journey.Run(Command.ConfirmCash));
        Assert.Equal(before, journey.Snapshot());
    }

    [Fact]
    public void Full_cash_journey_records_every_milestone_in_order()
    {
        var journey = new Journey(cash: true);
        var trip = journey.Trip;
        Assert.Equal((TripLifecycleStatus.Searching, 1L), (trip.Status, trip.Version));
        var seen = new List<(TripLifecycleStatus,long)>();
        foreach (var command in new[] { Command.Assign, Command.Arriving, Command.Arrived, Command.Start, Command.Complete, Command.ConfirmCash })
        {
            journey.Run(command);
            seen.Add((trip.Status, trip.Version));
        }
        Assert.Equal(new (TripLifecycleStatus,long)[]
        {
            (TripLifecycleStatus.Assigned,2), (TripLifecycleStatus.Arriving,3), (TripLifecycleStatus.Arrived,4),
            (TripLifecycleStatus.InProgress,5), (TripLifecycleStatus.Completed,6), (TripLifecycleStatus.Completed,7),
        }, seen);
        Assert.Equal(Journey.Captain, trip.CaptainId);
        Assert.True(trip.BookedAt < trip.AssignedAt);
        Assert.True(trip.AssignedAt < trip.ArrivedAt);
        Assert.True(trip.ArrivedAt < trip.StartedAt);
        Assert.True(trip.StartedAt < trip.CompletedAt);
        Assert.True(trip.CompletedAt < trip.CashConfirmedAt);
        Assert.Equal(6, trip.CashConfirmationRequestVersion);
        Assert.NotNull(trip.FinalFareMinor);
        Assert.InRange(trip.FinalCommissionMinor!.Value, 0, trip.FinalFareMinor!.Value);
        Assert.Equal(trip.FinalFareMinor, trip.AmountDueMinor);
        Assert.Null(trip.CancelledAt);
        Assert.Null(trip.NoShowObservedAt);
    }

    [Fact]
    public void Released_trip_can_be_taken_by_another_captain_and_finished()
    {
        var journey = new Journey(cash: true).To(Stage.Arriving);
        journey.Run(Command.Release);
        Assert.Null(journey.Trip.CaptainId);
        var replacement = Guid.NewGuid();
        journey.Trip.Assign(journey.Trip.Version, replacement, Guid.NewGuid(), journey.Next());
        journey.Driver = replacement;
        foreach (var command in new[] { Command.Arrived, Command.Start, Command.Complete, Command.ConfirmCash }) journey.Run(command);
        Assert.Equal(replacement, journey.Trip.CaptainId);
        Assert.NotNull(journey.Trip.CashConfirmedAt);
    }

    [Fact]
    public void A_rider_cannot_be_their_own_captain()
    {
        var journey = new Journey(cash: true);
        Assert.Throws<InvalidOperationException>(() =>
            journey.Trip.Assign(1, Journey.Rider, Guid.NewGuid(), journey.Next()));
        Assert.Equal(TripLifecycleStatus.Searching, journey.Trip.Status);
    }

    [Theory]
    [InlineData(0, 2500, 0)]
    [InlineData(100, 2500, 100)]
    // The whole quoted fare was promised, but the trip turned out shorter:
    // the rider pays nothing, never a negative amount.
    [InlineData(490, 100, -1)]
    public void Coupon_discount_lowers_only_what_the_rider_pays(long discount, long meters, long applied)
    {
        var journey = new Journey(cash: true, discount: discount) { Meters = meters }.To(Stage.Completed);
        Assert.Equal(discount, journey.Trip.DiscountMinor);
        var trip = journey.Trip;
        var fare = trip.FinalFareMinor!.Value;
        var expectedApplied = applied < 0 ? fare : applied;
        if (applied < 0) Assert.True(fare < discount);
        Assert.Equal(expectedApplied, trip.AppliedDiscountMinor);
        Assert.Equal(fare - expectedApplied, trip.AmountDueMinor);
        Assert.True(trip.AmountDueMinor >= 0);
        Assert.InRange(trip.FinalCommissionMinor!.Value, 0, fare);
    }

    [Fact]
    public void Cancellation_quote_is_spent_by_any_other_change_to_the_trip()
    {
        var journey = new Journey(cash: true).To(Stage.Assigned);
        var trip = journey.Trip;
        var quote = new TripCancellationQuote(Guid.NewGuid(), trip, Journey.Rider, "rider", "changed",
            Policy, 1, journey.Next(), TimeSpan.FromMinutes(5));
        journey.Run(Command.Arriving);
        Assert.Throws<InvalidOperationException>(() => trip.CancelBeforeStart(trip.Version, quote, Journey.Rider,
            "rider", "changed", Policy, 1, journey.Next()));
        Assert.Equal(TripLifecycleStatus.Arriving, trip.Status);
    }

    [Fact]
    public void Expired_cancellation_quote_is_refused()
    {
        var journey = new Journey(cash: true).To(Stage.Assigned);
        var trip = journey.Trip;
        var issued = journey.Next();
        var quote = new TripCancellationQuote(Guid.NewGuid(), trip, Journey.Rider, "rider", "changed",
            Policy, 1, issued, TimeSpan.FromMinutes(1));
        Assert.Throws<InvalidOperationException>(() => trip.CancelBeforeStart(trip.Version, quote, Journey.Rider,
            "rider", "changed", Policy, 1, issued.AddMinutes(1)));
        trip.CancelBeforeStart(trip.Version, quote, Journey.Rider, "rider", "changed", Policy, 1, issued.AddSeconds(59));
        Assert.Equal(TripLifecycleStatus.Cancelled, trip.Status);
    }

    [Fact]
    public void Absence_needs_the_full_wait_at_the_pickup()
    {
        var journey = new Journey(cash: true).To(Stage.Arrived);
        var trip = journey.Trip;
        var arrived = trip.ArrivedAt!.Value;
        var early = new LocationObservation(trip.PickupPoint, arrived.AddSeconds(119), 5, 1);
        Assert.Throws<InvalidOperationException>(() => trip.ReportNoShow(trip.Version, Journey.Captain, Policy, 1, 120, 100,
            early, arrived.AddSeconds(119)));
        foreach (var wait in new[] { 119, 1801 })
            Assert.Throws<InvalidOperationException>(() => trip.ReportNoShow(trip.Version, Journey.Captain, Policy, 1, wait, 100,
                new LocationObservation(trip.PickupPoint, arrived.AddSeconds(1900), 5, 1), arrived.AddSeconds(1900)));
        Assert.Equal(TripLifecycleStatus.Arrived, trip.Status);
        var onTime = new LocationObservation(trip.PickupPoint, arrived.AddSeconds(120), 5, 2);
        trip.ReportNoShow(trip.Version, Journey.Captain, Policy, 1, 120, 100, onTime, arrived.AddSeconds(120));
        Assert.Equal(TripLifecycleStatus.NoShow, trip.Status);
        Assert.Null(trip.FinalFareMinor);
    }

    private sealed record State(TripLifecycleStatus Status, long Version, Guid? Captain, Guid? Offer,
        DateTimeOffset UpdatedAt, DateTimeOffset? StartedAt, long? FinalFare, DateTimeOffset? CashConfirmedAt,
        DateTimeOffset? CancelledAt, DateTimeOffset? NoShowAt);

    /// <summary>Builds a trip and drives it through the real domain commands only.</summary>
    private sealed class Journey
    {
        public static readonly Guid Rider = Guid.NewGuid();
        public static readonly Guid Captain = Guid.NewGuid();
        public Guid Driver { get; set; } = Captain;
        public long Meters { get; init; } = 2500;
        private readonly FareTariff _tariff;
        private DateTimeOffset _clock;
        public TripLifecycle Trip { get; }

        public Journey(bool cash, long discount = 0)
        {
            var zone = Guid.NewGuid(); var category = Guid.NewGuid();
            _tariff = new FareTariff(Guid.NewGuid(),zone,category,1,100,200,60,0,30,10000,1250,Booked,true);
            var quote = FareCalculator.Issue(Rider,Guid.NewGuid(),Guid.NewGuid(),zone,category,4,1500,90,
                false,_tariff,Booked,TimeSpan.FromMinutes(5));
            quote.BindRouteEvidence(new(zone,1,10000,zone,1,10000,1,15.35,44.2,15.4,44.3,Booked));
            var id = Guid.NewGuid();
            _clock = Booked.AddSeconds(1);
            quote.MarkConsumed(id,_clock);
            Assert.Equal(490, quote.AmountMinorUnits); // 100 base + 1.5 km x 200 + 1.5 min x 60
            Trip = TripLifecycle.CreateSearching(id,Rider,cash ? InitialCashPolicy.MethodId : Guid.NewGuid(),quote,discount);
        }

        public DateTimeOffset Next() => _clock = _clock.AddMinutes(5);

        public Journey To(Stage stage)
        {
            Command[] path = stage switch
            {
                Stage.Searching => [],
                Stage.Assigned => [Command.Assign],
                Stage.Arriving => [Command.Assign, Command.Arriving],
                Stage.Arrived => [Command.Assign, Command.Arriving, Command.Arrived],
                Stage.InProgress => [Command.Assign, Command.Arriving, Command.Arrived, Command.Start],
                Stage.Completed => [Command.Assign, Command.Arriving, Command.Arrived, Command.Start, Command.Complete],
                Stage.CashConfirmed => [Command.Assign, Command.Arriving, Command.Arrived, Command.Start, Command.Complete, Command.ConfirmCash],
                Stage.Cancelled => [Command.Assign, Command.RiderCancel],
                Stage.NoShow => [Command.Assign, Command.Arriving, Command.Arrived, Command.NoShow],
                _ => throw new ArgumentOutOfRangeException(nameof(stage)),
            };
            foreach (var command in path) Run(command);
            return this;
        }

        public void Run(Command command, int versionOffset = 0, DateTimeOffset? at = null, Guid? captain = null)
        {
            var version = Trip.Version + versionOffset;
            var when = at ?? Next();
            var who = captain ?? Driver;
            switch (command)
            {
                case Command.Assign: Trip.Assign(version, who, Guid.NewGuid(), when); break;
                case Command.Release: Trip.ReleaseForReassignment(version, who, Trip.OfferId ?? Guid.NewGuid(), when); break;
                case Command.Arriving: Trip.MarkArriving(version, who, when); break;
                case Command.Arrived: Trip.MarkArrived(version, who, when); break;
                case Command.Start: Trip.MarkStarted(version, who, when); break;
                case Command.Complete:
                    var started = Trip.StartedAt ?? when.AddMinutes(-1);
                    var duration = (int)Math.Max(1, Math.Min(600, (when - started).TotalSeconds));
                    Trip.MarkCompleted(version, who, new MeteredCompletionEvidence(Trip.Id, Trip.Version,
                        Guid.NewGuid(), Policy, Meters, duration, false, when), _tariff, when);
                    break;
                case Command.ConfirmCash: Trip.ConfirmCash(version, who, new string('a', 64), when); break;
                case Command.RiderCancel: Cancel(version, Rider, "rider", when); break;
                case Command.CaptainCancel: Cancel(version, who, "captain", when); break;
                case Command.NoShow:
                    var point = Trip.PickupPoint;
                    Trip.ReportNoShow(version, who, Policy, 1, 120, 100,
                        new LocationObservation(point, when, 5, 7), when);
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(command));
            }
        }

        private void Cancel(long version, Guid actor, string role, DateTimeOffset when)
        {
            var quote = new TripCancellationQuote(Guid.NewGuid(), Trip, actor, role, "changed", Policy, 1,
                when, TimeSpan.FromMinutes(1));
            Trip.CancelBeforeStart(version, quote, actor, role, "changed", Policy, 1, when);
        }

        public State Snapshot() => new(Trip.Status, Trip.Version, Trip.CaptainId, Trip.OfferId, Trip.UpdatedAt,
            Trip.StartedAt, Trip.FinalFareMinor, Trip.CashConfirmedAt, Trip.CancelledAt, Trip.NoShowObservedAt);
    }
}
