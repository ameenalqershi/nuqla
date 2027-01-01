using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Support;
using DomainMessage = Nuqla.Domain.Support.TicketMessage;
using WireMessage = Nuqla.Contracts.V1.TicketMessage;

namespace Nuqla.Application.Support;

public sealed class SupportTicketService(ISupportRepository repository, ISupportResourcePolicy policy,
    IIdempotentCommand commands, TimeProvider clock, SupportNoticePublisher notices, IUnitOfWork work,
    ISupportTicketFacts? facts = null)
{
    public async Task<Ticket> CreateAsync(AuthenticatedActor actor, TicketInput request,
        string key, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.Role is not ("rider" or "captain"))
            throw AppFault.Forbidden();
        if (request.TripId is { } trip && !await policy.CanLinkTripAsync(actor, trip, ct))
            throw AppFault.Missing();
        await AuthorizeAttachments(actor, request.AttachmentIds, ct);
        return await commands.ExecuteAsync(actor.Id, "createTicket", key, request,
            "support-owner:" + actor.Id, async () =>
        {
            if (request.TripId is { } linked && !await policy.CanLinkTripAsync(actor, linked, ct))
                throw AppFault.Missing();
            var verified = await AuthorizeAttachments(actor, request.AttachmentIds, ct);
            var ticket = Mutate(() => new SupportTicket(actor.Id,
                actor.Role == "rider" ? TicketRequesterRole.Rider : TicketRequesterRole.Captain,
                request.Subject, request.Category, request.Message, clock.GetUtcNow(),
                request.TripId, verified.Select(x => x.Id)));
            await policy.LinkAttachmentsAsync(actor, ticket.Id, verified.Select(a => a.Id).ToArray(), ct);
            repository.AddTicket(ticket);
            await notices.StageUrgentAsync(ticket, clock.GetUtcNow(), ct);
            return await MapAsync(actor, ticket, [MapMessage(ticket.Messages[0], verified)], ct);
        }, ct);
    }

    public async Task<TicketPage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct, string? status = null, Guid? requesterId = null)
    {
        if (actor.Id == Guid.Empty || actor.Role is not ("rider" or "captain" or "control") ||
            (actor.Role == "control" && !actor.Permissions.Contains("eng-02.listTickets", StringComparer.Ordinal)))
            throw AppFault.Forbidden();
        if (limit is < 1 or > 100) throw AppFault.Invalid("حد الصفحة غير صالح");
        TicketStatus? filter = status switch
        {
            null => null, "open" => TicketStatus.Open, "inProgress" => TicketStatus.InProgress,
            "closed" => TicketStatus.Closed, _ => throw AppFault.Invalid("حالة التذكرة غير صالحة")
        };
        if (requesterId == Guid.Empty) throw AppFault.Invalid("معرف صاحب التذكرة غير صحيح");
        // Only staff may look at one person; everybody else already sees their own only.
        if (requesterId is { } wanted && actor.Role != "control" && wanted != actor.Id) throw AppFault.Forbidden();
        Guid? after = null;
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var parsed) || parsed == Guid.Empty)
                throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            after = parsed;
        }
        TicketRequesterRole? role = actor.Role switch
        {
            "rider" => TicketRequesterRole.Rider,
            "captain" => TicketRequesterRole.Captain,
            _ => null
        };
        var rows = await repository.ListTicketsAsync(actor.Id, role, after, limit + 1, ct, filter, requesterId);
        var items = new List<Ticket>();
        foreach (var ticket in rows.Take(limit))
        {
            // Do not expose a partial page if the repository or policy has denied scope.
            if (role is { } r ? ticket.RequesterId != actor.Id || ticket.RequesterRole != r
                : !await policy.CanAccessTicketAsync(actor, ticket, "listTickets", ct))
                throw AppFault.Forbidden();
            items.Add(await MapAsync(actor, ticket, "listTickets", ct));
        }
        return new TicketPage(items, rows.Count > limit ? rows[limit - 1].Id.ToString("N") : null);
    }

    public async Task<Ticket> GetAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        var ticket = await AuthorizedTicket(actor, id, "getTicket", false, ct);
        return await MapAsync(actor, ticket, "getTicket", ct);
    }

    public async Task<WireMessage> AddMessageAsync(AuthenticatedActor actor, Guid id,
        MessageInput request, string key, CancellationToken ct)
    {
        await AuthorizedTicket(actor, id, "addTicketMessage", false, ct);
        await AuthorizeAttachments(actor, request.AttachmentIds, ct);
        return await commands.ExecuteAsync(actor.Id, "addTicketMessage", key, new { id, request },
            "ticket:" + id, async () =>
        {
            var ticket = await AuthorizedTicket(actor, id, "addTicketMessage", false, ct, forUpdate: true);
            var verified = await AuthorizeAttachments(actor, request.AttachmentIds, ct);
            var now = After(ticket);
            Mutate(() =>
            {
                ticket.AddMessage(actor.Id, actor.Role == "control", request.Body,
                    now, ticket.Version, verified.Select(x => x.Id));
                return true;
            });
            await policy.LinkAttachmentsAsync(actor, ticket.Id, verified.Select(a => a.Id).ToArray(), ct);
            if (actor.Role == "control")
                await notices.StageAsync(ticket, SupportNoticeKind.StaffReply, now, ct);
            return MapMessage(ticket.Messages[^1], verified);
        }, ct);
    }

    public async Task<Ticket> CloseAsync(AuthenticatedActor actor, Guid id, Reason request,
        long version, string key, CancellationToken ct)
    {
        await AuthorizedTicket(actor, id, "closeTicket", true, ct);
        if (string.IsNullOrWhiteSpace(request.ReasonCode)) throw AppFault.Invalid("سبب الإغلاق مطلوب");
        return await commands.ExecuteAsync(actor.Id, "closeTicket", key, new { id, request, version },
            "ticket:" + id, async () =>
        {
            var ticket = await AuthorizedTicket(actor, id, "closeTicket", true, ct, forUpdate: true);
            if (ticket.Version != version) throw AppFault.Version();
            var reason = string.IsNullOrWhiteSpace(request.Notes) ? request.ReasonCode :
                request.ReasonCode + ": " + request.Notes;
            var now = After(ticket);
            Mutate(() =>
            {
                ticket.Close(actor.Id, true, reason, version, now);
                return true;
            });
            await notices.StageAsync(ticket, SupportNoticeKind.TicketClosed, now, ct);
            return await MapAsync(actor, ticket, "closeTicket", ct);
        }, ct);
    }

    public async Task<Ticket> UpdateAsync(AuthenticatedActor actor, Guid id, TicketUpdate request,
        long version, CancellationToken ct)
    {
        var status = request.Status switch
        {
            "open" => TicketStatus.Open, "inProgress" => TicketStatus.InProgress,
            "closed" => TicketStatus.Closed, _ => throw AppFault.Invalid("حالة التذكرة غير صالحة")
        };
        await AuthorizedTicket(actor, id, "updateTicket", true, ct);
        await using var tx = await work.BeginAsync("ticket:" + id, ct);
        var ticket = await AuthorizedTicket(actor, id, "updateTicket", true, ct, forUpdate: true);
        if (ticket.Version != version) throw AppFault.Version();
        var target = status == TicketStatus.Open ? null : request.AssignedStaffId ?? ticket.AssignedStaffId;
        if (status == TicketStatus.Open && request.AssignedStaffId is not null)
            throw AppFault.Invalid("التذكرة المفتوحة لا تعين لموظف");
        if (target != ticket.AssignedStaffId && !await policy.CanChangeAssignmentAsync(actor, ticket, target, ct))
            throw AppFault.Forbidden();
        if (status == TicketStatus.Closed && (!actor.Permissions.Contains("eng-02.closeTicket", StringComparer.Ordinal) ||
            !await policy.CanAccessTicketAsync(actor, ticket, "closeTicket", ct)))
            throw AppFault.Forbidden();
        if (request.Message is not null && (!actor.Permissions.Contains("eng-02.addTicketMessage", StringComparer.Ordinal) ||
            !await policy.CanAccessTicketAsync(actor, ticket, "addTicketMessage", ct)))
            throw AppFault.Forbidden();
        var verified = await AuthorizeAttachments(actor, request.AttachmentIds, ct);
        var previous = await MapAsync(actor, ticket, "updateTicket", ct);
        var now = After(ticket);
        Mutate(() => { ticket.Update(actor.Id, true, status, target, request.Message, now, version,
            verified.Select(a => a.Id)); return true; });
        await policy.LinkAttachmentsAsync(actor, id, verified.Select(a => a.Id).ToArray(), ct);
        if (status == TicketStatus.Closed)
            await notices.StageAsync(ticket, SupportNoticeKind.TicketClosed, now, ct);
        else if (request.Message is not null)
            await notices.StageAsync(ticket, SupportNoticeKind.StaffReply, now, ct);
        var messages = request.Message is null ? previous.Messages :
            previous.Messages.Concat([MapMessage(ticket.Messages[^1], verified)]).ToArray();
        // The response is limited to the previously authorized ticket snapshot plus
        // this mutation; reassignment cannot grant subsequent reads to the old assignee.
        var result = await MapAsync(actor, ticket, messages, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private async Task<SupportTicket> AuthorizedTicket(AuthenticatedActor actor, Guid id,
        string operation, bool controlOnly, CancellationToken ct, bool forUpdate = false)
    {
        var control = actor.Role == "control";
        if (actor.Id == Guid.Empty || (controlOnly && !control) ||
            actor.Role is not ("rider" or "captain" or "control") ||
            (control && !actor.Permissions.Contains("eng-02." + operation, StringComparer.Ordinal)))
            throw AppFault.Forbidden();
        var ticket = await repository.GetTicketAsync(id, forUpdate, ct);
        if (ticket is null || (!control && (ticket.RequesterId != actor.Id ||
            (actor.Role == "rider") != (ticket.RequesterRole == TicketRequesterRole.Rider))) ||
            (control && !await policy.CanAccessTicketAsync(actor, ticket, operation, ct)))
            throw AppFault.Missing();
        return ticket;
    }

    private async Task<IReadOnlyList<Attachment>> AuthorizeAttachments(AuthenticatedActor actor,
        IReadOnlyList<Guid>? ids, CancellationToken ct)
    {
        if (ids is null || ids.Count == 0) return [];
        if (ids.Count > 20 || ids.Any(x => x == Guid.Empty) || ids.Distinct().Count() != ids.Count)
            throw AppFault.Invalid("معرفات المرفقات غير صالحة");
        var result = await policy.AuthorizeAttachmentsAsync(actor, ids, ct);
        if (result.Count != ids.Count || !result.Select(x => x.Id).ToHashSet().SetEquals(ids))
            throw AppFault.Missing();
        return result;
    }

    private async Task<Ticket> MapAsync(AuthenticatedActor actor, SupportTicket ticket, string operation, CancellationToken ct)
    {
        var messages = new List<WireMessage>();
        foreach (var message in ticket.Messages)
        {
            IReadOnlyList<Attachment> attachments = message.AttachmentIds.Count == 0 ? [] :
                await policy.ReadTicketAttachmentsAsync(actor, ticket, message.AttachmentIds, operation, ct);
            if (attachments.Count != message.AttachmentIds.Count ||
                !attachments.Select(x => x.Id).ToHashSet().SetEquals(message.AttachmentIds))
                throw AppFault.Missing();
            messages.Add(MapMessage(message, attachments));
        }
        return await MapAsync(actor, ticket, messages, ct);
    }

    private async Task<Ticket> MapAsync(AuthenticatedActor actor, SupportTicket ticket,
        IReadOnlyList<WireMessage> messages, CancellationToken ct)
    {
        var known = facts is null ? null : await facts.ReadAsync(actor, ticket, ct);
        return Map(ticket, messages) with
        {
            RequesterDisplayName = known?.RequesterName, AssignedStaffName = known?.StaffName, TripReference = known?.TripReference
        };
    }

    private static WireMessage MapMessage(DomainMessage m, IReadOnlyList<Attachment> attachments) =>
        new(m.Id, m.SenderId, m.Body, m.CreatedAt, attachments);

    private static Ticket Map(SupportTicket t, IReadOnlyList<WireMessage> messages) =>
        new(t.Id, t.Subject, t.Status switch
        {
            TicketStatus.Open => "open",
            TicketStatus.InProgress => "inProgress",
            TicketStatus.Closed => "closed",
            _ => throw new InvalidOperationException("Unknown ticket state")
        }, t.Category, messages, t.Version, "T-" + t.Id.ToString("N")[..8].ToUpperInvariant(), t.CreatedAt, t.AssignedStaffId, t.TripId,
            t.Category == SupportTicket.SafetyCategory ? "urgent" : "normal");

    /// <summary>A server whose clock is behind the one that wrote the last change dates this change at that one, never before it.</summary>
    private DateTimeOffset After(SupportTicket ticket)
    {
        var now = clock.GetUtcNow();
        return now < ticket.ChangedAt ? ticket.ChangedAt : now;
    }

    private static T Mutate<T>(Func<T> execute)
    {
        try { return execute(); }
        catch (ArgumentException) { throw AppFault.Invalid("بيانات التذكرة غير صالحة"); }
        catch (UnauthorizedAccessException) { throw AppFault.Forbidden(); }
        catch (InvalidOperationException ex) when (ex.Message == "version_conflict") { throw AppFault.Version(); }
        catch (InvalidOperationException ex) when (ex.Message == "state_conflict")
        { throw new AppFault(409, "state_conflict", "حالة التذكرة لا تسمح بهذا الإجراء"); }
    }
}
