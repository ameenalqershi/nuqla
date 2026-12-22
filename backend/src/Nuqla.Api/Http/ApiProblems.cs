using Nuqla.Contracts.V1;
namespace Nuqla.Api.Http;

public static class ApiProblems
{
    public static Task WriteAsync(HttpContext context, int status, string code, string message, int? retryAfterSeconds = null)
    {
        context.Response.StatusCode = status;
        if (retryAfterSeconds is { } wait) context.Response.Headers.RetryAfter = wait.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Json(new Problem("https://httpstatuses.com/" + status, message, status, code,
            context.TraceIdentifier, RetryAfterSeconds: retryAfterSeconds), statusCode: status, contentType: "application/problem+json").ExecuteAsync(context);
    }
}
