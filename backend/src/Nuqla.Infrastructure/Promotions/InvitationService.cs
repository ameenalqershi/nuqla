using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Administration;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Promotions;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Promotions;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Support;

namespace Nuqla.Infrastructure.Promotions;

/// <summary>A new rider names who invited them, and the inviter earns one personal discount after the new
/// rider's first completed trip, usable in the city of that trip. No amount is set until staff set one, and then it counts from that moment.</summary>
public sealed class InvitationService(NuqlaDbContext db, ReferralSignupParticipant attribution, ReferralReadService own, TimeProvider clock, InvitationTerms terms, IServiceSettings? settings = null)
{
    private static readonly TimeSpan Lookback = TimeSpan.FromDays(2);
    private const int MostPerPass = 100;

    public async Task<Referral> RedeemAsync(AuthenticatedActor actor, ReferralRedemption input, CancellationToken ct)
    {
        if (actor.Role != "rider" || actor.Id == Guid.Empty) throw AppFault.Forbidden();
        await using (var tx = await new EfUnitOfWork(db).BeginAsync(EngagementRepository.LockKey, ct))
        {
            if (await db.Set<TripLifecycle>().AnyAsync(t => t.RiderId == actor.Id && t.Status == TripLifecycleStatus.Completed, ct))
            {
                // A code that is nobody's stays unknown, whoever typed it.
                var code = input.Code.Trim().ToUpperInvariant();
                if (!await db.Set<ReferralProfile>().AnyAsync(p => p.Code == code, ct)) throw AppFault.Missing();
                throw new AppFault(409, "state_conflict", "رمز الدعوة لمن لم يكمل رحلته الأولى بعد");
            }
            await attribution.AttributeAsync(actor.Id, input.Code, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        return await own.GetAsync(actor, ct);
    }

    /// <summary>One reward for each invited rider: the offer carries that rider's id, so a second one cannot exist.</summary>
    public async Task<int> RewardAsync(CancellationToken ct)
    {
        if (settings is null) return 0;
        var now = clock.GetUtcNow(); var since = now - Lookback; var issued = 0;
        var due = await db.Set<ReferralAttribution>().AsNoTracking().Where(a => !db.Set<VersionedPromotion>().Any(p => p.Id == a.ReferredId))
            .Select(a => new { a.ReferrerId, a.ReferredId, First = db.Set<TripLifecycle>().Where(t => t.RiderId == a.ReferredId && t.Status == TripLifecycleStatus.Completed).Min(t => t.CompletedAt),
                // The reward belongs to the city where the invited friend finished that first trip.
                City = db.Set<TripLifecycle>().Where(t => t.RiderId == a.ReferredId && t.Status == TripLifecycleStatus.Completed).OrderBy(t => t.CompletedAt).ThenBy(t => t.Id)
                    .Select(t => db.Set<ServiceZoneRow>().Where(z => z.Id == t.ZoneId).Select(z => (Guid?)z.CityId).FirstOrDefault()).FirstOrDefault() })
            .Where(a => a.First >= since).OrderBy(a => a.First).ThenBy(a => a.ReferredId).ToListAsync(ct);
        // Trips that earned nothing stay in this list for the whole lookback, so only rewards are
        // counted against the pass: a limit on the list itself would hide everyone behind them.
        foreach (var row in due)
        {
            if (issued == MostPerPass) break;
            if (row.City is not { } city) continue;
            if (ServiceSettings.Amount(await settings.ReadAsync(ServiceSettings.InvitationReward, row.First, ct)) is not { } amount) continue;
            await using var tx = await new EfUnitOfWork(db).BeginAsync(PromotionCatalogService.CatalogLock, ct);
            if (await db.Set<VersionedPromotion>().AnyAsync(p => p.Id == row.ReferredId, ct)) continue;
            var code = "GIFT" + Convert.ToHexString(RandomNumberGenerator.GetBytes(5));
            var start = now.AddTicks(-(now.UtcTicks % 10));
            db.Add(new VersionedPromotion(new PromotionTerms(row.ReferredId, code, "مكافأة دعوة صديق", start, start.AddDays(terms.RewardDays), true,
                DiscountKind.Fixed, PromotionEligibility.All, null, amount, null, 1, 1, city), owner: row.ReferrerId));
            var store = new SupportNoticeStore(db);
            if (await store.GetActivePreferencesAsync(row.ReferrerId, ct) is { } p)
            {
                var english = p.Language == "en"; var rials = (amount / 100).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
                store.Stage(new(row.ReferrerId, english ? "Your invitation reward" : "مكافأة دعوتك", english
                    ? $"Your friend finished a first trip. Use {code} for {rials} YER off your next trip." : $"أكمل صديقك رحلته الأولى. استخدم الرمز {code} لخصم {rials} ريال من رحلتك القادمة.", "promotion", now), p.PushEnabled);
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            issued++;
        }
        return issued;
    }
}
