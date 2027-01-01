using System.Security.Cryptography;
using System.Text;
using Nuqla.Domain.Geography;

namespace Nuqla.Domain.Trips;

/// <summary>Durable bounded aggregate, not a historical location trail.
/// Sequence and timestamp bind each segment to the previous accepted latest
/// location. A gap longer than the policy is bridged with the straight line
/// between the two fixes when that line is still physically plausible, and
/// counted; any other missing/invalid coverage permanently invalidates the meter.
/// No coordinates or device secrets are copied into this record: while the meter
/// runs it keeps a digest of the last accepted fix, which goes when it closes.</summary>
public sealed class TripMeter
{
    private TripMeter() { }
    public Guid TripId {get;private set;}
    public Guid EvidenceId {get;private set;}
    public Guid CaptainId {get;private set;}
    public Guid VehicleId {get;private set;}
    public long TripVersion {get;private set;}
    public Guid PolicyId {get;private set;}
    public long PolicyVersion {get;private set;}
    public string PolicyHash {get;private set;}="";
    public DateTimeOffset StartedAt {get;private set;}
    public DateTimeOffset LastRecordedAt {get;private set;}
    public long LastSequence {get;private set;}
    public long DistanceMillimeters {get;private set;}
    public int Samples {get;private set;}
    public bool Invalidated {get;private set;}
    /// <summary>How many gaps over the policy's maximum were billed as a straight line.</summary>
    public int BridgedGaps {get;private set;}
    /// <summary>When the last bridged gap closed (the fix that ended it).</summary>
    public DateTimeOffset? LastGapBridgedAt {get;private set;}
    public DateTimeOffset? SealedAt {get;private set;}
    /// <summary>Proves that the next segment starts at the very fix the last one ended at. Null once the
    /// meter is sealed or invalidated, and for a trip already running when this was introduced.</summary>
    public string? LastFixDigest {get;private set;}

    /// <summary>The widest limits any metering policy may use.</summary>
    public static bool ValidLimits(int gapSeconds,double accuracy,double speed,int durationSeconds,int samples)=>
        gapSeconds is >=1 and <=120&&accuracy is >0 and <=100&&speed is >0 and <=80&&
        durationSeconds is >=60 and <=43200&&samples is >=2 and <=20000;

    public TripMeter(TripLifecycle trip,Guid vehicle,Guid policy,long policyVersion,string policyHash,
        LocationObservation anchor)
    {
        if(trip.Status!=TripLifecycleStatus.InProgress||trip.StartedAt is not {} started||
            trip.CaptainId is not {} captain||vehicle==Guid.Empty||policy==Guid.Empty||policyVersion<1||
            policyHash.Length!=64||policyHash.Any(c=>c is not (>= '0' and <= '9') and not (>= 'a' and <= 'f'))||
            anchor.RecordedAt>started)
            throw new ArgumentException("Verified started trip and anchor required.");
        TripId=trip.Id;EvidenceId=Guid.NewGuid();CaptainId=captain;VehicleId=vehicle;TripVersion=trip.Version;
        PolicyId=policy;PolicyVersion=policyVersion;PolicyHash=policyHash;StartedAt=started;
        LastRecordedAt=anchor.RecordedAt;LastSequence=anchor.Sequence;Samples=1;
        LastFixDigest=Digest(anchor);
    }

    public void Invalidate()
    {
        if(SealedAt is not null)throw new InvalidOperationException("Meter already sealed.");
        Invalidated=true;LastFixDigest=null;
    }

    public void Observe(LocationObservation? previous,LocationObservation current,int maximumGapSeconds,
        double maximumAccuracy,double maximumSpeed,int maximumDurationSeconds,int maximumSamples)
    {
        if(SealedAt is not null)throw new InvalidOperationException("Meter already sealed.");
        if(!ValidLimits(maximumGapSeconds,maximumAccuracy,maximumSpeed,maximumDurationSeconds,maximumSamples))
            throw new ArgumentException("Bounded metering limits required.");
        if(Invalidated)return;
        // The tracking policy accepts a second fix of the same instant when its sequence is later. It adds no
        // time and no distance, so it only becomes the fix that the next segment starts at.
        var sameInstant=previous is not null&&current.RecordedAt==previous.RecordedAt;
        if(previous is null||!IsLast(previous)||previous.Sequence!=LastSequence||previous.RecordedAt!=LastRecordedAt||
            current.Sequence<=LastSequence||!sameInstant&&current.RecordedAt<StartedAt||Samples>=maximumSamples||
            previous.AccuracyMeters>maximumAccuracy||current.AccuracyMeters>maximumAccuracy||
            current.RecordedAt-StartedAt>TimeSpan.FromSeconds(maximumDurationSeconds))
        {Invalidate();return;}
        var elapsed=(current.RecordedAt-previous.RecordedAt).TotalSeconds;
        var distance=previous.Point.DistanceMetersTo(current.Point);
        // Bound physically implausible jumps even after accounting for the
        // uncertainty of both accepted readings. Conservative lower bound
        // avoids adding GPS jitter to the billed distance.
        var lower=Math.Max(0,distance-previous.AccuracyMeters-current.AccuracyMeters);
        if(elapsed<0||!double.IsFinite(lower)||lower>0&&(sameInstant||lower/elapsed>maximumSpeed))
        {Invalidate();return;}
        // A longer gap at a plausible speed is bridged: the same conservative
        // straight line is billed, never a guessed road distance.
        var bridged=elapsed>maximumGapSeconds;
        try
        {
            // A segment beginning before the verified start is not billed.
            DistanceMillimeters=checked(DistanceMillimeters+(previous.RecordedAt<StartedAt?0:(long)Math.Floor(lower*1000)));
            Samples=checked(Samples+1);
            if(bridged)BridgedGaps=checked(BridgedGaps+1);
        }
        catch(OverflowException){Invalidate();return;}
        LastRecordedAt=current.RecordedAt;LastSequence=current.Sequence;LastFixDigest=Digest(current);
        if(bridged)LastGapBridgedAt=current.RecordedAt;
    }
    public MeteredCompletionEvidence Seal(TripLifecycle trip,LocationObservation latest,bool peak,DateTimeOffset now)
    {
        if(Invalidated||SealedAt is not null||trip.Id!=TripId||trip.Version!=TripVersion||
            trip.CaptainId!=CaptainId||trip.StartedAt!=StartedAt||trip.Status!=TripLifecycleStatus.InProgress||
            latest.Sequence!=LastSequence||latest.RecordedAt!=LastRecordedAt||!IsLast(latest)||LastRecordedAt>now||
            Samples<2||DistanceMillimeters<1000)
            throw new InvalidOperationException("Continuous metering evidence required.");
        var seconds=(long)Math.Floor((LastRecordedAt-StartedAt).TotalSeconds);
        if(seconds<1||seconds>int.MaxValue)throw new InvalidOperationException("Measured duration invalid.");
        SealedAt=now;LastFixDigest=null;
        return new(TripId,TripVersion,EvidenceId,PolicyId,DistanceMillimeters/1000,(int)seconds,peak,LastRecordedAt);
    }
    // Sequence and time are compared on their own; the digest covers what the distance is computed from.
    private bool IsLast(LocationObservation fix)=>LastFixDigest is null||LastFixDigest==Digest(fix);
    private string Digest(LocationObservation fix)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
        FormattableString.Invariant($"{EvidenceId:N}:{fix.Sequence}:{fix.Point.Latitude:R}:{fix.Point.Longitude:R}:{fix.AccuracyMeters:R}"))));
}
