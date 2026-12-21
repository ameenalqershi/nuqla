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
        // A header the contract requires is checked before the body or the resource, so a request without it is
        // refused for that reason alone, the same way on every operation.
        var headers = RequiredHeaders(operation);
        if (headers.Length != 0)
            builder.AddEndpointFilter(async (context, next) =>
            {
                RequestContracts.RequireHeaders(context.HttpContext, headers);
                return await next(context);
            });
        if (roles.Contains("anonymous")) return builder.AllowAnonymous();
        var permission = operation.TryGetProperty("x-control-permission", out var p) ? p.GetString() : null;
        return builder.RequireAuthorization(policy => policy.RequireAuthenticatedUser().RequireRole(roles)
            .RequireAssertion(context => !context.User.IsInRole("control") ||
                (permission != null && context.User.HasClaim("permission", permission))));
    }
    private static string[] RequiredHeaders(JsonElement operation)
    {
        if (!operation.TryGetProperty("parameters", out var parameters)) return [];
        var shared = Contract.RootElement.GetProperty("components").TryGetProperty("parameters", out var c) ? c : default;
        return parameters.EnumerateArray()
            .Select(p => p.TryGetProperty("$ref", out var r) ? shared.GetProperty(r.GetString()!.Split('/')[^1]) : p)
            .Where(p => p.GetProperty("in").GetString() == "header" && p.TryGetProperty("required", out var q) && q.GetBoolean())
            .Select(p => p.GetProperty("name").GetString()!).ToArray();
    }

    public static string[] AllControlPermissions() => Contract.RootElement.GetProperty("paths").EnumerateObject()
        .SelectMany(p => p.Value.EnumerateObject()).Select(m => m.Value)
        .Where(o => o.TryGetProperty("x-control-permission", out _))
        .Select(o => o.GetProperty("x-control-permission").GetString()!).Distinct().ToArray();
}
