using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Application.Promotions;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Pricing;
using Nuqla.Infrastructure.Promotions;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Trips;

namespace Nuqla.Api.Trips;

/// <summary>Explicit cash booking composition, not default production activation.
/// No permissive fallback for fare policy, providers or review evidence.</summary>
public static class TripBookingRegistration
{
    public static IServiceCollection AddCashTripBooking(this IServiceCollection services)
    {
        foreach(var required in new[]{typeof(CoordinatedFareContextResolver),typeof(IFareCandidateDiscovery),
            typeof(IFareRequestPolicyAuthority),typeof(FareRequestLimits),typeof(IPricingFleetCommitGuard),
            typeof(IPricingZoneCommitGuard),typeof(PricingService),typeof(TimeProvider)})
            if(services.Count(d=>d.ServiceType==required)!=1)
                throw new InvalidOperationException($"Exactly one {required.Name} required.");
        // Coupons come complete or not at all: the guard and the fare participant are registered together.
        var coupons=services.Any(d=>d.ServiceType==typeof(CoordinatedCouponFareParticipant));
        foreach(var owned in coupons?new[]{typeof(ITripBookingParticipant),typeof(TripBookingCommand)}:
            new[]{typeof(CoordinatedCouponFareParticipant),typeof(ICouponQuoteBindingStore),typeof(IPricingBookingCouponGuard),typeof(ITripBookingParticipant),typeof(TripBookingCommand)})
            if(services.Any(d=>d.ServiceType==owned))throw new InvalidOperationException($"Conflicting {owned.Name}.");
        if(services.Count(d=>d.ServiceType==typeof(ITripBookingPaymentAuthority))>1)
            throw new InvalidOperationException("Conflicting payment authority.");
        if(!services.Any(d=>d.ServiceType==typeof(ITripBookingPaymentAuthority)))
            services.AddScoped<ITripBookingPaymentAuthority,CashMethodCatalog>();
        if(!coupons)
        {
            services.AddScoped<ICouponQuoteBindingStore>(s=>new CouponQuoteBindingStore(s.GetRequiredService<NuqlaDbContext>()));
            services.AddScoped<IPricingBookingCouponGuard,PlainCashCouponGuard>();
        }
        services.AddScoped<ITripBookingParticipant,TripBookingParticipant>();
        services.AddScoped<TripBookingCommand>();
        return services;
    }

    public static void MapCashTripBooking(this IEndpointRouteBuilder app)
    {
        if(!app.ServiceProvider.GetRequiredService<IServiceProviderIsService>().IsService(typeof(TripBookingCommand)))
            throw new InvalidOperationException("Cash booking composition is required.");
        app.MapPost("/api/v1/trips",async(HttpContext c,JsonElement body,TripBookingCommand command,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            var actor=new AuthenticatedActor(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
                c.User.FindFirstValue(ClaimTypes.Role)!,[]);
            var trip=await command.ExecuteAsync(actor,c.Request.Headers["Idempotency-Key"].ToString(),
                RequestContracts.Decode<BookingRequest>(body),ct);
            c.Response.Headers.ETag=$"\"{trip.Version}\"";
            return Results.Ok(trip);
        }).ForOperation("bookTrip").RequireRateLimiting("maps");
    }
}
