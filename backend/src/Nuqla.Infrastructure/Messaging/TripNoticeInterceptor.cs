using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Support;

namespace Nuqla.Infrastructure.Messaging;

/// <summary>Writes the rider's and captain's notices in the same save as the trip
/// change itself, whichever service made it, so neither can exist without the other.
/// Texts are fixed: no name, place, fare or phone.</summary>
public sealed class TripNoticeInterceptor : SaveChangesInterceptor
{
    private sealed record Pending(Guid Recipient, Guid Trip, string Kind, string Title, string Body, string EnglishTitle,
        string EnglishBody, DateTimeOffset At);

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData data,
        InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (data.Context is { } db) await StageAsync(db, ct);
        return result;
    }

    private static async Task StageAsync(DbContext db, CancellationToken ct)
    {
        var pending = new List<Pending>();
        foreach (var entry in db.ChangeTracker.Entries<DispatchOffer>().Where(e => e.State == EntityState.Added).ToArray())
            pending.Add(new(entry.Entity.CaptainId, entry.Entity.TripId, RecipientNotice.OfferKind, "طلب رحلة جديد",
                "لديك طلب رحلة بانتظار ردك الآن.", "New trip request", "A trip request is waiting for your answer.", entry.Entity.IssuedAt));
        foreach (var entry in db.ChangeTracker.Entries<TripLifecycle>().Where(e => e.State == EntityState.Modified).ToArray())
        {
            var status = entry.Property(t => t.Status);
            if (status.OriginalValue == status.CurrentValue) continue;
            var trip = entry.Entity;
            void Tell(Guid? to, string title, string body, string englishTitle, string englishBody)
            {
                if (to is { } id) pending.Add(new(id, trip.Id, RecipientNotice.TripKind, title, body, englishTitle, englishBody, trip.UpdatedAt));
            }
            switch (status.CurrentValue)
            {
                case TripLifecycleStatus.Assigned:
                    Tell(trip.RiderId, "تم العثور على كابتن", "قبل كابتن رحلتك. تابع وصوله من التطبيق.",
                        "Captain found", "A captain accepted your trip. Follow the arrival in the app.");
                    break;
                case TripLifecycleStatus.Arrived:
                    Tell(trip.RiderId, "وصل الكابتن", "الكابتن ينتظرك في نقطة الالتقاء.",
                        "Your captain has arrived", "Your captain is waiting at the pickup point.");
                    break;
                case TripLifecycleStatus.Completed:
                    Tell(trip.RiderId, "انتهت الرحلة", "شكرًا لاستخدامك نقلة. الإيصال في سجل رحلاتك.",
                        "Trip completed", "Thank you for riding with NUQLA. The receipt is in your trips.");
                    break;
                case TripLifecycleStatus.NoShow:
                    Tell(trip.RiderId, "أُغلقت الرحلة", "انتهت مدة الانتظار دون حضورك إلى نقطة الالتقاء.",
                        "Trip closed", "The waiting time ended before you reached the pickup point.");
                    break;
                case TripLifecycleStatus.Searching:
                    Tell(trip.RiderId, "نبحث عن كابتن آخر", "تغيّر الكابتن المعيّن لرحلتك، وسنخبرك عند العثور على غيره.",
                        "Finding another captain", "Your captain has changed. We will tell you when another accepts.");
                    Tell(entry.Property(t => t.CaptainId).OriginalValue, "لم تعد الرحلة لديك", "أعادت الإدارة إسناد الرحلة إلى كابتن آخر.",
                        "Trip reassigned", "Operations assigned this trip to another captain.");
                    break;
                case TripLifecycleStatus.Cancelled:
                    var by = (await db.Set<TripCancellationQuote>().FindAsync([trip.CancellationQuoteId], ct))?.ActorId;
                    foreach (var party in new[] { trip.RiderId, trip.CaptainId })
                        if (party != by) Tell(party, "أُلغيت الرحلة", "أُلغيت رحلتك الحالية. التفاصيل في سجل الرحلات.",
                            "Trip cancelled", "Your current trip was cancelled. See your trips for details.");
                    break;
            }
        }
        if (pending.Count == 0) return;
        var ids = pending.Select(p => p.Recipient).Distinct().ToArray();
        var people = await db.Set<UserAccount>().AsNoTracking().Where(a => ids.Contains(a.Id) && a.Status == "active")
            .Select(a => new { a.Id, a.Language, a.PushEnabled }).ToDictionaryAsync(a => a.Id, ct);
        var store = new SupportNoticeStore(db);
        foreach (var p in pending)
        {
            if (!people.TryGetValue(p.Recipient, out var person)) continue;
            // An offer lives for seconds and is shown by the app itself, so only push needs it.
            if (p.Kind == RecipientNotice.OfferKind && !person.PushEnabled) continue;
            var english = person.Language == "en";
            store.Stage(new RecipientNotice(p.Recipient, english ? p.EnglishTitle : p.Title, english ? p.EnglishBody : p.Body,
                p.Kind, p.At, p.Trip, "trip"), person.PushEnabled);
        }
    }
}
