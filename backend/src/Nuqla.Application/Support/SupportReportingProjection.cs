using Nuqla.Application.Identity;

namespace Nuqla.Application.Support;

// Explicit resolved city and all original report filters. Dashboard counts current
// open tickets, not alerts; rider complaints use the half-open creation interval.
public sealed record SupportReportRequest(string Operation, Guid CityId,
    DateTimeOffset? From = null, DateTimeOffset? To = null, Guid? ZoneId = null,
    Guid? CategoryId = null, Guid? PaymentMethodId = null, string? Status = null);

// Authority must attest the complete set for this exact selection, including
// complaint classification for getRiderReport. Null/incomplete never means zero.
public sealed record SupportReportTicketScope(string Revision, IReadOnlyCollection<Guid> TicketIds, bool IsComplete);
public sealed record SupportReportFacts(string Metric, int Count, DateTimeOffset ObservedAt, string ScopeRevision, string Evidence);

public interface ISupportReportingScope
{
    Task<SupportReportTicketScope?> ResolveAsync(AuthenticatedActor actor, SupportReportRequest request,
        DateTimeOffset observedAt, CancellationToken ct);
}

public interface ISupportReportingReader
{
    Task<SupportReportFacts?> ReadAsync(AuthenticatedActor actor, SupportReportRequest request, CancellationToken ct);
    Task<bool> IsCurrentAsync(AuthenticatedActor actor, SupportReportRequest request, SupportReportFacts facts, CancellationToken ct);
}
