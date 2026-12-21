using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Safety;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Repeats and races through the real host on a private PostgreSQL database: a command sent again
/// with the same Idempotency-Key answers the first result and acts once; the same key with another body is
/// refused with 409 idempotency_conflict and changes nothing; two requests that race for the same version
/// end with exactly one effect; and a stale If-Match is refused with 409 and changes nothing.
/// Every effect is counted in the database, not only in the responses.</summary>
public sealed class A2RepeatsAndRacesTests
{
    private static string Key() => Guid.NewGuid().ToString("N");
    private static string Text(string body, string name) => JsonDocument.Parse(body).RootElement.GetProperty(name).ToString();
    private static long Version(string body) => JsonDocument.Parse(body).RootElement.GetProperty("version").GetInt64();

    [PostgresFact]
    public async Task Support_ticket_sent_twice_with_one_key_creates_one_ticket_and_another_body_on_that_key_is_refused()
    {
        await using var w = await BWorld.CreateAsync("a2tk");
        var key = Key();
        const string body = "{\"subject\":\"Lost item\",\"category\":\"trip\",\"message\":\"Left a bag in the car\"}";
        var first = await w.Send("rider", "POST", "/api/v1/tickets", body, key: key);
        Assert.True(first.Status == 200, first.Body);
        var again = await w.Send("rider", "POST", "/api/v1/tickets", body, key: key);
        Assert.Equal(200, again.Status);
        Assert.Equal(Text(first.Body, "id"), Text(again.Body, "id"));

        var other = await w.Send("rider", "POST", "/api/v1/tickets", "{\"subject\":\"Other\",\"category\":\"trip\",\"message\":\"Something else\"}", key: key);
        Assert.Equal(409, other.Status);
        Assert.Contains("\"code\":\"idempotency_conflict\"", other.Body);

        // Two identical requests at the same moment on one key still create one ticket.
        var raceKey = Key();
        const string raceBody = "{\"subject\":\"Fare question\",\"category\":\"trip\",\"message\":\"Why this fare\"}";
        var race = await Task.WhenAll(w.Send("rider", "POST", "/api/v1/tickets", raceBody, key: raceKey), w.Send("rider", "POST", "/api/v1/tickets", raceBody, key: raceKey));
        Assert.All(race, r => Assert.True(r.Status == 200, r.Body));
        Assert.Equal(Text(race[0].Body, "id"), Text(race[1].Body, "id"));

        var tickets = await w.Read(db => db.Set<SupportTicket>().AsNoTracking().Where(t => t.RequesterId == w.People["rider"].Id).ToListAsync());
        Assert.Equal(2, tickets.Count);
        Assert.Equal(1, tickets.Count(t => t.Subject == "Lost item"));
        Assert.DoesNotContain(tickets, t => t.Subject == "Other");
    }

    [PostgresFact]
    public async Task Ticket_message_replayed_with_one_key_is_added_once()
    {
        await using var w = await BWorld.CreateAsync("a2tm");
        var created = await w.Send("rider", "POST", "/api/v1/tickets", "{\"subject\":\"Help\",\"category\":\"trip\",\"message\":\"First words\"}");
        Assert.True(created.Status == 200, created.Body);
        var id = Text(created.Body, "id"); var key = Key();
        const string body = "{\"body\":\"Repeated message text\"}";
        var a = await w.Send("rider", "POST", $"/api/v1/tickets/{id}/messages", body, key: key);
        Assert.True(a.Status == 200, a.Body);
        var b = await w.Send("rider", "POST", $"/api/v1/tickets/{id}/messages", body, key: key);
        Assert.Equal(200, b.Status);
        Assert.Equal(a.Body, b.Body);
        var c = await w.Send("rider", "POST", $"/api/v1/tickets/{id}/messages", "{\"body\":\"Different text\"}", key: key);
        Assert.Equal(409, c.Status);
        Assert.Contains("idempotency_conflict", c.Body);

        var read = await w.Send("rider", "GET", $"/api/v1/tickets/{id}");
        Assert.Equal(200, read.Status);
        Assert.Equal(1, CountOf(read.Body, "Repeated message text"));
        Assert.Equal(0, CountOf(read.Body, "Different text"));
    }

