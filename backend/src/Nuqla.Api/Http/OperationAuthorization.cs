using System.Text.Json;
using Nuqla.Contracts.V1;
namespace Nuqla.Api.Http;

public static class OperationAuthorization
{
    private static readonly JsonDocument Contract = JsonDocument.Parse(typeof(Nuqla.Contracts.V1.Health).Assembly.GetManifestResourceStream("Nuqla.OpenApi.V1")!);
    public static RouteHandlerBuilder ForOperation(this RouteHandlerBuilder builder, string id)
    {
        var operation = Contract.RootElement.GetProperty("paths").EnumerateObject().SelectMany(p => p.Value.EnumerateObject())
            .Select(m => m.Value).Single(o => o.GetProperty("operationId").GetString() == id);
        var roles = operation.GetProperty("x-roles").EnumerateArray().Select(r => r.GetString()!).ToArray();
        if (roles.Contains("anonymous")) return builder.AllowAnonymous();
        var permission = operation.TryGetProperty("x-control-permission", out var p) ? p.GetString() : null;
        return builder.RequireAuthorization(policy => policy.RequireAuthenticatedUser().RequireRole(roles)
            .RequireAssertion(context => !context.User.IsInRole("control") ||
                (permission != null && context.User.HasClaim("permission", permission))));
    }
    public static string[] AllControlPermissions() => Contract.RootElement.GetProperty("paths").EnumerateObject()
        .SelectMany(p => p.Value.EnumerateObject()).Select(m => m.Value)
        .Where(o => o.TryGetProperty("x-control-permission", out _))
        .Select(o => o.GetProperty("x-control-permission").GetString()!).Distinct().ToArray();
}
