using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
namespace Nuqla.Application.Identity;

public sealed class SessionService(IIdentityRepository repository, ISecretService secrets, IUnitOfWork work, TimeProvider clock)
{
    public Session Create(UserAccount account, Guid? family = null, StaffSecurity? staff = null)
    {
        // Riders and captains stay signed in; a staff session ends when it is not used.
        if (account.Role == "control") staff ??= StaffSecurity.Initial; else staff = null;
        var access = secrets.NewToken(); var refresh = secrets.NewToken();
        var session = new LoginSession(Guid.NewGuid(), account.Id, family ?? Guid.NewGuid(),
            secrets.TokenHash(access), secrets.TokenHash(refresh), clock.GetUtcNow(),
            staff?.AccessLifetime, staff?.SessionLifetime);
        repository.Add(session);
        return new Session(access, refresh, session.AccessExpiresAt, account.Id, account.Role, account.Permissions);
    }
    public async Task<AuthenticatedActor?> AuthenticateAsync(string token, CancellationToken ct)
    {
        if (token.Length is < 32 or > 256) return null;
        var session = await repository.SessionByAccessAsync(secrets.TokenHash(token), ct);
        var now = clock.GetUtcNow();
        // A session does not exist before it was created, so a clock that went back cannot use it.
        if (session is null || session.RevokedAt != null || now < session.CreatedAt || now >= session.AccessExpiresAt) return null;
        var account = await repository.AccountAsync(session.ActorId, ct);
        return account is { Status: "active" } ? new(account.Id, session.Id, account.Role, account.Permissions) : null;
    }
    public async Task<Session> RefreshAsync(string refreshToken, CancellationToken ct)
    {
        if (refreshToken.Length is < 32 or > 256) throw Invalid();
        var hash = secrets.TokenHash(refreshToken);
        var current = await repository.SessionByRefreshAsync(hash, ct);
        if (current is null) throw Invalid();
        await using var tx = await work.BeginAsync("session-family:" + current.FamilyId, ct);
        // Repository reloads under the family lock so simultaneous refreshes cannot both succeed.
        current = await repository.SessionByRefreshAsync(hash, ct) ?? throw Invalid();
        var now = clock.GetUtcNow();
        if (current.UsedAt != null)
        {
            foreach (var s in await repository.FamilyAsync(current.FamilyId, ct)) s.Revoke(now);
            await tx.CommitAsync(ct);
            throw Invalid();
        }
        var account = await repository.AccountAsync(current.ActorId, ct);
        if (current.RevokedAt != null || now < current.CreatedAt || now >= current.RefreshExpiresAt || account is not { Status: "active" }) throw Invalid();
        var staff = account.Role == "control" ? await repository.StaffSecurityAsync(ct) : null;
        // A shorter limit also ends the sessions that began before it.
        if (staff is not null && now >= current.CreatedAt + staff.SessionLifetime) throw Invalid();
        current.Rotate(now);
        var result = Create(account, current.FamilyId, staff);
        await tx.CommitAsync(ct);
        return result;
    }
    public async Task LogoutAsync(string access, CancellationToken ct)
    {
        var current = await repository.SessionByAccessAsync(secrets.TokenHash(access), ct);
        if (current is null) return;
        await using var tx = await work.BeginAsync("session-family:" + current.FamilyId, ct);
        foreach (var session in await repository.FamilyAsync(current.FamilyId, ct)) session.Revoke(clock.GetUtcNow());
        await tx.CommitAsync(ct);
    }
    private static AppFault Invalid() => new(401, "invalid_or_expired_token", "انتهت الجلسة؛ سجّل الدخول مجددًا");
}
