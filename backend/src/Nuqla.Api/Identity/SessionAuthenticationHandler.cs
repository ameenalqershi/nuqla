using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Nuqla.Application.Identity;
using Nuqla.Api.Http;
namespace Nuqla.Api.Identity;

public sealed class SessionAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, SessionService sessions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();
        var actor = await sessions.AuthenticateAsync(header[7..], Context.RequestAborted);
        if (actor is null) return AuthenticateResult.Fail("Invalid session");
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, actor.Id.ToString()), new(ClaimTypes.Role, actor.Role), new("sid", actor.SessionId.ToString()) };
        claims.AddRange(actor.Permissions.Select(p => new Claim("permission", p)));
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name));
    }
    protected override Task HandleChallengeAsync(AuthenticationProperties properties) => ApiProblems.WriteAsync(Context, 401, "authentication_required", "سجّل الدخول للمتابعة");
    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) => ApiProblems.WriteAsync(Context, 403, "forbidden", "ليست لديك صلاحية لهذا الإجراء");
}
