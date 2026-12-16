namespace Nuqla.Infrastructure.Fleet;

/// <summary>Persistent observed composite revision. A duty version is not
/// a captain version. Account, review, category, vehicle, eligibility and
/// duty changes invalidate the exact last observed API projection.</summary>
public sealed class CaptainProjectionStamp
{
    private CaptainProjectionStamp() { }
    public Guid CaptainId {get;private set;}
    public long Version {get;private set;}
    public string Fingerprint {get;private set;}="";

    public CaptainProjectionStamp(Guid captain,string fingerprint)
    {
        if(captain==Guid.Empty||!Valid(fingerprint))throw new ArgumentException("Captain projection identity required.");
        CaptainId=captain;Fingerprint=fingerprint;Version=1;
    }

    public void Observe(string fingerprint)
    {
        if(!Valid(fingerprint))throw new ArgumentException("Projection digest required.");
        if(Fingerprint==fingerprint)return;
        Version=checked(Version+1);Fingerprint=fingerprint;
    }
    private static bool Valid(string fingerprint)=>fingerprint is {Length:64}&&
        fingerprint.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
