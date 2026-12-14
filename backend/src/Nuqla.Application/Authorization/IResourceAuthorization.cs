using Nuqla.Application.Identity;

namespace Nuqla.Application.Authorization;

/// <summary>Trusted server code supplies the canonical permission and authoritative resource ID.
/// Must execute in the caller's transaction; no independent commit or implicit global grant.</summary>
public interface IResourceAuthorization
{
    Task<long> RequireAsync(AuthenticatedActor actor, string permission, string resourceKind,
        Guid resourceId, CancellationToken ct);
}
