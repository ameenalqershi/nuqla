namespace Nuqla.Domain.Trips;

/// <summary>How a completed trip's fare was set: by the sealed GPS meter, or
/// at the fare quoted and booked when no trustworthy meter reading exists.</summary>
public enum TripFareBasis { Metered, Estimated }

/// <summary>What the server allows a trip to complete with. Metered carries the
/// sealed meter evidence. Estimated bills exactly the booked quote and records
/// only what the meter did measure (a lower bound), never a client value.</summary>
public sealed record TripCompletionEvidence
{
    private TripCompletionEvidence(TripFareBasis basis,MeteredCompletionEvidence? metered,Guid? policyId,long measuredMeters)
    {
        Basis=basis;Metered=metered;PolicyId=policyId;MeasuredMeters=measuredMeters;
    }
    public TripFareBasis Basis { get; }
    public MeteredCompletionEvidence? Metered { get; }
    /// <summary>The metering policy of the meter that was abandoned, when there was one.</summary>
    public Guid? PolicyId { get; }
    /// <summary>Distance the meter measured before it stopped being trusted.</summary>
    public long MeasuredMeters { get; }

    public static TripCompletionEvidence FromMeter(MeteredCompletionEvidence evidence)=>
        new(TripFareBasis.Metered,evidence??throw new ArgumentNullException(nameof(evidence)),evidence.PolicyId,evidence.DistanceMeters);

    public static TripCompletionEvidence AtEstimate(Guid? policyId,long measuredMeters)
    {
        if(policyId==Guid.Empty||measuredMeters<0)throw new ArgumentException("Estimated completion evidence invalid.");
        return new(TripFareBasis.Estimated,null,policyId,measuredMeters);
    }
}
