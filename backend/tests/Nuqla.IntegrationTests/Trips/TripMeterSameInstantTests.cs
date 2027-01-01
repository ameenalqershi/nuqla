using Nuqla.Domain.Trips;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Trips;

/// <summary>What the tracking rule accepts, the meter can measure on: a second fix of one instant with a later
/// sequence adds nothing and does not cost the trip its measured fare (#202).</summary>
public sealed class TripMeterSameInstantTests
{
    [PostgresFact]
    public async Task Fixes_repeated_within_one_instant_leave_the_measured_fare_as_it_is()
    {
        await using var w=await C4TripWorld.CreateAsync("instant");
        await w.StartAsync();
        await w.FixOk(C3TripWorld.Pickup);
        for(var i=1;i<=4;i++)
        {
            w.Clock.Now=w.Clock.Now.AddSeconds(15);
            await w.FixOk(C3TripWorld.Between(i/4d));
            await w.FixOk(C3TripWorld.Between(i/4d));
        }
        var meter=(await w.Meter())!;
        Assert.False(meter.Invalidated);
        Assert.Equal((C4TripWorld.ExpectedMillimeters(4),10),(meter.DistanceMillimeters,meter.Samples));
        await w.Expect(200,"captain","POST",w.T+"/actions",C3TripWorld.Complete,4);
        var (fare,commission)=C3TripWorld.ExpectedFare(C4TripWorld.ExpectedMillimeters(4)/1000,60);
        var trip=await w.Lifecycle();
        Assert.Equal((TripFareBasis.Metered,fare,commission),(trip.FareBasis!.Value,trip.FinalFareMinor!.Value,trip.FinalCommissionMinor!.Value));
    }

    [PostgresFact]
    public async Task Two_places_in_one_instant_still_end_the_measuring()
    {
        await using var w=await C4TripWorld.CreateAsync("places");
        await w.StartAsync();
        w.Clock.Now=w.Clock.Now.AddSeconds(15);
        await w.FixOk(C3TripWorld.Between(0.25));
        await w.FixOk(C3TripWorld.Between(0.5));
        var meter=(await w.Meter())!;
        Assert.True(meter.Invalidated);Assert.Equal(2,meter.Samples);
    }
}
