using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Support;

namespace Nuqla.Infrastructure.Fleet;

/// <summary>A category that stops, returns or gets new rules decides whether its captains receive requests.
/// Each of them hears of it in the same transaction, instead of finding themselves off duty.</summary>
internal static class CategoryChangeNotices
{
    public const string Paused = "category.paused", Resumed = "category.resumed", Review = "category.review";

    /// <param name="kept">Captains whose vehicle keeps its approval.</param>
    /// <param name="losing">Captains whose vehicle returns to the staff for a new review.</param>
    public static async Task StageAsync(NuqlaDbContext db, bool wasEnabled, bool enabled, string name,
        IQueryable<RegisteredVehicle> kept, IQueryable<RegisteredVehicle> losing, DateTimeOffset now, CancellationToken ct)
    {
        if (wasEnabled != enabled) await TellAsync(db, kept, enabled ? Resumed : Paused, name, now, ct);
        await TellAsync(db, losing, Review, name, now, ct);
    }

    private static async Task TellAsync(NuqlaDbContext db, IQueryable<RegisteredVehicle> vehicles, string kind, string name,
        DateTimeOffset now, CancellationToken ct)
    {
        var people = await db.Set<UserAccount>().AsNoTracking()
            .Where(a => a.Role == "captain" && a.Status == "active" && vehicles.Any(v => v.CaptainId == a.Id))
            .Select(a => new { a.Id, a.Language, a.PushEnabled }).ToListAsync(ct);
        var store = new SupportNoticeStore(db);
        foreach (var p in people)
        {
            var (title, body) = (kind, p.Language == "en") switch
            {
                (Paused, true) => ("Your category is paused", $"\"{name}\" receives no requests for now. We will tell you when it returns."),
                (Paused, false) => ("توقفت فئة مركبتك مؤقتًا", $"لن تصلك طلبات فئة «{name}» الآن، وسنخبرك عند عودتها."),
                (Resumed, true) => ("Your category is back", $"\"{name}\" receives requests again. Start work to get them."),
                (Resumed, false) => ("عادت فئة مركبتك", $"عادت فئة «{name}» إلى العمل. اضغط بدء العمل لتصلك الطلبات."),
                (_, true) => ("Your vehicle needs a new review", $"The rules of \"{name}\" changed. You receive no requests until your vehicle is approved again."),
                _ => ("مركبتك تحتاج مراجعة جديدة", $"تغيرت شروط فئة «{name}». لن تصلك طلبات حتى تعتمد الإدارة مركبتك من جديد."),
            };
            store.Stage(new RecipientNotice(p.Id, title, body, kind, now), p.PushEnabled);
        }
    }
}
