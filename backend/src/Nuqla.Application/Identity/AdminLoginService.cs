using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
namespace Nuqla.Application.Identity;

public sealed class AdminLoginService(IIdentityRepository repository, ISecretService secrets, SessionService sessions,
    IUnitOfWork work, TimeProvider clock)
{
    public async Task<Session> LoginAsync(AdminLogin request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (email.Length > 254 || request.Password.Length > 1024) throw Invalid();
        await using var tx = await work.BeginAsync("admin-login:" + email, ct);
        var credential = await repository.AdminAsync(email, ct);
        var now = clock.GetUtcNow();
        if (credential is null)
        { secrets.CheckPassword(request.Password, secrets.HashPassword("unavailable-account")); throw Invalid(); }
        if (credential.LockedUntil is { } until && until > now) throw AppFault.TooMany("حاول مجددًا لاحقًا", until - now);
        var policy = await repository.StaffSecurityAsync(ct);
        var step = secrets.VerifyTotp(credential.TotpSecret, request.OtpCode, now, credential.LastTotpStep);
        if (!secrets.CheckPassword(request.Password, credential.PasswordHash) || step is null)
        { credential.Fail(now, policy.MaxLoginAttempts); await tx.CommitAsync(ct); throw Invalid(); }
        var account = await repository.AccountAsync(credential.ActorId, ct);
        if (account is not { Status: "active", Role: "control" }) throw Invalid();
        credential.Succeed(step.Value);
        var result = sessions.Create(account, null, policy);
        await tx.CommitAsync(ct);
        return result;
    }
    private static AppFault Invalid() => new(401, "invalid_credentials", "تعذّر تسجيل الدخول؛ تحقق من بياناتك ورمز المصادقة");
}
