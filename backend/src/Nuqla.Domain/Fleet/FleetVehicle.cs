namespace Nuqla.Domain.Fleet;

public enum VehicleApproval { Pending, Approved, Rejected, Disabled }

/// <summary>Vehicle identity and eligibility, independent of HTTP and persistence.</summary>
public sealed record FleetVehicle
{
    public Guid Id { get; }
    public Guid CaptainId { get; }
    public Guid CategoryId { get; }
    public int Seats { get; }
    public VehicleApproval Approval { get; }

    public FleetVehicle(Guid id, Guid captainId, Guid categoryId, int seats, VehicleApproval approval)
    {
        if (id == Guid.Empty || captainId == Guid.Empty || categoryId == Guid.Empty)
            throw new ArgumentException("Vehicle, captain and category identities are required.");
        if (seats <= 0) throw new ArgumentOutOfRangeException(nameof(seats));
        if (!Enum.IsDefined(approval)) throw new ArgumentOutOfRangeException(nameof(approval));
        Id = id;
        CaptainId = captainId;
        CategoryId = categoryId;
        Seats = seats;
        Approval = approval;
    }

    public bool IsEligible(Guid captainId, Guid requestedCategory, int passengers) =>
        captainId != Guid.Empty && requestedCategory != Guid.Empty && passengers > 0 &&
        CaptainId == captainId && CategoryId == requestedCategory &&
        Approval == VehicleApproval.Approved && Seats >= passengers;
}
