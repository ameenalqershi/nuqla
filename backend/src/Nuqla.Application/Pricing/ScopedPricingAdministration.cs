using System.Security.Cryptography;
using System.Text.Json;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Pricing;

/// <summary>Opt-in administration only. Neither registers nor invents an authority.</summary>
public sealed class ScopedPricingAdministration(PricingService pricing, IPricingAdministrationAuthority authority)
{
    public Task<PricingRule> UpdateAsync(AuthenticatedActor actor, Guid id, long version,
        PricingRuleInput input, CancellationToken ct) =>
        pricing.ReviseApprovedAsync(actor, id, version, input, authority, ct);

    public static string ComputeDigest(PricingRule before, PricingRule after) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { Operation = "updatePricing", Before = before, After = after }, ContractJson.CreateOptions())));
}
