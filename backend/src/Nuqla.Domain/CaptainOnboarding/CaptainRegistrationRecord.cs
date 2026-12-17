namespace Nuqla.Domain.CaptainOnboarding;

/// <summary>What a captain declared when joining. The national number is kept only
/// encrypted, next to a keyed fingerprint that stops one person opening two accounts.</summary>
public sealed class CaptainRegistrationRecord
{
    private CaptainRegistrationRecord() { }
    public CaptainRegistrationRecord(Guid captainId, Guid cityId, DateTimeOffset now)
    {
        if (captainId == Guid.Empty) throw new ArgumentException("Captain required.", nameof(captainId));
        CaptainId = captainId; RegisteredAt = now;
        ChooseCity(cityId);
    }
    public Guid CaptainId { get; private set; }
    public Guid CityId { get; private set; }
    public DateTimeOffset RegisteredAt { get; private set; }
    public string? ProtectedNationalNumber { get; private set; }
    public string? NationalNumberFingerprint { get; private set; }
    public DateTimeOffset? IdentitySubmittedAt { get; private set; }

    public void ChooseCity(Guid cityId)
    {
        if (cityId == Guid.Empty) throw new ArgumentException("City required.", nameof(cityId));
        CityId = cityId;
    }

    public void DeclareIdentity(string protectedNumber, string fingerprint, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(protectedNumber) || fingerprint.Length != 64) throw new ArgumentException("Protected number required.");
        ProtectedNationalNumber = protectedNumber; NationalNumberFingerprint = fingerprint; IdentitySubmittedAt = now;
    }

    /// <summary>Forgets the person after the account is deleted.</summary>
    public void EraseIdentity() { ProtectedNationalNumber = null; NationalNumberFingerprint = null; IdentitySubmittedAt = null; }
}

/// <summary>Immutable audit entry of one vehicle decision.</summary>
public sealed class VehicleDecisionRecord
{
    private VehicleDecisionRecord() { }
    public VehicleDecisionRecord(Guid vehicleId, Guid captainId, Guid reviewerId, long vehicleVersion,
        long detailsVersion, long categoryVersion, bool approved, string? reason, DateTimeOffset now)
    {
        if (vehicleId == Guid.Empty || captainId == Guid.Empty || reviewerId == Guid.Empty || reviewerId == captainId ||
            approved != (reason is null)) throw new ArgumentException("Complete vehicle decision required.");
        Id = Guid.NewGuid(); VehicleId = vehicleId; CaptainId = captainId; ReviewerId = reviewerId;
        VehicleVersion = vehicleVersion; DetailsVersion = detailsVersion; CategoryVersion = categoryVersion;
        Approved = approved; Reason = reason; DecidedAt = now;
    }
    public Guid Id { get; private set; }
    public Guid VehicleId { get; private set; }
    public Guid CaptainId { get; private set; }
    public Guid ReviewerId { get; private set; }
    public long VehicleVersion { get; private set; }
    public long DetailsVersion { get; private set; }
    public long CategoryVersion { get; private set; }
    public bool Approved { get; private set; }
    public string? Reason { get; private set; }
    public DateTimeOffset DecidedAt { get; private set; }
}
