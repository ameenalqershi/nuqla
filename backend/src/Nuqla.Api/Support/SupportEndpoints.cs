using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;

namespace Nuqla.Api.Support;

/// <summary>Activation is coordinated with persistence, policy and contract manifest.
/// These endpoints must not be registered before all required dependencies are ready.</summary>
public static class SupportEndpoints
{
    public static void MapSupport(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/tickets", async (JsonElement body, HttpContext c,
            SupportTicketService s, CancellationToken ct) =>
            Versioned(c, await s.CreateAsync(Actor(c), RequestContracts.Decode<TicketInput>(body),
                Key(c), ct))).ForOperation("createTicket");

        app.MapGet("/api/v1/tickets", async (HttpContext c, SupportTicketService s,
            string? cursor, int? limit, CancellationToken ct) =>
            Results.Ok(await s.ListAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listTickets");

        app.MapGet("/api/v1/tickets/{id:guid}", async (Guid id, HttpContext c,
            SupportTicketService s, CancellationToken ct) =>
            Versioned(c, await s.GetAsync(Actor(c), id, ct))).ForOperation("getTicket");

        app.MapPut("/api/v1/tickets/{id:guid}", async (Guid id, JsonElement body, HttpContext c,
            SupportTicketService s, CancellationToken ct) =>
            Versioned(c, await s.UpdateAsync(Actor(c), id, RequestContracts.Decode<TicketUpdate>(body),
                c.Version(), ct))).ForOperation("updateTicket");

        app.MapPost("/api/v1/tickets/{id:guid}/messages", async (Guid id, JsonElement body,
            HttpContext c, SupportTicketService s, CancellationToken ct) =>
            Results.Ok(await s.AddMessageAsync(Actor(c), id,
                RequestContracts.Decode<MessageInput>(body), Key(c), ct))).ForOperation("addTicketMessage");

        app.MapPost("/api/v1/tickets/{id:guid}/close", async (Guid id, JsonElement body,
            HttpContext c, SupportTicketService s, CancellationToken ct) =>
            Versioned(c, await s.CloseAsync(Actor(c), id, RequestContracts.Decode<Reason>(body),
                c.Version(), Key(c), ct))).ForOperation("closeTicket");

        app.MapGet("/api/v1/notifications", async (HttpContext c, NoticeInboxService s,
            string? cursor, int? limit, CancellationToken ct) =>
            Results.Ok(await s.ListAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listNotifications");

        app.MapPost("/api/v1/notifications/{id:guid}/read", async (Guid id, HttpContext c,
            NoticeInboxService s, CancellationToken ct) =>
        {
            await s.MarkReadAsync(Actor(c), id, ct);
            return Results.NoContent();
        }).ForOperation("readNotification");
    }

    // Explicit support contact and reporting-calendar configuration required.
    public static void MapSupportInformation(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/tickets/summary", async (HttpContext c, SupportInformationService s, CancellationToken ct) =>
            Results.Ok(await s.SummaryAsync(Actor(c), ct))).ForOperation("getSupportSummary");
        app.MapGet("/api/v1/support/contact", (HttpContext c, SupportInformationService s) =>
            Results.Ok(s.Contact(Actor(c)))).ForOperation("getSupportContact");
    }

    // Broadcast requires scoped audience authority and a qualified dispatch consumer.
    public static void MapSupportBroadcast(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/notifications/preview", async (JsonElement body, HttpContext c,
            NoticeBroadcastService s, CancellationToken ct) =>
            Results.Ok(await s.PreviewAsync(Actor(c), RequestContracts.Decode<NoticeInput>(body), ct)))
            .ForOperation("previewNotification");
        app.MapPost("/api/v1/notifications", async (JsonElement body, HttpContext c,
            NoticeBroadcastService s, CancellationToken ct) =>
            Results.Ok(await s.ConfirmAsync(Actor(c), RequestContracts.Decode<NoticeConfirmation>(body), Key(c), ct)))
            .ForOperation("sendNotification");
    }

    // Separate activation gate: storage provider and scan consumer must be qualified first.
    public static void MapSupportAttachments(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/attachments/uploads", async (JsonElement body, HttpContext c,
            AttachmentUploadService s, CancellationToken ct) =>
            Results.Ok(await s.CreateAsync(Actor(c), RequestContracts.Decode<FileUploadRequest>(body), Key(c), ct)))
            .ForOperation("createAttachmentUpload");
        app.MapPost("/api/v1/attachments/uploads/{id:guid}/complete", async (Guid id, HttpContext c,
            AttachmentUploadService s, CancellationToken ct) =>
            Results.Ok(await s.CompleteAsync(Actor(c), id, Key(c), ct)))
            .ForOperation("completeAttachmentUpload");
        app.MapGet("/api/v1/attachments/uploads/{id:guid}", async (Guid id, HttpContext c,
            AttachmentUploadService s, CancellationToken ct) =>
            Results.Ok(await s.GetStateAsync(Actor(c), id, ct)))
            .ForOperation("getAttachmentUploadState");
        app.MapGet("/api/v1/attachments/{id:guid}/access", async (Guid id, HttpContext c,
            AttachmentUploadService s, CancellationToken ct) =>
            Results.Ok(await s.GetAccessAsync(Actor(c), id, ct)))
            .ForOperation("getAttachmentAccess");
    }

    private static AuthenticatedActor Actor(HttpContext c) => new(c.ActorId(),
        Guid.Parse(c.User.FindFirstValue("sid")!), c.User.FindFirstValue(ClaimTypes.Role)!,
        c.User.FindAll("permission").Select(x => x.Value).ToArray());
    private static string Key(HttpContext c) => c.Request.Headers["Idempotency-Key"].ToString();
    private static IResult Versioned(HttpContext c, Ticket ticket)
    {
        c.Response.Headers.ETag = $"\"{ticket.Version}\"";
        return Results.Ok(ticket);
    }
}
