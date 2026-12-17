using Nuqla.Domain.Finance;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Support;

namespace Nuqla.Infrastructure.Finance;

/// <summary>Tells the captain, in the same transaction, that a settlement is ready or closed.
/// The amount is only shown inside the app, never on a locked phone.</summary>
internal sealed class SettlementNotice(NuqlaDbContext db)
{
    public Task ApprovedAsync(CashSettlementDraft draft, DateTimeOffset now, CancellationToken ct) => draft.DueMinor < 0
        ? StageAsync(draft, "لك مبلغ مستحق", "اعتُمدت تسوية أسبوعك. افتح التسويات لمعرفة المبلغ.", "You have a payment due", "Your weekly settlement was approved. Open settlements to see the amount.", now, ct)
        : StageAsync(draft, "تسوية جاهزة للسداد", "اعتُمدت تسوية أسبوعك. افتح التسويات لمعرفة المبلغ وطرق السداد.", "Settlement ready", "Your weekly settlement was approved. Open settlements to see the amount and how to pay.", now, ct);

    public Task PaidAsync(CashSettlementDraft draft, DateTimeOffset now, CancellationToken ct) =>
        StageAsync(draft, "سُجّل سداد التسوية", "أُغلقت تسوية أسبوعك. تجد رقم المرجع في التسويات.", "Settlement closed", "Your weekly settlement was recorded as paid. The reference is in settlements.", now, ct);

    private async Task StageAsync(CashSettlementDraft draft, string title, string body, string englishTitle, string englishBody, DateTimeOffset now, CancellationToken ct)
    {
        var store = new SupportNoticeStore(db);
        if (await store.GetActivePreferencesAsync(draft.CaptainId, ct) is { } p)
            store.Stage(new RecipientNotice(draft.CaptainId, p.Language == "en" ? englishTitle : title, p.Language == "en" ? englishBody : body,
                "settlement", now, draft.Id, "settlement"), p.PushEnabled);
    }
}
