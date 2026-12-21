using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
namespace Nuqla.Api.Http;

public static class RequestContracts
{
    private static readonly WireValidator Validator = WireValidator.FromEmbeddedContract();
    public static T Decode<T>(JsonElement body) => Validator.Decode<T>(body.GetRawText());
    public static Guid ActorId(this HttpContext context) => Guid.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public static long Version(this HttpContext context)
    {
        // One value: the version alone, or as one strong entity tag ("7"). Anything else is refused,
        // so a damaged header can never be read as some version.
        var values = context.Request.Headers.IfMatch;
        var value = values.Count == 1 ? values[0]!.Trim(' ', '\t') : "";
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"') value = value[1..^1];
        if (value.Length is 0 or > 19 || !value.All(char.IsAsciiDigit) ||
            !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 1)
            throw new AppFault(400, "validation_failed", "يلزم إرسال إصدار البيانات في If-Match");
        return version;
    }
    public const string KeyMessage = "يلزم مفتاح طلب صالح لمنع تكرار العملية";

    /// <summary>The headers an operation's contract requires: If-Match as <see cref="Version"/> reads it, and one
    /// Idempotency-Key of 16 to 128 visible ASCII characters, as the idempotent command stores it.</summary>
    public static void RequireHeaders(HttpContext context, IReadOnlyCollection<string> headers)
    {
        if (headers.Contains("If-Match")) context.Version();
        if (headers.Contains("Idempotency-Key"))
        {
            var values = context.Request.Headers["Idempotency-Key"];
            if (values.Count != 1 || values[0] is not { } key || key.Length is < 16 or > 128 || key.Any(c => c is < '!' or > '~'))
                throw new AppFault(400, "validation_failed", KeyMessage);
        }
    }

    public static IResult Versioned(this HttpContext context, Profile profile)
    { context.Response.Headers.ETag = "\"" + profile.Version + "\""; return Results.Ok(profile); }
}
