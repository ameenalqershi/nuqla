using Nuqla.Contracts.V1;
namespace Nuqla.Api.Http;

public static class ApiProblems
{
    public static Task WriteAsync(HttpContext context, int status, string code, string message)
    {
        context.Response.StatusCode = status;
        return Results.Json(new Problem("https://httpstatuses.com/" + status, message, status, code,
            context.TraceIdentifier), statusCode: status, contentType: "application/problem+json").ExecuteAsync(context);
    }
}
