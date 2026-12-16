using Nuqla.Domain.Fleet;

namespace Nuqla.Infrastructure.Fleet;

/// <summary>Immutable server-observed duty state/heartbeat. The migration
/// captures a baseline for existing rows, not invented past shift history.
/// PostgreSQL captures writes in the same transaction as fleet changes.</summary>
public sealed class DutyObservation
{
    private DutyObservation() { }
    public Guid CaptainId { get; private set; }
    public long Version { get; private set; }
    public DutyState State { get; private set; }
    public DateTimeOffset ObservedAt { get; private set; }
    public DateTimeOffset? LastHeartbeat { get; private set; }
    public bool Baseline { get; private set; }
}
