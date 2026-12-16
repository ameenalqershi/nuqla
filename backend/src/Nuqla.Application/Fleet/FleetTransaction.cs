namespace Nuqla.Application.Fleet;

/// <summary>
/// Shared advisory transaction lock for catalog, eligibility, duty and assignment writes.
/// CAP-01 approval/document changes must participate in the same lock. Cross-module
/// callers must acquire this once before reading fleet state and hold it through commit.
/// Conservative initial serialization; refine granularity only with race qualification.
/// </summary>
public static class FleetTransaction
{
    public const string LockKey = "fleet:eligibility";
}
