using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Support;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Tickets, attachments, notifications, incidents and reports: the wrong people are refused,
/// malformed input and unknown ids are refused, and a refused request changes nothing.</summary>
public sealed class CSupportCoverageTests
{
    private static readonly HttpMethod Post = HttpMethod.Post, Put = HttpMethod.Put, Get = HttpMethod.Get;
    private static readonly string Hash = new('a', 64);

    [PostgresFact]
    public async Task TicketsAndAttachmentsRefuseTheWrongPeopleAndBadInput()
    {
        await using var h = await CHost.StartAsync("support");
        var ticket = await h.Ok(Post, "/tickets", "rider", new { subject = "Lost item", category = "trip", message = "I left a bag in the car" });
        var id = ticket.GetProperty("id").GetString()!;
        var version = ticket.GetProperty("version").GetInt64();
        var upload = new { fileName = "photo.png", contentType = "image/png", sizeBytes = 10, sha256 = Hash, purpose = "ticket" };
        await h.Unchanged(async () =>
        {
            await h.Expect(403, Post, "/tickets", "owner", new { subject = "x", category = "trip", message = "y" });
            await h.Expect(403, Get, "/tickets", "narrow");
            await h.Expect(403, Post, "/tickets/" + id + "/messages", "narrow", new { body = "hello" });
            await h.Expect(403, Post, "/tickets/" + id + "/close", "rider", new { reasonCode = "resolved" }, version);
            await h.Expect(403, Post, "/tickets/" + id + "/close", "narrow", new { reasonCode = "resolved" }, version);
            await h.Expect(403, Post, "/attachments/uploads", "narrow", upload);
            await h.Expect(403, Post, "/attachments/uploads/" + Guid.NewGuid() + "/complete", "narrow");
            await h.Expect(403, Get, "/attachments/uploads/" + Guid.NewGuid(), "narrow");
            await h.Expect(403, Get, "/attachments/" + Guid.NewGuid() + "/access", "narrow");
            await h.Expect(403, Post, "/notifications", "rider", new { previewId = Guid.NewGuid() });
            await h.Expect(403, Post, "/notifications", "narrow", new { previewId = Guid.NewGuid() });
            await h.Expect(403, Post, "/auth/logout", "narrow");
            // Another rider cannot reach the ticket.
            await h.Expect(404, Get, "/tickets/" + id, "other");
            await h.Expect(404, Post, "/tickets/" + id + "/messages", "other", new { body = "not mine" });

            await h.Invalid(Post, "/tickets", "rider", "{\"subject\":\"No message\"}");
            await h.Invalid(Post, "/tickets", "rider", new { subject = new string('s', 5000), category = "trip", message = "y" });
            await h.Invalid(Post, "/tickets/" + id + "/messages", "rider", "{}");
            await h.Invalid(Post, "/tickets/" + id + "/close", "owner", "{}", version);
            await h.Invalid(Put, "/tickets/" + id, "owner", new { status = "lost" }, version);
            await h.Invalid(Post, "/attachments/uploads", "rider", "{\"fileName\":\"a.png\",\"contentType\":\"image/png\"}");
            await h.Invalid(Post, "/attachments/uploads", "rider", new { fileName = "a.png", contentType = "image/png", sizeBytes = 0, sha256 = Hash, purpose = "ticket" });
            await h.Invalid(Post, "/attachments/uploads", "rider", new { fileName = "a.png", contentType = "image/png", sizeBytes = 10, sha256 = Hash, purpose = "holiday" });
            await h.Invalid(Post, "/notifications/preview", "owner", "{\"title\":\"Only title\"}");
            await h.Invalid(Post, "/notifications/preview", "owner", new { title = "T", body = "B", audience = "aliens" });
            await h.Invalid(Post, "/notifications", "owner", "{\"previewId\":\"nope\"}");

            await h.Expect(404, Get, "/tickets/" + Guid.NewGuid(), "rider");
            await h.Expect(404, Put, "/tickets/" + Guid.NewGuid(), "owner", new { status = "inProgress" }, 1);
            await h.Expect(404, Post, "/tickets/" + Guid.NewGuid() + "/messages", "rider", new { body = "hello" });
            await h.Expect(404, Post, "/tickets/" + Guid.NewGuid() + "/close", "owner", new { reasonCode = "resolved" }, 1);
            await h.Expect(404, Post, "/attachments/uploads/" + Guid.NewGuid() + "/complete", "rider");
            await h.Expect(404, Get, "/attachments/uploads/" + Guid.NewGuid(), "rider");
            await h.Expect(404, Get, "/attachments/" + Guid.NewGuid() + "/access", "owner");
            await h.Expect(404, Post, "/notifications/" + Guid.NewGuid() + "/read", "rider");
        });
        await using var db = h.Context();
        Assert.Equal(1, await db.Set<SupportTicket>().CountAsync());
    }

