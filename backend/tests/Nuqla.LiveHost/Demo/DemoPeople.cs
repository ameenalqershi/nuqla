namespace Demo;

internal sealed record DemoLogin(string Name, string Phone, string City, string State);
internal sealed record DemoStaffLogin(string Name, string Role, string City, string Email, string Password, string TotpSecret);
/// <summary>Who can sign in to the demo. These accounts exist only in the demo database.</summary>
internal sealed record DemoPeople(IReadOnlyList<DemoStaffLogin> Staff, IReadOnlyList<DemoLogin> Captains, IReadOnlyList<DemoLogin> Riders);
