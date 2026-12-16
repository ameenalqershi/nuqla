using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Trips;

public sealed class TripRatingService(NuqlaDbContext db,TimeProvider clock)
{
    public async Task<RatingReceipt> RateAsync(AuthenticatedActor actor,Guid id,string key,
        TripRating input,CancellationToken ct)
    {
        if(actor.Role is not ("rider" or "captain") || actor.Id==Guid.Empty || actor.SessionId==Guid.Empty)
            throw AppFault.Forbidden();
        if(id==Guid.Empty || !Regex.IsMatch(key,@"\A[!-~]{16,128}\z") ||
            input.Score is <1 or >5 || input.Comment?.Length>1000 || input.Comment?.Contains('\0')==true ||
            (input.Comment is not null && string.IsNullOrWhiteSpace(input.Comment)) ||
            input.TipBasisPoints is <0 or >10000 || (actor.Role=="captain"&&input.TipBasisPoints is not null))
            throw AppFault.Invalid("بيانات التقييم غير صحيحة");
        if(input.TipBasisPoints>0)
            throw new AppFault(409,"state_conflict","الإكرامية الإلكترونية غير متاحة في دورة النقد الحالية");
        var hash=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        if(db.Database.CurrentTransaction is not null||db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Rating owns a clean transaction.");
        db.ChangeTracker.Clear();
        // Serializes same actor's reused key across trips, then locks actual trip.
        await using var tx=await new EfUnitOfWork(db).BeginAsync("trip-rating:"+actor.Id,ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({TripTransaction.LockKey(id)}, 0))",ct);
        var session=await Fence(actor,ct);
        var trip=await db.Set<TripLifecycle>().AsNoTracking().SingleOrDefaultAsync(t=>t.Id==id &&
            (actor.Role=="rider"?t.RiderId==actor.Id:t.CaptainId==actor.Id),ct)??throw AppFault.Missing();
        if(trip.Status!=TripLifecycleStatus.Completed || trip.CompletedAt is null ||
            trip.PaymentMethodId!=InitialCashPolicy.MethodId || trip.CaptainId is null)
            throw new AppFault(409,"state_conflict","التقييم متاح للمشاركين بعد اكتمال الرحلة");
        var previous=await db.Set<TripParticipantRating>().AsNoTracking()
            .SingleOrDefaultAsync(r=>r.ActorId==actor.Id&&r.KeyHash==hash,ct);
        if(previous is not null)
        {
            if(previous.TripId!=id || previous.Score!=input.Score || previous.Comment!=input.Comment)
                throw new AppFault(409,"idempotency_conflict","استُخدم مفتاح الطلب لبيانات مختلفة");
            CheckSession(session);
            return new(previous.TripId,previous.Score);
        }
        if(await db.Set<TripParticipantRating>().AnyAsync(r=>r.TripId==id&&r.ActorId==actor.Id,ct))
            throw new AppFault(409,"state_conflict","تم تقييم هذه الرحلة مسبقًا");
        CheckSession(session);
        var rating=new TripParticipantRating(trip,actor.Id,actor.Role,input.Score,input.Comment,hash,clock.GetUtcNow());
        db.Add(rating);
        await tx.CommitAsync(ct);
        return new(rating.TripId,rating.Score);
    }

    public async Task<ReceivedRatingPage> ListAsync(AuthenticatedActor actor,string? cursor,int limit,CancellationToken ct)
    {
        if(actor.Role!="captain" || actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(limit is <1 or >100)throw AppFault.Invalid("حجم الصفحة غير صحيح");
        await using var tx=await new EfUnitOfWork(db).BeginAsync("received-ratings:"+actor.Id,ct);
        var session=await Fence(actor,ct);
        var owned=db.Set<TripParticipantRating>().AsNoTracking().Where(r=>r.RecipientId==actor.Id&&r.ActorRole=="rider");
        if(cursor is not null)
        {
            if(!Guid.TryParseExact(cursor,"N",out var marker))throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            var previous=await owned.SingleOrDefaultAsync(r=>r.Id==marker,ct)??throw AppFault.Missing();
            owned=owned.Where(r=>r.CreatedAt<previous.CreatedAt||
                (r.CreatedAt==previous.CreatedAt&&r.Id.CompareTo(previous.Id)<0));
        }
        var rows=await owned.OrderByDescending(r=>r.CreatedAt).ThenByDescending(r=>r.Id)
            .Take(limit+1).ToListAsync(ct);
        CheckSession(session);
        var result=rows.Take(limit).Select(r=>new ReceivedRating(r.Id,r.TripId,r.Score,r.CreatedAt,r.Comment)).ToArray();
        return new(result,rows.Count>limit?result[^1].Id.ToString("N"):null);
    }

    private async Task<LoginSession> Fence(AuthenticatedActor actor,CancellationToken ct)
    {
        var accounts=await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions=await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id"={actor.SessionId} AND "ActorId"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        if(accounts.SingleOrDefault() is not {Status:"active"} account || account.Role!=actor.Role ||
            sessions.SingleOrDefault() is not {} session)throw InvalidSession();
        CheckSession(session);return session;
    }
    private void CheckSession(LoginSession session)
    {
        var now=clock.GetUtcNow();
        if(session.RevokedAt is not null||session.UsedAt is not null||session.CreatedAt>now||session.AccessExpiresAt<=now)
            throw InvalidSession();
    }
    private static AppFault InvalidSession()=>new(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
}
