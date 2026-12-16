using Nuqla.Domain.Pricing;

namespace Nuqla.Application.Pricing;

public interface IPricingRepository
{
    Task<FareTariff?> LatestAsync(Guid tariffId, CancellationToken ct);
    Task<FareTariff?> EffectiveAsync(Guid zoneId, Guid categoryId, DateTimeOffset now, CancellationToken ct);
    Task<IReadOnlyList<FareTariff>> ListLatestAsync(Guid? after, int take, CancellationToken ct);
    Task<FareQuote?> FindQuoteAsync(Guid riderId, Guid quoteId, CancellationToken ct);
    // Requires an existing READ COMMITTED booking transaction and holds the pricing tariff lock until its end.
    Task<FareQuote?> LockOwnedQuoteForBookingAsync(Guid riderId, Guid quoteId, CancellationToken ct);
    Task AcquireTariffLockAsync(CancellationToken ct);
    void AddTariff(FareTariff tariff);
    void AddQuote(FareQuote quote);
    void AddPresentation(FareQuotePresentation presentation);
}
