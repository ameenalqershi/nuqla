using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Nuqla.Application.Trips;

/// <summary>Explicit approval of conservative device-GPS segment metering.
/// No claim of hardware attestation or road-distance accuracy. No default
/// policy, peak decision or commercial adjustment. A gap longer than
/// MaximumGapSeconds at a plausible speed is bridged with the straight line;
/// an untrustworthy meter falls back to the booked estimate, never a client price.
/// StaffCompletionAfterSeconds: how old the captain's last accepted fix must be
/// before control staff may complete the trip at the estimate. It does not
/// change what is measured, so it is not part of the meter fingerprint.</summary>
public sealed record MeteredTripPolicy(Guid Id,long Version,int MaximumGapSeconds,double MaximumAccuracyMeters,
    double MaximumSpeedMetersPerSecond,int MaximumDurationSeconds,int MaximumSamples,
    double EndpointRadiusMeters,bool PeakApplies,int StaffCompletionAfterSeconds=300)
{
    public void Validate()
    {
        if(Id==Guid.Empty||Version<1||MaximumGapSeconds is <1 or >120||
            !double.IsFinite(MaximumAccuracyMeters)||MaximumAccuracyMeters<=0||MaximumAccuracyMeters>100||
            !double.IsFinite(MaximumSpeedMetersPerSecond)||MaximumSpeedMetersPerSecond<=0||MaximumSpeedMetersPerSecond>80||
            MaximumDurationSeconds is <60 or >43200||MaximumSamples is <2 or >20000||
            !double.IsFinite(EndpointRadiusMeters)||EndpointRadiusMeters<=0||EndpointRadiusMeters>1000||
            StaffCompletionAfterSeconds is <60 or >86400||StaffCompletionAfterSeconds<MaximumGapSeconds)
            throw new ArgumentException("Explicit bounded metering policy required.");
    }
    public string Fingerprint()
    {
        Validate();
        var text=FormattableString.Invariant($"nuqla-gps-lower-bound-v1:{Id:N}:{Version}:{MaximumGapSeconds}:{MaximumAccuracyMeters:R}:{MaximumSpeedMetersPerSecond:R}:{MaximumDurationSeconds}:{MaximumSamples}:{EndpointRadiusMeters:R}:{PeakApplies}");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
