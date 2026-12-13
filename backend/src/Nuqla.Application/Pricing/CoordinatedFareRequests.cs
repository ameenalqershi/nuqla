using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Pricing;

/// <summary>Explicitly approved deployment limits; no implicit commercial defaults.</summary>
public sealed record FareRequestLimits(TimeSpan Lifetime, TimeSpan MaximumRouteAge,
    TimeSpan PresenceLimit, int ScanLimit, int MaximumCategories)
{
    public void Validate()
    {
        if (Lifetime <= TimeSpan.Zero || MaximumRouteAge <= TimeSpan.Zero ||
            PresenceLimit <= TimeSpan.Zero || ScanLimit is < 1 or > 100 ||
            MaximumCategories is < 1 or > 100)
            throw new ArgumentException("Invalid fare request limits.");
    }
}

// FareRequest has no passenger-count or peak flag; these must come from a
// trusted approved product/policy authority, never a guessed client field.
public sealed record FareRequestPolicy(int Passengers, bool PeakApplies);
public interface IFareRequestPolicyAuthority
{
    Task<FareRequestPolicy> ResolveAsync(AuthenticatedActor actor, FareRequest request, CancellationToken ct);
}

public sealed class CoordinatedFareRequests(FareQuoteCommand command, FareOptionsService options,
    CoordinatedFareContextResolver resolver, IFleetCatalogStore catalog,
    IFareRequestPolicyAuthority policy, FareRequestLimits limits)
{
    public Task<FareQuote> QuoteAsync(AuthenticatedActor actor, string key, FareRequest request, CancellationToken ct) =>
        command.ExecuteAsync(actor, key, request, async token =>
        {
            var current = await policy.ResolveAsync(actor, request, token);
            var result = await resolver.ResolveAsync(actor, request, current.Passengers, current.PeakApplies,
                limits.MaximumRouteAge, limits.PresenceLimit, limits.ScanLimit, token);
            return new(result.Fare, result.CategoryName, result.PickupEtaMinSeconds, result.PickupEtaMaxSeconds);
        }, limits.Lifetime, limits.MaximumRouteAge, ct);

    public Task<FareOptions> OptionsAsync(AuthenticatedActor actor, FareRequest request, CancellationToken ct) =>
        options.IssueAsync(actor, request, async token =>
        {
            var current = await policy.ResolveAsync(actor, request, token);
            return await resolver.ResolveOptionsAsync(actor, request, catalog, current.Passengers,
                current.PeakApplies, limits.MaximumCategories, limits.MaximumRouteAge,
                limits.PresenceLimit, limits.ScanLimit, token);
        }, limits.MaximumCategories, limits.Lifetime, limits.MaximumRouteAge, ct);
}
