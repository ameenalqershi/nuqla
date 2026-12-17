namespace Nuqla.Infrastructure.Monitoring;

/// <summary>What this server saw of the services it depends on, from its real calls.
/// Kept in memory: it starts empty with the server and holds no request contents.</summary>
public sealed class ServiceHealth(TimeProvider clock)
{
    public sealed record Incident(string Service, DateTimeOffset At, bool Over);
    private sealed record State(DateTimeOffset? Success, DateTimeOffset? Failure, int FailuresInARow);
    private readonly Lock _gate = new();
    private readonly Dictionary<string, State> _states = [];

    public DateTimeOffset StartedAt { get; } = clock.GetUtcNow();

    public void Record(string service, bool succeeded)
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            var old = _states.GetValueOrDefault(service) ?? new(null, null, 0);
            _states[service] = succeeded ? old with { Success = now, FailuresInARow = 0 }
                : old with { Failure = now, FailuresInARow = old.FailuresInARow + 1 };
        }
    }

    /// <summary>A service nobody has called yet counts as healthy.</summary>
    public string Status(string service)
    {
        lock (_gate)
            return (_states.GetValueOrDefault(service)?.FailuresInARow ?? 0) switch { 0 => "healthy", < 3 => "degraded", _ => "unavailable" };
    }

    public DateTimeOffset LastSuccess(string service)
    {
        lock (_gate) return _states.GetValueOrDefault(service)?.Success ?? StartedAt;
    }

    public Incident? LastIncident()
    {
        lock (_gate)
            return _states.Where(s => s.Value.Failure is not null).OrderByDescending(s => s.Value.Failure)
                .Select(s => new Incident(s.Key, s.Value.Failure!.Value, s.Value.FailuresInARow == 0)).FirstOrDefault();
    }
}

/// <summary>Notes whether each call to an outside provider was answered. Reads the
/// host and the status only.</summary>
public sealed class ProviderCallObserver(ServiceHealth health) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (Service(request.RequestUri?.Host) is not { } service) return await base.SendAsync(request, ct);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            var response = await base.SendAsync(request, ct);
            // A refused key or an exhausted quota stops the service as surely as a crash does.
            health.Record(service, (int)response.StatusCode is < 500 and not (401 or 402 or 403 or 429));
            return response;
        }
        catch (HttpRequestException) { health.Record(service, false); throw; }
        // The caller giving up, as when a tick ends, says nothing about the provider; its own time limit does.
        catch (OperationCanceledException) { if (System.Diagnostics.Stopwatch.GetElapsedTime(started) >= Slow) health.Record(service, false); throw; }
    }

    private static readonly TimeSpan Slow = TimeSpan.FromSeconds(7);

    private static string? Service(string? host) => host switch
    {
        "routes.googleapis.com" or "places.googleapis.com" or "maps.googleapis.com" => "maps",
        "fcm.googleapis.com" or "oauth2.googleapis.com" => "push",
        "api.twilio.com" => "sms",
        _ => null,
    };
}
