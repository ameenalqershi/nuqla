using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Support;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Round two, support and safety state: a closed ticket cannot be closed or written to again, a
/// resolved incident cannot be decided again, and one rider cannot read another rider's ticket or upload.
/// Each refusal is shown to leave every business table unchanged (CHost.Unchanged).</summary>
public sealed class C2SupportStateTests
{
    private static readonly HttpMethod Post = HttpMethod.Post, Put = HttpMethod.Put, Get = HttpMethod.Get;

    [PostgresFact]
    public async Task A_closed_ticket_cannot_be_closed_again_or_written_to()
    {
        await using var h = await CHost.StartAsync("c2ticket");
        var ticket = await h.Ok(Post, "/tickets", "rider", new { subject = "Lost item", category = "trip", message = "A bag was left in the car" });
        var id = ticket.GetProperty("id").GetString()!;
        var closed = await h.Ok(Post, "/tickets/" + id + "/close", "owner", new { reasonCode = "resolved" }, ticket.GetProperty("version").GetInt64());
        Assert.Equal("closed", closed.GetProperty("status").GetString());
        var version = closed.GetProperty("version").GetInt64();
        await using (var db = h.Context())
            Assert.Equal(TicketStatus.Closed, (await db.Set<SupportTicket>().AsNoTracking().SingleAsync()).Status);

        await h.Unchanged(async () =>
        {
            // Closing again, with the current or the old version.
            var (status, text) = await h.Send(Post, "/tickets/" + id + "/close", "owner", new { reasonCode = "resolved" }, version);
            Assert.True(status == 409, $"second close: {status} {text}");
            await h.Expect(412, Post, "/tickets/" + id + "/close", "owner", new { reasonCode = "resolved" }, version - 1);
            // Writing to it, as the rider or as staff.
            (status, text) = await h.Send(Post, "/tickets/" + id + "/messages", "rider", new { body = "Any news?" });
            Assert.True(status == 409, $"rider message on closed ticket: {status} {text}");
            (status, text) = await h.Send(Post, "/tickets/" + id + "/messages", "owner", new { body = "Reply" });
            Assert.True(status == 409, $"staff message on closed ticket: {status} {text}");
            // Another rider can neither read it nor write to it.
            await h.Expect(404, Get, "/tickets/" + id, "other");
            await h.Expect(404, Post, "/tickets/" + id + "/messages", "other", new { body = "Not mine" });
        });
        await using (var db = h.Context())
        {
            Assert.Equal(TicketStatus.Closed, (await db.Set<SupportTicket>().AsNoTracking().SingleAsync()).Status);
        }
    }

    [PostgresFact]
    public async Task A_rider_cannot_read_another_riders_ticket_or_upload()
    {
        await using var h = await CHost.StartAsync("c2upload");
        var ticket = await h.Ok(Post, "/tickets", "rider", new { subject = "Receipt", category = "payment", message = "Please resend" });
        var id = ticket.GetProperty("id").GetString()!;
        var upload = await h.Ok(Post, "/attachments/uploads", "rider",
            new { fileName = "photo.png", contentType = "image/png", sizeBytes = 10, sha256 = new string('a', 64), purpose = "ticket" });
        var uploadId = upload.GetProperty("uploadId").GetString()!;
        await h.Unchanged(async () =>
        {
            await h.Expect(404, Get, "/tickets/" + id, "other");
            await h.Expect(404, Get, "/attachments/uploads/" + uploadId, "other");
            await h.Expect(404, Post, "/attachments/uploads/" + uploadId + "/complete", "other");
            await h.Expect(404, Get, "/attachments/" + uploadId + "/access", "other");
            var list = await h.Expect(200, Get, "/tickets", "other");
            Assert.DoesNotContain(id, list);
        });
        // The owner still reads both.
        await h.Ok(Get, "/tickets/" + id, "rider");
        await h.Ok(Get, "/attachments/uploads/" + uploadId, "rider");
    }

    [PostgresFact]
    public async Task A_resolved_incident_cannot_be_decided_again()
    {
        await using var h = await CHost.StartAsync("c2incident");
        var incident = await h.Ok(Post, "/incidents", "rider", new { category = "other", description = "Unsafe driving" });
        var id = incident.GetProperty("id").GetString()!;
        var resolved = await h.Ok(Post, "/incidents/" + id + "/decision", "owner",
            new { decision = "resolve", reasonCode = "handled", notes = "Checked" }, incident.GetProperty("version").GetInt64());
        Assert.Equal("resolved", resolved.GetProperty("status").GetString());
        var version = resolved.GetProperty("version").GetInt64();
        await h.Unchanged(async () =>
        {
            var (status, text) = await h.Send(Post, "/incidents/" + id + "/decision", "owner",
                new { decision = "resolve", reasonCode = "false_alarm", notes = "Again" }, version);
            Assert.True(status == 409, $"second resolve: {status} {text}");
            (status, text) = await h.Send(Post, "/incidents/" + id + "/decision", "owner",
                new { decision = "investigate", reasonCode = "under_review" }, version);
            Assert.True(status == 409, $"reopen by decision: {status} {text}");
            await h.Expect(412, Post, "/incidents/" + id + "/decision", "owner",
                new { decision = "resolve", reasonCode = "handled", notes = "Stale" }, version - 1);
            // The reporting rider is not a reviewer, and another rider cannot read it.
            await h.Expect(403, Post, "/incidents/" + id + "/decision", "rider", new { decision = "resolve", reasonCode = "handled" }, version);
            await h.Expect(403, Get, "/incidents/" + id, "other");
        });
        var read = await h.Ok(Get, "/incidents/" + id, "owner");
        Assert.Equal("resolved", read.GetProperty("status").GetString());
        Assert.Equal(version, read.GetProperty("version").GetInt64());
    }
}
