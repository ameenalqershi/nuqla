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
        var value = context.Request.Headers.IfMatch.ToString().Trim('"');
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 1)
            throw new AppFault(400, "validation_failed", "يلزم إرسال إصدار البيانات في If-Match");
        return version;
    }
    public static IResult Versioned(this HttpContext context, Profile profile)
    { context.Response.Headers.ETag = "\"" + profile.Version + "\""; return Results.Ok(profile); }
}
