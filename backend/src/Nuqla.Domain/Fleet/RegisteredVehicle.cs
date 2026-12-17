namespace Nuqla.Domain.Fleet;

/// <summary>Versioned registration. A material edit always revokes prior vehicle approval.
/// Captain approval and document verification remain separate server authorities.</summary>
public sealed class RegisteredVehicle
{
    private RegisteredVehicle() { }
    public RegisteredVehicle(Guid id, Guid captainId, FleetCategory category,
        string make, string model, string plate, string color, int seats, int manufactureYear)
    {
        if (id == Guid.Empty || captainId == Guid.Empty) throw new ArgumentException("Vehicle and captain identities required.");
        Id = id; CaptainId = captainId;
        Set(category, make, model, plate, color, seats, manufactureYear);
    }

    /// <summary>The self-service endpoint starts from an absent-resource version of
    /// one. Persist the next version so another concurrent initial PUT cannot
    /// silently become an edit of the new registration.</summary>
    public static RegisteredVehicle RegisterFromEmpty(Guid id, Guid captainId, FleetCategory category,
        string make, string model, string plate, string color, int seats, int manufactureYear) =>
        new(id, captainId, category, make, model, plate, color, seats, manufactureYear)
        { Version = 2, DetailsVersion = 2 };

    public Guid Id { get; private set; }
    public Guid CaptainId { get; private set; }
    public Guid CategoryId { get; private set; }
    public string Make { get; private set; } = "";
    public string Model { get; private set; } = "";
    public string Plate { get; private set; } = "";
    public string Color { get; private set; } = "";
    public int Seats { get; private set; }
    public int ManufactureYear { get; private set; }
    public VehicleApproval Approval { get; private set; } = VehicleApproval.Pending;
    public long Version { get; private set; } = 1;
    public long DetailsVersion { get; private set; } = 1;
    public long? ApprovedCategoryVersion { get; private set; }

    public void Update(long expectedVersion, FleetCategory category, string make, string model,
        string plate, string color, int seats, int manufactureYear)
    {
        RequireVersion(expectedVersion);
        if (Approval == VehicleApproval.Disabled) throw new InvalidOperationException("Disabled vehicle cannot be edited by its owner.");
        var next = checked(Version + 1);
        Set(category, make, model, plate, color, seats, manufactureYear);
        Approval = VehicleApproval.Pending;
        ApprovedCategoryVersion = null;
        DetailsVersion = next;
        Version = next;
    }

    public const string ErasedPlate = "محذوف";
    /// <summary>Forgets whose car this was after the captain's account is deleted.</summary>
    public void Erase()
    {
        Plate = ErasedPlate; Approval = VehicleApproval.Disabled; ApprovedCategoryVersion = null; Version = checked(Version + 1);
    }

    public void Review(long expectedVersion, bool approve, FleetCategory category, bool documentsVerified)
    {
        RequireVersion(expectedVersion);
        if (Approval != VehicleApproval.Pending) throw new InvalidOperationException("Only pending vehicles can be reviewed.");
        if (approve && (category.Id != CategoryId || !category.Allows(Seats) || !documentsVerified))
            throw new InvalidOperationException("Category and current verified documents required.");
        var next = checked(Version + 1);
        Approval = approve ? VehicleApproval.Approved : VehicleApproval.Rejected;
        ApprovedCategoryVersion = approve ? category.Version : null;
        Version = next;
    }

    /// <summary>Fail closed if category is disabled, changed, or vehicle documents are not current.</summary>
    public FleetVehicle Eligibility(FleetCategory? category, bool documentsVerified) =>
        new(Id, CaptainId, CategoryId, Seats,
            category is not null && category.Id == CategoryId && category.Allows(Seats) && documentsVerified &&
            (Approval != VehicleApproval.Approved || ApprovedCategoryVersion == category.Version)
                ? Approval : VehicleApproval.Disabled);

    private void RequireVersion(long expectedVersion)
    {
        if (expectedVersion != Version) throw new InvalidOperationException("Stale vehicle version.");
    }

    private void Set(FleetCategory category, string make, string model, string plate, string color, int seats, int manufactureYear)
    {
        if (!category.Allows(seats)) throw new ArgumentException("Enabled category and sufficient capacity required.", nameof(category));
        if (manufactureYear is < 1900 or > 2100) throw new ArgumentOutOfRangeException(nameof(manufactureYear));
        var validMake = FleetText.Required(make, nameof(make), 100);
        var validModel = FleetText.Required(model, nameof(model), 100);
        var validPlate = FleetText.Required(plate, nameof(plate), 64);
        var validColor = FleetText.Required(color, nameof(color), 64);
        CategoryId = category.Id; Make = validMake; Model = validModel; Plate = validPlate;
        Color = validColor; Seats = seats; ManufactureYear = manufactureYear;
    }
}
