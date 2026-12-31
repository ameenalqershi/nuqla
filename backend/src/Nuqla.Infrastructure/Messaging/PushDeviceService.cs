using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;

namespace Nuqla.Infrastructure.Messaging;

public sealed class PushDeviceService(DbContext db, IUnitOfWork work, TimeProvider clock)
{
    public async Task RegisterAsync(AuthenticatedActor actor, PushDeviceInput request, CancellationToken ct)
    {
        if (actor.Role is not ("rider" or "captain")) throw AppFault.Forbidden();
        if (!PushDevice.ValidToken(request.Token)) throw AppFault.Invalid("معرّف الجهاز غير صالح");
        // One phone changing accounts must not race with itself.
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(request.Token)));
        await using var tx = await work.BeginAsync("push-device:" + digest, ct);
        var now = clock.GetUtcNow();
        // Checked again here: the session may have ended, or the account been suspended, since the request was let in.
        var family = await db.Set<LoginSession>().AsNoTracking().Where(s => s.Id == actor.SessionId && s.ActorId == actor.Id &&
                s.RevokedAt == null && s.UsedAt == null && s.CreatedAt <= now && s.AccessExpiresAt > now &&
                db.Set<UserAccount>().Any(a => a.Id == actor.Id && a.Role == actor.Role && a.Status == "active"))
            .Select(s => (Guid?)s.FamilyId).SingleOrDefaultAsync(ct)
            ?? throw new AppFault(401, "invalid_or_expired_token", "انتهت الجلسة؛ سجّل الدخول مجددًا");
        var device = await db.Set<PushDevice>().SingleOrDefaultAsync(d => d.Token == request.Token, ct);
        if (device is null) db.Add(new PushDevice(actor.Id, family, request.Token, request.Platform, now));
        else
            try { device.Bind(actor.Id, family, request.Platform, now); }
            catch (InvalidOperationException) { throw new AppFault(409, "state_conflict", "رُبط هذا الجهاز بطلب أحدث"); }
        await tx.CommitAsync(ct);
    }
}
