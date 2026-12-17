using Nuqla.Domain.Support;

namespace Nuqla.Application.Support;

public enum SupportNoticeKind { StaffReply, TicketClosed }

public sealed record SupportNoticePreferences(string Language, bool PushEnabled);

/// <summary>Read authoritative account preferences and stage inbox plus optional push
/// request in the caller's existing transaction. Never commit independently.</summary>
public interface ISupportNoticeStore
{
    Task<SupportNoticePreferences?> GetActivePreferencesAsync(Guid recipientId, CancellationToken ct);
    void Stage(RecipientNotice notice, bool requestPush);
    /// <summary>Support staff whose queue will show this new ticket.</summary>
    Task<IReadOnlyList<Guid>> GetTicketStaffAsync(SupportTicket ticket, CancellationToken ct);
}

public sealed class SupportNoticePublisher(ISupportNoticeStore store)
{
    /// <summary>A ticket about safety cannot wait until somebody opens the queue.</summary>
    public async Task StageUrgentAsync(SupportTicket ticket, DateTimeOffset now, CancellationToken ct)
    {
        if (ticket.Category != SupportTicket.SafetyCategory) return;
        foreach (var person in await store.GetTicketStaffAsync(ticket, ct))
            if (await store.GetActivePreferencesAsync(person, ct) is { } p)
                store.Stage(p.Language == "en"
                    ? new RecipientNotice(person, "Urgent support ticket", "A safety ticket is waiting in the support queue.", "support", now, ticket.Id, "ticket")
                    : new RecipientNotice(person, "تذكرة دعم عاجلة", "تذكرة عن السلامة تنتظر في قائمة الدعم.", "support", now, ticket.Id, "ticket"), p.PushEnabled);
    }

    public async Task StageAsync(SupportTicket ticket, SupportNoticeKind kind,
        DateTimeOffset now, CancellationToken ct)
    {
        var preferences = await store.GetActivePreferencesAsync(ticket.RequesterId, ct);
        if (preferences is null) return;
        var english = preferences.Language == "en";
        var (title, body) = (kind, english) switch
        {
            (SupportNoticeKind.StaffReply, true) => ("Support reply", "A support agent replied to your ticket."),
            (SupportNoticeKind.TicketClosed, true) => ("Ticket closed", "Your support ticket has been closed."),
            (SupportNoticeKind.StaffReply, false) => ("رد الدعم", "رد موظف الدعم على تذكرتك."),
            (SupportNoticeKind.TicketClosed, false) => ("إغلاق التذكرة", "تم إغلاق تذكرة الدعم الخاصة بك."),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        // No ticket body, staff identifier, location or other sensitive text in push payload.
        var notice = new RecipientNotice(ticket.RequesterId, title, body, "support",
            now, ticket.Id, "ticket");
        store.Stage(notice, preferences.PushEnabled);
    }
}