    [PostgresFact]
    public async Task IncidentsRefuseTheWrongPeopleAndBadInput()
    {
        await using var h = await CHost.StartAsync("safety");
        var incident = await h.Ok(Post, "/incidents", "rider", new { category = "other", description = "Unsafe driving" });
        var id = incident.GetProperty("id").GetString()!;
        var version = incident.GetProperty("version").GetInt64();
        var staff = h.People["owner"].Id;
        await h.Unchanged(async () =>
        {
            foreach (var who in new[] { "rider", "narrow" })
            {
                await h.Expect(403, Get, "/incidents", who);
                await h.Expect(403, Get, "/incidents/summary", who);
                await h.Expect(403, Post, "/incidents/" + id + "/decision", who, new { decision = "resolve", reasonCode = "handled", notes = "Checked" }, version);
                await h.Expect(403, Post, "/incidents/" + id + "/assignment", who, new { staffId = staff }, version);
            }
            await h.Invalid(Post, "/incidents", "rider", "{\"category\":\"other\"}");
            await h.Invalid(Post, "/incidents", "rider", new { category = "other", description = "x", tripId = "nope" });
            await h.Invalid(Post, "/incidents/" + id + "/decision", "owner", new { decision = "ignore", reasonCode = "handled" }, version);
            await h.Invalid(Post, "/incidents/" + id + "/assignment", "owner", "{\"staffId\":\"nope\"}", version);
            // An unknown incident is refused like one outside the reviewer's reach (403), revealing nothing.
            await h.Expect(403, Get, "/incidents/" + Guid.NewGuid(), "owner");
            await h.Expect(403, Post, "/incidents/" + Guid.NewGuid() + "/decision", "owner", new { decision = "resolve", reasonCode = "handled", notes = "Checked" }, 1);
            await h.Expect(403, Post, "/incidents/" + Guid.NewGuid() + "/assignment", "owner", new { staffId = staff }, 1);
        });
        var read = await h.Ok(Get, "/incidents/" + id, "owner");
        Assert.Equal(incident.GetProperty("status").GetString(), read.GetProperty("status").GetString());
    }

    [PostgresFact]
    public async Task ReportsRefuseTheWrongPeopleAndBadInput()
    {
        await using var h = await CHost.StartAsync("reports");
        var filter = new { from = "2026-12-01T00:00:00Z", to = "2026-12-10T00:00:00Z" };
        string[] summaries = ["trips", "revenue", "captains", "riders", "payments"];
        await h.Unchanged(async () =>
        {
            foreach (var kind in summaries)
            {
                await h.Expect(403, Post, $"/reports/{kind}/summary", "rider", filter);
                await h.Expect(403, Post, $"/reports/{kind}/summary", "narrow", filter);
                await h.Invalid(Post, $"/reports/{kind}/summary", "owner", "{\"from\":\"2026-12-01T00:00:00Z\"}");
                await h.Invalid(Post, $"/reports/{kind}/summary", "owner", new { from = "yesterday", to = filter.to });
            }
            await h.Expect(403, Get, "/reports/exports/" + Guid.NewGuid(), "narrow");
            await h.Expect(404, Get, "/reports/exports/" + Guid.NewGuid(), "owner");
            foreach (var path in new[] { "/reports/query", "/reports/exports" })
            {
                await h.Invalid(Post, path, "owner", new { kind = "weather", filter.from, filter.to });
                await h.Invalid(Post, path, "owner", "{\"kind\":\"trips\"}");
            }
        });
        await h.Ok(Post, "/reports/trips/summary", "owner", filter);
    }
}
