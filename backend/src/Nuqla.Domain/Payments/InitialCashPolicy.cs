namespace Nuqla.Domain.Payments;

/// <summary>Owner-approved operating-scope.md: direct cash collection only.
/// This UUID identifies the platform cash method across deployments; it is
/// not a provider identity or an account. Never recycle it for another method.</summary>
public static class InitialCashPolicy
{
    public static readonly Guid MethodId = Guid.Parse("8434293b-ae71-4edc-b9fa-1b9348ae078e");
}
