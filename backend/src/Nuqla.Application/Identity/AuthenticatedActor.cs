namespace Nuqla.Application.Identity;

public sealed record AuthenticatedActor(Guid Id, Guid SessionId, string Role, IReadOnlyList<string> Permissions);