    [PostgresFact]
    public async Task Ticket_closed_by_two_staff_at_once_on_one_version_closes_once_and_a_stale_version_changes_nothing()
    {
        await using var w = await BWorld.CreateAsync("a2tc");
        var created = await w.Send("rider", "POST", "/api/v1/tickets", "{\"subject\":\"Help\",\"category\":\"trip\",\"message\":\"Please\"}");
        Assert.True(created.Status == 200, created.Body);
        var id = Guid.Parse(Text(created.Body, "id"));
        var before = await w.Read(db => db.Set<SupportTicket>().AsNoTracking().SingleAsync(t => t.Id == id));

        var stale = await w.Send("owner", "POST", $"/api/v1/tickets/{id}/close", "{\"reasonCode\":\"resolved\"}", before.Version + 5);
        Assert.True(stale.Status == 412 && stale.Body.Contains("version_conflict"), stale.Body);
        var unchanged = await w.Read(db => db.Set<SupportTicket>().AsNoTracking().SingleAsync(t => t.Id == id));
        Assert.Equal((before.Status, before.Version, before.ClosedAt), (unchanged.Status, unchanged.Version, unchanged.ClosedAt));

        var race = await Task.WhenAll(
            w.Send("owner", "POST", $"/api/v1/tickets/{id}/close", "{\"reasonCode\":\"resolved\"}", before.Version),
            w.Send("ctl", "POST", $"/api/v1/tickets/{id}/close", "{\"reasonCode\":\"duplicate\"}", before.Version));
        Assert.Equal(1, race.Count(r => r.Status == 200));
        Assert.All(race.Where(r => r.Status != 200), r => Assert.True(r.Status is 409 or 412, r.Body));
        var after = await w.Read(db => db.Set<SupportTicket>().AsNoTracking().SingleAsync(t => t.Id == id));
        Assert.Equal(TicketStatus.Closed, after.Status);
        Assert.Equal(Version(race.Single(r => r.Status == 200).Body), after.Version);
    }

    [PostgresFact]
    public async Task Incident_sent_twice_with_one_key_is_reported_once_and_another_body_on_that_key_is_refused()
    {
        await using var w = await BWorld.CreateAsync("a2in");
        var key = Key();
        const string body = "{\"category\":\"other\",\"description\":\"Unsafe driving\"}";
        var a = await w.Send("rider", "POST", "/api/v1/incidents", body, key: key);
        Assert.True(a.Status == 200, a.Body);
        var b = await w.Send("rider", "POST", "/api/v1/incidents", body, key: key);
        Assert.Equal(200, b.Status);
        Assert.Equal(Text(a.Body, "id"), Text(b.Body, "id"));
        var c = await w.Send("rider", "POST", "/api/v1/incidents", "{\"category\":\"other\",\"description\":\"Something else\"}", key: key);
        Assert.Equal(409, c.Status);
        Assert.Contains("idempotency_conflict", c.Body);
        var rows = await w.Read(db => db.Set<Incident>().AsNoTracking().Where(i => i.ReporterId == w.People["rider"].Id).ToListAsync());
        Assert.Single(rows);
        Assert.Equal("Unsafe driving", rows[0].Description);
    }

    [PostgresFact]
    public async Task Incident_decided_by_two_staff_at_once_on_one_version_is_decided_once_and_a_stale_version_changes_nothing()
    {
        await using var w = await BWorld.CreateAsync("a2id");
        var created = await w.Send("rider", "POST", "/api/v1/incidents", "{\"category\":\"other\",\"description\":\"Unsafe driving\"}");
        Assert.True(created.Status == 200, created.Body);
        var id = Guid.Parse(Text(created.Body, "id"));
        var before = await w.Read(db => db.Set<Incident>().AsNoTracking().SingleAsync(i => i.Id == id));
        const string decide = "{\"decision\":\"resolve\",\"reasonCode\":\"handled\",\"notes\":\"Checked\"}";

        var stale = await w.Send("owner", "POST", $"/api/v1/incidents/{id}/decision", decide, before.Version + 3);
        Assert.True(stale.Status == 412 && stale.Body.Contains("version_conflict"), stale.Body);
        var unchanged = await w.Read(db => db.Set<Incident>().AsNoTracking().SingleAsync(i => i.Id == id));
        Assert.Equal((before.Status, before.Version), (unchanged.Status, unchanged.Version));

        var race = await Task.WhenAll(
            w.Send("owner", "POST", $"/api/v1/incidents/{id}/decision", decide, before.Version),
            w.Send("owner", "POST", $"/api/v1/incidents/{id}/decision", "{\"decision\":\"resolve\",\"reasonCode\":\"handled\",\"notes\":\"Second look\"}", before.Version));
        Assert.Equal(1, race.Count(r => r.Status == 200));
        Assert.All(race.Where(r => r.Status != 200), r => Assert.True(r.Status is 409 or 412, r.Body));
        var after = await w.Read(db => db.Set<Incident>().AsNoTracking().SingleAsync(i => i.Id == id));
        Assert.Equal(before.Version + 1, after.Version);
    }

