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
    private sealed record SupportOperation(string Id);

    // Registration preflight only; this does not certify production readiness.
    // Validate the entire selection before adding a route.
    public static void MapSupportOperations(this IEndpointRouteBuilder app, params string[] operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        var selected = operations.ToArray();
        if (selected.Distinct(StringComparer.Ordinal).Count() != selected.Length)
            throw new ArgumentException("Duplicate support operation.", nameof(operations));
        var services = app.ServiceProvider.GetRequiredService<IServiceProviderIsService>();
        var existing = app.DataSources.SelectMany(x => x.Endpoints)
            .Select(x => x.Metadata.GetMetadata<SupportOperation>()?.Id)
            .Where(x => x is not null).ToHashSet(StringComparer.Ordinal);
        foreach (var operation in selected)
        {
            var required = operation switch
            {
                "createTicket" => typeof(SupportTicketService),
                "listTickets" => typeof(SupportTicketService),
                "getTicket" => typeof(SupportTicketService),
                "updateTicket" => typeof(SupportTicketService),
                "addTicketMessage" => typeof(SupportTicketService),
                "closeTicket" => typeof(SupportTicketService),
                "listNotifications" => typeof(NoticeInboxService),
                "readNotification" => typeof(NoticeInboxService),
                "getSupportSummary" => typeof(SupportInformationService),
                "getSupportContact" => typeof(SupportInformationService),
                "previewNotification" => typeof(NoticeBroadcastService),
                "sendNotification" => typeof(NoticeBroadcastService),
                "createAttachmentUpload" => typeof(AttachmentUploadService),
                "completeAttachmentUpload" => typeof(AttachmentUploadService),
                "getAttachmentUploadState" => typeof(AttachmentUploadService),
                "getAttachmentAccess" => typeof(AttachmentUploadService),
                _ => throw new ArgumentException("Unknown support operation.", nameof(operations))
            };
            if (existing.Contains(operation))
                throw new InvalidOperationException($"Support operation already mapped: {operation}.");
            if (!services.IsService(required))
                throw new InvalidOperationException($"Support operation requires {required.Name}: {operation}.");
        }
        foreach (var operation in selected) MapOne(app, operation);
    }

    public static void MapSupport(this IEndpointRouteBuilder app) =>
        app.MapSupportOperations("createTicket", "listTickets", "getTicket", "updateTicket", "addTicketMessage", "closeTicket", "listNotifications", "readNotification");

    public static void MapSupportInformation(this IEndpointRouteBuilder app) =>
        app.MapSupportOperations("getSupportSummary", "getSupportContact");

    public static void MapSupportBroadcast(this IEndpointRouteBuilder app) =>
        app.MapSupportOperations("previewNotification", "sendNotification");

    public static void MapSupportAttachments(this IEndpointRouteBuilder app) =>
        app.MapSupportOperations("createAttachmentUpload", "completeAttachmentUpload", "getAttachmentUploadState", "getAttachmentAccess");

    private static void MapOne(IEndpointRouteBuilder app, string operation)
    {
        switch (operation)
        {
            case "createTicket":
                app.MapPost("/api/v1/tickets", async (JsonElement body, HttpContext c,
                    SupportTicketService s, CancellationToken ct) =>
                    Versioned(c, await s.CreateAsync(Actor(c), RequestContracts.Decode<TicketInput>(body),
                        Key(c), ct))).ForOperation("createTicket").WithMetadata(new SupportOperation(operation));
                break;
            case "listTickets":
                app.MapGet("/api/v1/tickets", async (HttpContext c, SupportTicketService s,
                    string? cursor, int? limit, string? status, Guid? requesterId, CancellationToken ct) =>
                    Results.Ok(await s.ListAsync(Actor(c), cursor, limit ?? 25, ct, status, requesterId))).ForOperation("listTickets").WithMetadata(new SupportOperation(operation));
                break;
            case "getTicket":
                app.MapGet("/api/v1/tickets/{id:guid}", async (Guid id, HttpContext c,
                    SupportTicketService s, CancellationToken ct) =>
                    Versioned(c, await s.GetAsync(Actor(c), id, ct))).ForOperation("getTicket").WithMetadata(new SupportOperation(operation));
                break;
            case "updateTicket":
                app.MapPut("/api/v1/tickets/{id:guid}", async (Guid id, JsonElement body, HttpContext c,
                    SupportTicketService s, CancellationToken ct) =>
                    Versioned(c, await s.UpdateAsync(Actor(c), id, RequestContracts.Decode<TicketUpdate>(body),
                        c.Version(), ct))).ForOperation("updateTicket").WithMetadata(new SupportOperation(operation));
                break;
            case "addTicketMessage":
                app.MapPost("/api/v1/tickets/{id:guid}/messages", async (Guid id, JsonElement body,
                    HttpContext c, SupportTicketService s, CancellationToken ct) =>
                    Results.Ok(await s.AddMessageAsync(Actor(c), id,
                        RequestContracts.Decode<MessageInput>(body), Key(c), ct))).ForOperation("addTicketMessage").WithMetadata(new SupportOperation(operation));
                break;
            case "closeTicket":
                app.MapPost("/api/v1/tickets/{id:guid}/close", async (Guid id, JsonElement body,
                    HttpContext c, SupportTicketService s, CancellationToken ct) =>
                    Versioned(c, await s.CloseAsync(Actor(c), id, RequestContracts.Decode<Reason>(body),
                        c.Version(), Key(c), ct))).ForOperation("closeTicket").WithMetadata(new SupportOperation(operation));
                break;
            case "listNotifications":
                app.MapGet("/api/v1/notifications", async (HttpContext c, NoticeInboxService s,
                    string? cursor, int? limit, CancellationToken ct) =>
                {
                    c.Response.Headers.CacheControl = "private, no-store";
                    return Results.Ok(await s.ListAsync(Actor(c), cursor, limit ?? 25, ct));
                }).ForOperation("listNotifications").WithMetadata(new SupportOperation(operation));
                break;
            case "readNotification":
                app.MapPost("/api/v1/notifications/{id:guid}/read", async (Guid id, HttpContext c,
                    NoticeInboxService s, CancellationToken ct) =>
                {
                    c.Response.Headers.CacheControl = "private, no-store";
                    await s.MarkReadAsync(Actor(c), id, ct);
                    return Results.NoContent();
                }).ForOperation("readNotification").WithMetadata(new SupportOperation(operation));
                break;
            case "getSupportSummary":
                app.MapGet("/api/v1/tickets/summary", async (HttpContext c, SupportInformationService s, CancellationToken ct) =>
                    Results.Ok(await s.SummaryAsync(Actor(c), ct))).ForOperation("getSupportSummary").WithMetadata(new SupportOperation(operation));
                break;
            case "getSupportContact":
                app.MapGet("/api/v1/support/contact", async (HttpContext c, SupportInformationService s, CancellationToken ct) =>
                    Results.Ok(await s.ContactAsync(Actor(c), ct))).ForOperation("getSupportContact").WithMetadata(new SupportOperation(operation));
                break;
            case "previewNotification":
                app.MapPost("/api/v1/notifications/preview", async (JsonElement body, HttpContext c,
                    NoticeBroadcastService s, CancellationToken ct) =>
                    Results.Ok(await s.PreviewAsync(Actor(c), RequestContracts.Decode<NoticeInput>(body), ct)))
                    .ForOperation("previewNotification").WithMetadata(new SupportOperation(operation));
                break;
            case "sendNotification":
                app.MapPost("/api/v1/notifications", async (JsonElement body, HttpContext c,
                    NoticeBroadcastService s, CancellationToken ct) =>
                    Results.Ok(await s.ConfirmAsync(Actor(c), RequestContracts.Decode<NoticeConfirmation>(body), Key(c), ct)))
                    .ForOperation("sendNotification").WithMetadata(new SupportOperation(operation));
                break;
            case "createAttachmentUpload":
                app.MapPost("/api/v1/attachments/uploads", async (JsonElement body, HttpContext c,
                    AttachmentUploadService s, CancellationToken ct) =>
                    Results.Ok(await s.CreateAsync(Actor(c), RequestContracts.Decode<FileUploadRequest>(body), Key(c), ct)))
                    .ForOperation("createAttachmentUpload").WithMetadata(new SupportOperation(operation));
                break;
            case "completeAttachmentUpload":
                app.MapPost("/api/v1/attachments/uploads/{id:guid}/complete", async (Guid id, HttpContext c,
                    AttachmentUploadService s, CancellationToken ct) =>
                    Results.Ok(await s.CompleteAsync(Actor(c), id, Key(c), ct)))
                    .ForOperation("completeAttachmentUpload").WithMetadata(new SupportOperation(operation));
                break;
            case "getAttachmentUploadState":
                app.MapGet("/api/v1/attachments/uploads/{id:guid}", async (Guid id, HttpContext c,
                    AttachmentUploadService s, CancellationToken ct) =>
                    Results.Ok(await s.GetStateAsync(Actor(c), id, ct)))
                    .ForOperation("getAttachmentUploadState").WithMetadata(new SupportOperation(operation));
                break;
            case "getAttachmentAccess":
                app.MapGet("/api/v1/attachments/{id:guid}/access", async (Guid id, HttpContext c,
                    AttachmentUploadService s, CancellationToken ct) =>
                    Results.Ok(await s.GetAccessAsync(Actor(c), id, ct)))
                    .ForOperation("getAttachmentAccess").WithMetadata(new SupportOperation(operation));
                break;
        }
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
