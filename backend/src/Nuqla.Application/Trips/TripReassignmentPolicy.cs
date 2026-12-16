namespace Nuqla.Application.Trips;

public sealed record TripReassignmentPolicy(Guid Id,long Version,int MaximumReleases,IReadOnlyList<string> Reasons)
{
    public void Validate()
    {
        if(Id==Guid.Empty||Version<1||MaximumReleases is <1 or >5||Reasons.Count is <1 or >32||
            Reasons.Distinct(StringComparer.Ordinal).Count()!=Reasons.Count||
            Reasons.Any(r=>string.IsNullOrWhiteSpace(r)||r.Length>128||r.Trim()!=r||r.Any(char.IsControl)))
            throw new ArgumentException("Explicit bounded reassignment policy required.");
    }
}