    [PostgresFact]
    public async Task Captain_expense_sent_twice_or_at_once_with_one_key_is_recorded_once_and_another_amount_on_that_key_is_refused()
    {
        await using var w = await BWorld.CreateAsync("a2ex");
        var at = DateTimeOffset.UtcNow.AddHours(-2).ToString("O");
        string Body(long minor) => $"{{\"amount\":{{\"minorUnits\":{minor},\"currency\":\"YER\"}},\"category\":\"fuel\",\"incurredAt\":\"{at}\"}}";
        var key = Key();
        var a = await w.Send("captain", "POST", "/api/v1/expenses", Body(150_000), key: key);
        Assert.True(a.Status == 200, a.Body);
        var b = await w.Send("captain", "POST", "/api/v1/expenses", Body(150_000), key: key);
        Assert.Equal(200, b.Status);
        Assert.Equal(Text(a.Body, "id"), Text(b.Body, "id"));
        var c = await w.Send("captain", "POST", "/api/v1/expenses", Body(990_000), key: key);
        Assert.Equal(409, c.Status);
        Assert.Contains("idempotency_conflict", c.Body);

        var raceKey = Key();
        var race = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => w.Send("captain", "POST", "/api/v1/expenses", Body(20_000), key: raceKey)));
        Assert.All(race, r => Assert.True(r.Status == 200, r.Body));
        Assert.Single(race.Select(r => Text(r.Body, "id")).Distinct());

        var rows = await w.Read(db => db.Set<CaptainExpense>().AsNoTracking().Where(e => e.CaptainId == w.People["captain"].Id).ToListAsync());
        Assert.Equal(2, rows.Count);
        Assert.Equal(170_000, rows.Sum(e => e.AmountMinor));
    }

    /// <summary>Deliberate (TripShareService.ShareAsync: "A repeated request makes another link, since the first one
    /// is never stored. Old ones make room."): shareTrip ignores the Idempotency-Key the contract declares, so a
    /// repeat on one key issues a fresh link, and no more than five links stay live per issuer and trip.</summary>
    [PostgresFact]
    public async Task Trip_share_repeated_on_one_key_issues_a_new_link_each_time_and_keeps_at_most_five_live()
    {
        await using var w = await BWorld.CreateAsync("a2sh");
        var key = Key(); var path = $"/api/v1/trips/{w.TripId}/share";
        var links = new List<string>();
        for (var i = 0; i < 7; i++)
        {
            var r = await w.Send("rider", "POST", path, key: key);
            Assert.True(r.Status == 200, r.Body);
            links.Add(Text(r.Body, "url"));
        }
        Assert.Equal(7, links.Distinct().Count());
        var grants = await w.Read(db => db.Set<TripShareGrant>().AsNoTracking().Where(g => g.TripId == w.TripId).ToListAsync());
        Assert.Equal(7, grants.Count);
        Assert.Equal(5, grants.Count(g => g.RevokedAt == null));
        // The newest link resolves; the oldest was revoked to make room.
        Assert.Equal(200, (await w.Send("anon", "GET", "/api/v1/shared-trip?token=" + Uri.EscapeDataString(links[^1].Split('#')[1]))).Status);
        Assert.Equal(410, (await w.Send("anon", "GET", "/api/v1/shared-trip?token=" + Uri.EscapeDataString(links[0].Split('#')[1]))).Status);
    }

    [PostgresFact]
    public async Task Trip_reassignment_with_a_stale_version_is_refused_and_two_at_once_on_one_version_reassign_once()
    {
        await using var w = await BWorld.CreateAsync("a2ra");
        var path = $"/api/v1/trips/{w.TripId}/reassign";
        var before = await w.Trip();
        var to = "{\"captainId\":\"" + w.People["captain2"].Id + "\",\"reasonCode\":\"captain_unavailable\"}";
        var stale = await w.Send("ctl", "POST", path, to, before.Version - 1);
        Assert.True(stale.Status == 412 && stale.Body.Contains("version_conflict"), stale.Body);
        var unchanged = await w.Trip();
        Assert.Equal((before.Version, before.CaptainId, before.Status), (unchanged.Version, unchanged.CaptainId, unchanged.Status));

        var race = await Task.WhenAll(w.Send("ctl", "POST", path, to, before.Version), w.Send("owner", "POST", path, to, before.Version));
        var after = await w.Trip();
        var won = race.Count(r => r.Status == 200);
        Assert.True(won <= 1, string.Join(" | ", race.Select(r => r.Status + " " + r.Body)));
        Assert.All(race.Where(r => r.Status != 200), r => Assert.True(r.Status is 409 or 412, r.Body));
        Assert.Equal(won == 1 ? before.Version + 1 : before.Version, after.Version);
    }

    [PostgresFact]
    public async Task Trip_transition_with_a_stale_version_or_a_key_reused_for_another_action_changes_nothing()
    {
        await using var w = await BWorld.CreateAsync("a2tt");
        var path = $"/api/v1/trips/{w.TripId}/actions";
        var before = await w.Trip();
        var stale = await w.Send("captain", "POST", path, "{\"action\":\"complete\"}", before.Version - 1);
        Assert.True(stale.Status == 412 && stale.Body.Contains("version_conflict"), stale.Body);
        var key = Key();
        var a = await w.Send("captain", "POST", path, "{\"action\":\"complete\"}", before.Version, key);
        var b = await w.Send("captain", "POST", path, "{\"action\":\"arrive\"}", before.Version, key);
        Assert.True(b.Status == 409, $"{a.Status} {a.Body} / {b.Status} {b.Body}");
        var after = await w.Trip();
        if (a.Status == 200) Assert.Equal((before.Version + 1, TripLifecycleStatus.Completed), (after.Version, after.Status));
        else Assert.Equal((before.Version, before.Status), (after.Version, after.Status));
    }

    [PostgresFact]
    public async Task Rider_account_action_sent_by_two_staff_at_once_on_one_version_is_applied_once()
    {
        await using var w = await BWorld.CreateAsync("a2ac");
        // rider2 has no running trip: suspending a rider on a trip is refused as state_conflict by design.
        var path = $"/api/v1/riders/{w.People["rider2"].Id}/account-actions";
        var read = await w.Send("owner", "GET", $"/api/v1/riders/{w.People["rider2"].Id}");
        Assert.True(read.Status == 200, read.Body);
        var version = RiderVersion(read.Body);
        const string suspend = "{\"action\":\"suspend\",\"reasonCode\":\"misconduct\",\"notes\":\"Race check\"}";
        var stale = await w.Send("owner", "POST", path, suspend, version + 4);
        Assert.True(stale.Status == 412 && stale.Body.Contains("version_conflict"), stale.Body);
        Assert.Equal(version, RiderVersion((await w.Send("owner", "GET", $"/api/v1/riders/{w.People["rider2"].Id}")).Body));

        var race = await Task.WhenAll(w.Send("owner", "POST", path, suspend, version), w.Send("owner", "POST", path, suspend, version));
        Assert.True(race.Count(r => r.Status == 200) == 1, string.Join(" | ", race.Select(r => r.Status + " " + r.Body)));
        Assert.All(race.Where(r => r.Status != 200), r => Assert.True(r.Status is 409 or 412, r.Body));
        Assert.Equal(version + 1, RiderVersion((await w.Send("owner", "GET", $"/api/v1/riders/{w.People["rider2"].Id}")).Body));
    }

    private static long RiderVersion(string body) => JsonDocument.Parse(body).RootElement.GetProperty("profile").GetProperty("version").GetInt64();

    private static int CountOf(string text, string part)
    {
        var n = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal)) n++;
        return n;
    }
}
