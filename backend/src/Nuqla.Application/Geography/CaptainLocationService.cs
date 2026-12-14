using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public sealed class CaptainLocationService(ICaptainLocationAuthority authority,
    ITrackingRepository tracking, LocationAcceptancePolicy policy, TimeProvider clock)
{
    public async Task<CaptainLocationPage> ListAsync(AuthenticatedActor actor,
        string? cursor, int limit, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty ||
            actor.Role != "control" ||
            !actor.Permissions.Contains("map-01.listCaptainLocations", StringComparer.Ordinal))
            throw AppFault.Forbidden();
        if (limit is < 1 or > 100) throw AppFault.Invalid("حد الصفحة غير صحيح");

        // The cursor is only a navigation hint, never a permission or identity grant.
        Guid? after = null;
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var id) || id == Guid.Empty)
                throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            after = id;
        }

        var page = await authority.ListAsync(actor, after, limit + 1, ct);
        if (page.Count > limit + 1) throw Conflict();
        var candidatesWithLocation = new List<(CaptainLocationScope Scope, LocationObservation Observation)>();
        var previous = after;
        var now = clock.GetUtcNow();
        foreach (var candidate in page)
        {
            // Reject a broken/unscoped authority page, rather than quietly exposing
            // arbitrary IDs or allowing an endless/repeated cursor.
            if (candidate.CaptainId == Guid.Empty ||
                (previous is { } last && candidate.CaptainId.CompareTo(last) <= 0) ||
                candidate.DutyVersion < 1 || candidate.ScopeVersion < 1 ||
                candidate.TrackingSince > now ||
                candidate.Availability is not ("online" or "break" or "busy"))
                throw Conflict();
            previous = candidate.CaptainId;
        }

        foreach (var candidate in page.Take(limit))
        {
            var observation = await tracking.GetLatestAsync(candidate.CaptainId, ct);
            if (!Fresh(observation, candidate)) continue;

            // Even an initially scoped ID must not leak coordinates if the
            // point/duty/scope changed while reading the latest observation.
            var current = await authority.ResolveAsync(actor, candidate.CaptainId, observation!.Point, ct);
            if (current != candidate) throw Conflict();
            if (!Fresh(observation, candidate)) continue;
            candidatesWithLocation.Add((candidate, observation));
        }

        // Earlier rows can expire or lose scope during later authority calls.
        // Recheck all retained rows, then apply freshness at one final instant.
        // This is not a transactionally consistent multi-row snapshot.
        var confirmed = new List<(CaptainLocationScope Scope, LocationObservation Observation)>();
        foreach (var (candidate, observation) in candidatesWithLocation)
        {
            if (await authority.ResolveAsync(actor, candidate.CaptainId, observation.Point, ct) != candidate)
                throw Conflict();
            var latest = await tracking.GetLatestAsync(candidate.CaptainId, ct);
            if (latest != observation) throw Conflict();
            confirmed.Add((candidate, observation));
        }

        var items = new List<CaptainLocation>();
        var disclosedAt = clock.GetUtcNow();
        foreach (var (candidate, observation) in confirmed)
        {
            if (!Fresh(observation, candidate, disclosedAt)) continue;
            items.Add(new(candidate.CaptainId,
                new LocationUpdate(new(observation.Point.Latitude, observation.Point.Longitude),
                    observation.RecordedAt, observation.AccuracyMeters, observation.Sequence,
                    observation.HeadingDegrees, observation.SpeedMetersPerSecond),
                candidate.Availability));
        }

        // Advance by scanned authorized IDs, not emitted GPS rows, so missing
        // or stale observations do not strand the caller on an empty page.
        return new(items, page.Count > limit ? page[limit - 1].CaptainId.ToString("N") : null);
    }

    private bool Fresh(LocationObservation? observation, CaptainLocationScope scope, DateTimeOffset? at = null)
    {
        var now = at ?? clock.GetUtcNow();
        return observation is not null && observation.RecordedAt >= scope.TrackingSince &&
            observation.RecordedAt <= now &&
            policy.Evaluate(observation, now) == LocationDecision.Accepted;
    }

    private static AppFault Conflict() => new(409, "state_conflict", "تغير نطاق مواقع الكباتن؛ أعد المحاولة");
}
