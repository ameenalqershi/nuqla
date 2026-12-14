namespace Nuqla.Application.Pricing;

/// <summary>Transaction-local revalidation of a verified quote's category revision
/// and capacity. Acquire fleet eligibility lock after pricing/promotions, before
/// zones. No external I/O, independent commit or reservation implied.</summary>
public interface IPricingFleetCommitGuard
{
    Task RequireCurrentAsync(Guid categoryId, long categoryVersion, int seats, CancellationToken ct);
}
