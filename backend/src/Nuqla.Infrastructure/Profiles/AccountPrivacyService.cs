using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Application.Profiles;
using Nuqla.Application.Support;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Places;
using Nuqla.Domain.Safety;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Profiles;

/// <summary>What people change about their own account after proving who they are with a
/// code: their phone number, and deleting the account. Deleting signs the person out at
/// once and erases their details after a waiting time in which signing in withdraws it.</summary>
public sealed class AccountPrivacyService(NuqlaDbContext db, IIdempotentCommand commands, IUnitOfWork work, ISecretService secrets,
    IOtpSender sender, TimeProvider clock, FleetDispatchService? dispatch = null, IPrivateAttachmentStorage? storage = null,
    ILogger<AccountPrivacyService>? logger = null)
{
    private static readonly string[] Reasons = ["not_using", "privacy", "service", "other"];

    public async Task<OtpChallenge> ChallengeDeletionAsync(AuthenticatedActor actor, string key, CancellationToken ct)
    {
        if (actor.Role is not ("rider" or "captain")) throw AppFault.Forbidden();
        return await commands.ExecuteAsync(actor.Id, "requestDeletionChallenge", key, new { }, "account:" + actor.Id, async () =>
        {
            var account = await LiveAsync(actor, ct);
            await RequireFreeAsync(actor, ct);
            return await SendAsync(account, AccountChallenge.Deletion, account.Phone, ct);
        }, ct);
    }

    public async Task<OtpChallenge> ChallengePhoneAsync(AuthenticatedActor actor, PhoneChangeRequest request, string key, CancellationToken ct)
    {
        if (actor.Role is not ("rider" or "captain")) throw AppFault.Forbidden();
        if (!Regex.IsMatch(request.NewPhone, @"\A\+9677[0-9]{8}\z")) throw AppFault.Invalid("أدخل رقم هاتف يمني صحيحًا مع رمز الدولة +967");
        return await commands.ExecuteAsync(actor.Id, "requestPhoneChange", key, request, "account:" + actor.Id, async () =>
        {
            var account = await LiveAsync(actor, ct);
            if (account.Phone == request.NewPhone) throw AppFault.Invalid("هذا رقمك الحالي");
            return await SendAsync(account, AccountChallenge.PhoneChange, request.NewPhone, ct);
        }, ct);
    }

    public async Task<Profile> ConfirmPhoneAsync(AuthenticatedActor actor, PhoneChangeConfirmation request, long version, string key, CancellationToken ct)
    {
        var phone = await CheckAsync(actor, AccountChallenge.PhoneChange, request.ChallengeId, request.Code, "confirmPhoneChange", key, ct);
        // The lock used by sign-in stops a new account from taking the number in between.
        return await commands.ExecuteAsync(actor.Id, "confirmPhoneChange", key, new { request.ChallengeId, version }, "otp-phone:" + phone, async () =>
        {
            await LockAsync("account:" + actor.Id, ct);
            var account = await LiveAsync(actor, ct);
            if (account.Version != version) throw AppFault.Version();
            await ConsumeAsync(request.ChallengeId, ct);
            if (await db.Set<UserAccount>().AnyAsync(a => a.Phone == phone && a.Role == account.Role, ct))
                throw new AppFault(409, "state_conflict", "هذا الرقم مرتبط بحساب آخر");
            account.ChangePhone(phone);
            await RevokeAsync(actor.Id, actor.SessionId, ct);
            await db.SaveChangesAsync(ct);
            return ProfileService.Map(account);
        }, ct);
    }

    public async Task<DeletionReceipt> DeleteAsync(AuthenticatedActor actor, AccountDeletionRequest request, string key, CancellationToken ct)
    {
        if (actor.Role is not ("rider" or "captain")) throw AppFault.Forbidden();
        var notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        if (request.ReasonCode is { } reason && !Reasons.Contains(reason, StringComparer.Ordinal) || notes is { Length: > 1000 })
            throw AppFault.Invalid("سبب الحذف غير صالح");
        await CheckAsync(actor, AccountChallenge.Deletion, request.ChallengeId, request.Code, "requestDeletion", key, ct);
        return await commands.ExecuteAsync(actor.Id, "requestDeletion", key, new { request.ChallengeId, request.ReasonCode, notes },
            // The lock that gives this person a new trip.
            actor.Role == "captain" ? FleetTransaction.LockKey : TripBookingTransaction.LockKey(actor.Id), async () =>
        {
            await LockAsync("account:" + actor.Id, ct);
            // Nothing can be paid in between the check and the deletion.
            await LockAsync(PaymentService.LockKey, ct);
            var account = await LiveAsync(actor, ct);
            await RequireFreeAsync(actor, ct);
            await ConsumeAsync(request.ChallengeId, ct);
            var now = clock.GetUtcNow();
            var deletion = new AccountDeletion(Guid.NewGuid(), actor.Id, request.ReasonCode, notes, now);
            account.RequestDeletion();
            db.Add(deletion);
            await RevokeAsync(actor.Id, null, ct);
            db.RemoveRange(await db.Set<PushDevice>().Where(d => d.ActorId == actor.Id).ToListAsync(ct));
            await db.SaveChangesAsync(ct);
            if (actor.Role == "captain") await (dispatch ?? throw AppFault.Forbidden()).StageEligibilityRevocationAsync(actor.Id, ct);
            return new DeletionReceipt(deletion.Id, "requested", deletion.RequestedAt);
        }, ct);
    }

    /// <summary>Erases the accounts whose waiting time has ended and whom nobody owes anything. Trips and receipts stay
    /// for the accounts of the company and the captain, without a name or a number.</summary>
    public async Task<int> EraseDueAsync(CancellationToken ct)
    {
        var due = await db.Set<AccountDeletion>().AsNoTracking().Where(d => d.ErasedAt == null && d.DueAt <= clock.GetUtcNow())
            // All of them: a limit would let accounts that keep failing hide everyone behind them.
            .OrderBy(d => d.DueAt).ThenBy(d => d.Id).Select(d => d.ActorId).ToListAsync(ct);
        var erased = 0;
        foreach (var id in due)
        {
            try { if (await EraseAsync(id, ct)) erased++; }
            // The files must go first, so this account is tried again an hour later.
            catch (AttachmentStorageUnavailableException) { logger?.LogWarning("Account erasure deferred: document storage is unavailable"); }
            // A database that is down stops the pass; a single record that cannot be erased does not.
            catch (Exception e) when (e is ArgumentException or DbUpdateException { InnerException: not NpgsqlException { IsTransient: true } } or
                InvalidOperationException { InnerException: not NpgsqlException })
            { logger?.LogError("Account erasure failed with {Error}; it is tried again in an hour", e.GetType().Name); }
        }
        db.ChangeTracker.Clear();
        return erased;
    }

    private async Task<bool> EraseAsync(Guid id, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var phone = await db.Set<UserAccount>().AsNoTracking().Where(a => a.Id == id).Select(a => a.Phone).SingleAsync(ct);
        // Sign-in holds the same lock, so a last-minute return is never half erased.
        await using var tx = await work.BeginAsync("otp-phone:" + phone, ct);
        await LockAsync("account:" + id, ct);
        // Held until the end: whatever promises this person money reads the row in share mode first (WalletBook.HasOwnerAsync).
        await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM identity.accounts WHERE "Id" = {id} FOR NO KEY UPDATE""", ct);
        var deletion = await db.Set<AccountDeletion>().SingleOrDefaultAsync(d => d.ActorId == id && d.ErasedAt == null, ct);
        var account = await db.Set<UserAccount>().SingleAsync(a => a.Id == id, ct);
        if (deletion is null || account.Status != "pendingDeletion" || account.Phone != phone) return false;
        // Money may have arrived while they waited. Nothing is erased until they come back and take it.
        if (await BlockedByAsync(id, account.Role, ct) is { } blocked)
        {
            logger?.LogInformation("Account erasure waits: money or a trip is still open");
            var action = account.Role + ".deletion_wait";
            // Said once for each request, so staff can call the person; the amount stays in the wallet screens.
            if (!await db.Set<AuditEntry>().AnyAsync(e => e.Action == action && e.ResourceId == id && e.OccurredAt >= deletion.RequestedAt, ct))
                db.Add(new AuditEntry(AuditEntry.Console, action, account.Role, id, null, blocked.Staff, clock.GetUtcNow()));
            await tx.CommitAsync(ct);
            return false;
        }
        await EraseFilesAsync(id, ct);
        if (account.Role == "captain") await EraseCaptainAsync(id, ct);
        account.Erase();
        deletion.Erased(clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        await db.Set<SavedLocation>().Where(p => p.ActorId == id).ExecuteDeleteAsync(ct);
        await db.Set<RecipientNotice>().Where(n => n.RecipientId == id).ExecuteDeleteAsync(ct);
        await db.Set<PushDevice>().Where(d => d.ActorId == id).ExecuteDeleteAsync(ct);
        await db.Set<TripShareGrant>().Where(g => g.IssuerId == id).ExecuteDeleteAsync(ct);
        await db.Set<AccountChallenge>().Where(c => c.ActorId == id).ExecuteDeleteAsync(ct);
        await db.Set<LoginChallenge>().Where(c => c.Phone == phone && c.Role == account.Role).ExecuteDeleteAsync(ct);
        // Stored replies repeat the name and number of this person. Their own go; those of anybody who dealt with them
        // lose the answer and keep the key.
        await db.IdempotencyRecords.Where(r => r.ActorId == id).ExecuteDeleteAsync(ct);
        var marks = await db.Set<Domain.Safety.Incident>().Where(i => i.ReporterId == id || db.Set<TripLifecycle>().Any(t => t.Id == i.TripId && t.RiderId == id))
            .Select(i => i.Id.ToString()).ToListAsync(ct);
        marks.Add(id.ToString());
        if (!string.IsNullOrEmpty(phone)) marks.Add(phone);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE foundation.idempotency_records SET response_json = 'null'::jsonb WHERE response_json <> 'null'::jsonb
                AND EXISTS (SELECT 1 FROM unnest({marks.ToArray()}) mark WHERE position(mark in response_json::text) > 0)
            """, ct);
        await tx.CommitAsync(ct);
        return true;
    }

    /// <summary>Removes every file a rider or captain uploaded that no ticket keeps: a captain's identity and
    /// vehicle photos, and a support photo that was never sent.</summary>
    private async Task EraseFilesAsync(Guid id, CancellationToken ct)
    {
        var files = await db.Set<SupportAttachment>().Where(f => f.OwnerId == id && f.TicketId == null).ToListAsync(ct);
        foreach (var file in files)
        {
            if (file.Status == AttachmentUploadStatus.Expired && file.FileName == "deleted") continue;
            // A refused file has no object version, yet its scan may have kept a copy named after its content.
            await (storage ?? throw new AttachmentStorageUnavailableException()).DeleteAsync(file.Id, file.ObjectVersion ?? file.Sha256, ct);
            file.Erase();
        }
    }

    /// <summary>Removes the identity, the plate and the places. Review decisions, trips and
    /// settlements stay for the company's records; a passenger's own trip keeps who drove it.</summary>
    private async Task EraseCaptainAsync(Guid id, CancellationToken ct)
    {
        if (await db.Set<CaptainRegistrationRecord>().SingleOrDefaultAsync(r => r.CaptainId == id, ct) is { } registration) registration.EraseIdentity();
        if (await db.Set<RegisteredVehicle>().SingleOrDefaultAsync(v => v.CaptainId == id, ct) is { } vehicle) vehicle.Erase();
        await db.Set<CaptainExpense>().Where(x => x.CaptainId == id).ExecuteDeleteAsync(ct);
        foreach (var account in await db.Set<PayoutAccount>().Where(x => x.CaptainId == id).ToListAsync(ct)) account.Erase();
        await db.Set<CaptainLocationRow>().Where(l => l.CaptainId == id).ExecuteDeleteAsync(ct);
    }

    private async Task<OtpChallenge> SendAsync(UserAccount account, string purpose, string phone, CancellationToken ct)
    {
        await LockAsync("account-code:" + phone, ct);
        var now = clock.GetUtcNow(); var since = now.AddHours(-1);
        var recent = await db.Set<AccountChallenge>().Where(c => (c.ActorId == account.Id || c.Phone == phone) && c.CreatedAt >= since).ToListAsync(ct);
        if (AppFault.CodeWait(recent.Select(c => c.CreatedAt), now) is { } wait) throw AppFault.TooMany("انتظر قبل طلب رمز آخر", wait);
        foreach (var old in recent.Where(c => c.ActorId == account.Id && c.Purpose == purpose)) old.Consume();
        var id = Guid.NewGuid(); var code = secrets.NewCode();
        var challenge = new AccountChallenge(id, account.Id, purpose, phone, secrets.HashCode(id, code), now);
        db.Add(challenge);
        // As for sign-in, a code that could not be sent is never stored.
        await sender.SendAsync(id, phone, code, challenge.ExpiresAt, ct);
        return new OtpChallenge(id, challenge.ExpiresAt, now.AddSeconds(60));
    }

    /// <summary>Checks the code in its own transaction, so wrong guesses are counted even though the request fails.
    /// A used code passes only for the exact request that used it, sent again with the same key, whose stored
    /// answer the idempotent command then returns; it can never be guessed at or used for anything else.</summary>
    private async Task<string> CheckAsync(AuthenticatedActor actor, string purpose, Guid id, string code, string operation, string key,
        CancellationToken ct)
    {
        if (actor.Role is not ("rider" or "captain")) throw AppFault.Forbidden();
        await using var tx = await work.BeginAsync("account-challenge:" + id, ct);
        var challenge = await db.Set<AccountChallenge>().SingleOrDefaultAsync(c => c.Id == id && c.ActorId == actor.Id && c.Purpose == purpose, ct);
        var now = clock.GetUtcNow();
        if (challenge is null) throw Invalid();
        if (!challenge.CanVerify(now) && !(challenge.CanAnswerAgain(now) &&
            await db.IdempotencyRecords.AsNoTracking().AnyAsync(r => r.ActorId == actor.Id && r.OperationId == operation && r.Key == key, ct)))
            throw Invalid();
        if (secrets.CheckCode(id, code, challenge.CodeHash)) return challenge.Phone;
        challenge.Attempt();
        await tx.CommitAsync(ct);
        throw Invalid();
    }

    private async Task ConsumeAsync(Guid id, CancellationToken ct)
    {
        var challenge = await db.Set<AccountChallenge>().SingleAsync(c => c.Id == id, ct);
        await db.Entry(challenge).ReloadAsync(ct);
        if (challenge.Consumed) throw Invalid();
        challenge.Consume();
    }

    private async Task<UserAccount> LiveAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (!await db.Set<LoginSession>().AsNoTracking().AnyAsync(s => s.Id == actor.SessionId && s.ActorId == actor.Id && s.RevokedAt == null &&
            s.UsedAt == null && s.CreatedAt <= now && s.AccessExpiresAt > now, ct)) throw AppFault.Forbidden();
        return await db.Set<UserAccount>().SingleOrDefaultAsync(a => a.Id == actor.Id && a.Role == actor.Role && a.Status == "active", ct) ?? throw AppFault.Forbidden();
    }

    private async Task RequireFreeAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        if (await BlockedByAsync(actor.Id, actor.Role, ct) is { } blocked) throw Conflict(blocked.Person);
    }

    /// <summary>What still ties this person to their account, in words for them and for staff. Asked when they
    /// request the deletion and again before the final erasure.</summary>
    private async Task<(string Person, string Staff)?> BlockedByAsync(Guid id, string role, CancellationToken ct)
    {
        var captain = role == "captain";
        var trips = db.Set<TripLifecycle>().Where(t => captain ? t.CaptainId == id : t.RiderId == id);
        if (await trips.AnyAsync(t => t.Status == TripLifecycleStatus.Searching || t.Status == TripLifecycleStatus.Assigned ||
            t.Status == TripLifecycleStatus.Arriving || t.Status == TripLifecycleStatus.Arrived || t.Status == TripLifecycleStatus.InProgress, ct))
            return (captain ? "لديك رحلة جارية. أنهها قبل حذف الحساب" : "لديك رحلة أو طلب جارٍ. أنهه أو ألغه قبل حذف الحساب", "له رحلة جارية");
        var wallet = await new Wallets.WalletBook(db, clock).BalanceAsync(id, ct);
        // Each bucket is checked on its own: their sum can exceed a long and wrap below zero.
        if (wallet.Available != 0 || wallet.Held != 0)
            return (captain ? "في محفظتك رصيد. اسحبه قبل حذف الحساب" : "في محفظتك رصيد. استخدمه أو حوّله قبل حذف الحساب", "في محفظته رصيد لم يستلمه");
        if (!captain)
        {
            if (await db.Set<TopUp>().AnyAsync(t => t.RiderId == id && t.Status == TopUpStatus.Pending, ct) ||
                await db.Set<PaymentOperation>().AnyAsync(p => p.RiderId == id && p.Status == PaymentStatus.Pending, ct) ||
                await db.Set<Domain.Payments.RefundRequest>().AnyAsync(r => r.RiderId == id && (r.Status == RefundStatus.Pending || r.Status == RefundStatus.Approved), ct))
                return ("لديك عملية شحن أو دفع أو استرداد لم تنتهِ. انتظر نتيجتها قبل حذف الحساب", "له عملية شحن أو دفع أو استرداد لم تنتهِ");
            return null;
        }
        if (await db.Set<PaymentOperation>().AnyAsync(p => p.Status == PaymentStatus.Pending && p.Kind != PaymentKind.Refund && trips.Any(t => t.Id == p.TripId), ct))
            return ("لديك دفعة إلكترونية في الطريق إلى محفظتك. انتظر نتيجتها قبل حذف الحساب", "له دفعة إلكترونية لم تصل بعد");
        // An electronically paid trip owes nothing: its commission was taken before the captain was credited.
        var completed = trips.Where(t => t.Status == TripLifecycleStatus.Completed && !db.Set<PaymentOperation>()
            .Any(p => p.TripId == t.Id && p.Kind == PaymentKind.Fare && p.Status == PaymentStatus.Succeeded));
        if (await completed.AnyAsync(t => t.CashConfirmedAt == null, ct))
            return ("لديك رحلة لم تؤكد استلام أجرتها. أكدها قبل حذف الحساب", "له رحلة لم يؤكد استلام أجرتها");
        // Afterwards nobody could be reached about the money.
        if (await completed.AnyAsync(t => !db.Set<CashSettlementLine>().Any(l => l.TripId == t.Id &&
            db.Set<CashRemittance>().Any(r => r.SettlementId == l.SettlementId)), ct))
            return ("لديك عمولات لم تُسوَّ بعد. تصدر التسوية بعد انتهاء الأسبوع، ويمكنك حذف الحساب بعد تسجيل سدادها", "عليه عمولات لم تُسوَّ بعد");
        return null;
    }

    private static AppFault Conflict(string detail) => new(409, "state_conflict", detail);

    private async Task RevokeAsync(Guid actor, Guid? except, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        foreach (var session in await db.Set<LoginSession>().Where(s => s.ActorId == actor && s.RevokedAt == null && s.Id != except).ToListAsync(ct)) session.End(now);
    }

    private Task LockAsync(string name, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({name}, 0))", ct);

    private static AppFault Invalid() => new(400, "verification_invalid", "رمز التحقق غير صحيح أو انتهت صلاحيته");
}
