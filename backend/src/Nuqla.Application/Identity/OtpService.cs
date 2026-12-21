using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using System.Text.RegularExpressions;
namespace Nuqla.Application.Identity;

public sealed class OtpService(IIdentityRepository repository, ISecretService secrets, IOtpSender sender,
    SessionService sessions, IUnitOfWork work, TimeProvider clock)
{
    public async Task<OtpChallenge> RequestAsync(OtpRequest request, CancellationToken ct)
    {
        if (!Regex.IsMatch(request.Phone, @"\A\+9677[0-9]{8}\z") || request.Role is not ("rider" or "captain"))
            throw AppFault.Invalid("أدخل رقم هاتف يمني صحيحًا مع رمز الدولة +967");
        var now = clock.GetUtcNow();
        await using var tx = await work.BeginAsync("otp-phone:" + request.Phone, ct);
        var recent = await repository.RecentChallengesAsync(request.Phone, now.AddHours(-1), ct);
        if (recent.Count >= 5 || recent.Any(x => x.CreatedAt > now.AddSeconds(-60)))
            throw new AppFault(429, "rate_limited", "انتظر قبل طلب رمز آخر");
        foreach (var old in recent.Where(x => x.Role == request.Role)) old.Consume();
        var id = Guid.NewGuid(); var code = secrets.NewCode();
        var challenge = new LoginChallenge(id, request.Phone, request.Role, secrets.HashCode(id, code), now);
        repository.Add(challenge);
        // Delivery occurs before commit; if it fails no unusable challenge is published.
        await sender.SendAsync(id, request.Phone, code, challenge.ExpiresAt, ct);
        await tx.CommitAsync(ct);
        return new OtpChallenge(id, challenge.ExpiresAt, now.AddSeconds(60));
    }
    public async Task<Session> VerifyAsync(OtpVerify request, CancellationToken ct)
    {
        var initial = await repository.ChallengeAsync(request.ChallengeId, ct);
        if (initial is null) throw Invalid();
        await using var tx = await work.BeginAsync("otp-phone:" + initial.Phone, ct);
        var challenge = await repository.ChallengeAsync(request.ChallengeId, ct) ?? throw Invalid();
        var now = clock.GetUtcNow();
        if (!challenge.CanVerify(now)) throw Invalid();
        challenge.Attempt();
        if (!secrets.CheckCode(challenge.Id, request.Code, challenge.CodeHash))
        {
            await tx.CommitAsync(ct); // Failed attempts must survive request failure.
            throw Invalid();
        }
        challenge.Consume();
        var account = await repository.AccountByPhoneAsync(challenge.Phone, challenge.Role, ct);
        if (account is null)
        { account = new UserAccount(Guid.NewGuid(), challenge.Phone, challenge.Role, now); repository.Add(account); }
        await repository.EndDueSuspensionAsync(account, now, ct);
        if (account.Status != "active")
        {
            await tx.CommitAsync(ct);
            throw account.Status == "suspended" ? new AppFault(403, "forbidden", "حسابك موقوف. تواصل مع الدعم") : AppFault.Forbidden();
        }
        var result = sessions.Create(account);
        await tx.CommitAsync(ct);
        return result;
    }
    private static AppFault Invalid() => new(400, "verification_invalid", "رمز التحقق غير صحيح أو انتهت صلاحيته");
}
