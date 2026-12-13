using Nuqla.Application.Common;
using Nuqla.Domain.Promotions;

namespace Nuqla.Application.Promotions;

/// <summary>Inconsistent authoritative facts are a dependency failure, not eligibility
/// denial and never a client validation error. Do not manufacture default counts.</summary>
internal static class CouponFactsGuard
{
    internal static void RequireConsistentCounts(CouponAccountFacts facts)
    {
        if (facts.CompletedTrips < 0 || facts.TotalRedemptions < 0 ||
            facts.ActorRedemptions < 0 || facts.ActorRedemptions > facts.TotalRedemptions)
            throw Unavailable();
    }

    internal static AppFault Unavailable() =>
        new(503, "storage_unavailable", "تعذر التحقق من أهلية القسيمة");
}
