using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public sealed class TripTrackingService(ITripTrackingAuthority authority, ITrackingRepository tracking,
    IRoadGeometryProvider routes, LocationAcceptancePolicy policy, TimeProvider clock)
{
    public async Task<LocationUpdate> GetLocationAsync(AuthenticatedActor actor, Guid tripId, CancellationToken ct)
    {
        const string operation = "getTripLocation";
        var scope = await RequireAsync(actor, tripId, operation, ct);
        var observation = await FreshAsync(scope, ct);
        await RecheckAsync(actor, scope, operation, ct);
        if (await FreshAsync(scope, ct) != observation) throw Conflict();
        return new(new(observation.Point.Latitude, observation.Point.Longitude), observation.RecordedAt,
            observation.AccuracyMeters, observation.Sequence, observation.HeadingDegrees, observation.SpeedMetersPerSecond);
    }

    // This returns the remaining road geometry, not the historical traveled path.
    // TRP-01 supplies the authoritative target for the current trip phase.
    public async Task<TripRoute> GetRouteAsync(AuthenticatedActor actor, Guid tripId, CancellationToken ct)
    {
        const string operation = "getTripRoute";
        var scope = await RequireAsync(actor, tripId, operation, ct);
        var observation = await FreshAsync(scope, ct);
        var started = clock.GetUtcNow();
        var geometry = await routes.ComputeGeometryAsync(observation.Point, scope.RemainingTarget, ct);
        RequireGeometry(geometry, started);
        var latest = await FreshAsync(scope, ct);
        if (latest != observation) throw Conflict();
        await RecheckAsync(actor, scope, operation, ct);
        if (await FreshAsync(scope, ct) != observation) throw Conflict();
        RequireGeometry(geometry, started);
        return new(scope.TripId, geometry, geometry.DistanceMeters, geometry.DurationSeconds, scope.Version);
    }

    private void RequireGeometry(RouteGeometry geometry, DateTimeOffset started)
    {
        var now = clock.GetUtcNow();
        if (geometry is null || geometry.Points is null || geometry.Points.Count is < 2 or > 10000 ||
            geometry.DistanceMeters <= 0 || geometry.DurationSeconds <= 0 ||
            geometry.CalculatedAt < started || geometry.CalculatedAt > now ||
            now - geometry.CalculatedAt > policy.MaximumAge ||
            geometry.Points.Any(p => p is null || !double.IsFinite(p.Latitude) ||
                !double.IsFinite(p.Longitude) || p.Latitude is < -90 or > 90 ||
                p.Longitude is < -180 or > 180) ||
            geometry.Points.All(p => p == geometry.Points[0]))
            throw new AppFault(503, "maps_unavailable", "خدمة تحديد المسار غير متاحة");
    }

    private async Task<TripTrackingScope> RequireAsync(AuthenticatedActor actor, Guid tripId,
        string operation, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || tripId == Guid.Empty)
            throw AppFault.Forbidden();
        if (actor.Role is not ("rider" or "captain" or "control")) throw AppFault.Forbidden();
        if (actor.Role == "control" && !actor.Permissions.Contains("map-01." + operation, StringComparer.Ordinal))
            throw AppFault.Forbidden();
        var scope = await authority.ResolveAsync(actor, tripId, operation, ct);
        if (scope is null || scope.TripId != tripId || !scope.TrackingAllowed ||
            scope.CaptainId == Guid.Empty || scope.RiderId == Guid.Empty || scope.Version < 1 ||
            scope.AssignedAt > clock.GetUtcNow() ||
            (actor.Role == "rider" && actor.Id != scope.RiderId) ||
            (actor.Role == "captain" && actor.Id != scope.CaptainId))
            throw AppFault.Missing();
        return scope;
    }

    private async Task<LocationObservation> FreshAsync(TripTrackingScope scope, CancellationToken ct)
    {
        var observation = await tracking.GetLatestAsync(scope.CaptainId, ct);
        var now = clock.GetUtcNow();
        if (observation is null || observation.RecordedAt < scope.AssignedAt ||
            observation.RecordedAt > now || policy.Evaluate(observation, now) != LocationDecision.Accepted)
            throw Conflict();
        return observation;
    }

    private async Task RecheckAsync(AuthenticatedActor actor, TripTrackingScope previous, string operation, CancellationToken ct)
    {
        var current = await RequireAsync(actor, previous.TripId, operation, ct);
        if (current != previous) throw Conflict();
    }

    private static AppFault Conflict() => new(409, "state_conflict", "بيانات تتبع الرحلة غير متاحة أو تغيرت");
}
