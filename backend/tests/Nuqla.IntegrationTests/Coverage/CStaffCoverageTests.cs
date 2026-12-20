using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Authorization;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Staff, roles, security policy, settings, audit, documents and vehicle categories: people
/// without the role or the permission are refused, malformed input and unknown ids are refused,
/// and nothing changes when a request is refused.</summary>
public sealed class CStaffCoverageTests
{
    private static readonly HttpMethod Post = HttpMethod.Post, Put = HttpMethod.Put, Get = HttpMethod.Get;
    private static readonly Guid City = global::RouteRegistrationTests.TestCity;

    [PostgresFact]
    public async Task StaffAdministrationRefusesTheWrongPeopleAndBadInput()
    {
        await using var h = await CHost.StartAsync("staff");
        var roles = await h.Ok(Get, "/staff/roles", "owner");
        var role = Items(roles).First();
        var roleId = role.GetProperty("id").GetString()!;
        var roleVersion = role.GetProperty("version").GetInt64();
        var staff = Items(await h.Ok(Get, "/staff", "owner")).First();
        var staffId = staff.GetProperty("id").GetString()!;
        var staffVersion = staff.GetProperty("version").GetInt64();
        var policy = await h.Ok(Get, "/security/policy", "owner");
        var policyVersion = policy.GetProperty("version").GetInt64();
        var lowest = Items(roles).Last().GetProperty("id").GetString()!;
        var valid = new { name = "New Staff", email = "new.staff@example.test", roleId = lowest, cityId = City };
        var securePolicy = new { staffMfaRequired = true, sessionMinutes = 60, maxLoginAttempts = 5, financialApprovalRequired = true };
        await h.Unchanged(async () =>
        {
            foreach (var who in new[] { "rider", "narrow" })
            {
                await h.Expect(403, Get, "/staff", who);
                await h.Expect(403, Get, "/staff/roles", who);
                await h.Expect(403, Put, "/staff/" + staffId, who, valid, staffVersion);
                await h.Expect(403, Put, "/staff/roles/" + roleId, who, new { name = "Changed", permissions = new[] { "id-02.listStaff" } }, roleVersion);
                await h.Expect(403, Put, "/security/policy", who, securePolicy, policyVersion);
                await h.Expect(403, Put, "/settings/anything", who, new { value = "1" }, 1);
                await h.Expect(403, Get, "/audit/" + Guid.NewGuid(), who);
                await h.Expect(403, Post, "/documents/" + Guid.NewGuid() + "/decision", who, new { decision = "approve" }, 1);
            }
            await h.Invalid(Post, "/staff", "owner", "{\"name\":\"No Email\"}");
            await h.Invalid(Post, "/staff", "owner", new { name = "Bad", email = "bad@example.test", roleId = "not-a-uuid", cityId = City });
            await h.Invalid(Put, "/staff/" + staffId, "owner", "{\"name\":\"Only\"}", staffVersion);
            await h.Expect(404, Put, "/staff/" + Guid.NewGuid(), "owner", valid, 1);
            await h.Invalid(Put, "/staff/roles/" + roleId, "owner", "{\"name\":\"No permissions\"}", roleVersion);
            await h.Expect(404, Put, "/staff/roles/" + Guid.NewGuid(), "owner", new { name = "Ghost", permissions = new[] { "id-02.listStaff" } }, 1);
            await h.Invalid(Put, "/security/policy", "owner", new { staffMfaRequired = true, sessionMinutes = 0, maxLoginAttempts = 5, financialApprovalRequired = true }, policyVersion);
            await h.Invalid(Put, "/security/policy", "owner", new { staffMfaRequired = true, sessionMinutes = 60, maxLoginAttempts = 99, financialApprovalRequired = true }, policyVersion);
            await h.Invalid(Put, "/security/policy", "owner", "{\"staffMfaRequired\":true}", policyVersion);
            await h.Expect(404, Get, "/audit/" + Guid.NewGuid(), "owner");
            await h.Invalid(Post, "/documents/" + Guid.NewGuid() + "/decision", "owner", new { decision = "maybe" }, 1);
            // An unknown document is answered like one outside the reviewer's reach: 403, never a hint that it exists.
            await h.Expect(403, Post, "/documents/" + Guid.NewGuid() + "/decision", "owner", new { decision = "approve" }, 1);
        });
        // The owner's own changes still work and are read back.
        await h.Ok(Post, "/staff", "owner", valid);
        await using var db = h.Context();
        Assert.Equal(1, await db.Set<StaffAssignment>().CountAsync(a => a.Email == "new.staff@example.test"));
    }

    [PostgresFact]
    public async Task SettingsAndCategoriesRefuseBadInputAndUnknownKeys()
    {
        await using var h = await CHost.StartAsync("settings");
        var setting = Items(await h.Ok(Get, "/settings", "owner")).First();
        var key = setting.GetProperty("key").GetString()!;
        var settingVersion = setting.GetProperty("version").GetInt64();
        var category = new Nuqla.Domain.Fleet.FleetCategory(Guid.NewGuid(), "Economy", 4, true, null);
        await using (var db = h.Context()) { db.Add(category); await db.SaveChangesAsync(); }
        var listed = Items(await h.Ok(Get, "/vehicle-categories", "owner")).Single(c => c.GetProperty("id").GetString() == category.Id.ToString());
        var categoryVersion = listed.GetProperty("version").GetInt64();
        var path = "/vehicle-categories/" + category.Id;
        await h.Unchanged(async () =>
        {
            await h.Invalid(Put, "/settings/" + key, "owner", "{}", settingVersion);
            await h.Invalid(Put, "/settings/" + key, "owner", "{\"value\":5}", settingVersion);
            await h.Expect(404, Put, "/settings/no.such.setting", "owner", new { value = "1" }, 1);
            await h.Invalid(Put, path, "owner", new { name = "Economy", seats = "four", enabled = true }, categoryVersion);
            await h.Invalid(Put, path, "owner", "{\"name\":\"Economy\"}", categoryVersion);
            // An unknown category is refused like one outside the person's reach (403), revealing nothing.
            await h.Expect(403, Put, "/vehicle-categories/" + Guid.NewGuid(), "owner", new { name = "Ghost", seats = 4, enabled = true }, 1);
            await h.Invalid(Post, path + "/approval-requests", "owner", "{\"name\":\"Economy\"}", categoryVersion);
            await h.Invalid(Post, path + "/approval-requests", "owner", new { name = "Economy", seats = -3, enabled = true }, categoryVersion);
            await h.Expect(403, Post, "/vehicle-categories/" + Guid.NewGuid() + "/approval-requests", "owner", new { name = "Ghost", seats = 4, enabled = true }, 1);
        });
        await using var check = h.Context();
        var stored = await check.Set<Nuqla.Domain.Fleet.FleetCategory>().SingleAsync(c => c.Id == category.Id);
        Assert.Equal(("Economy", 4), (stored.Name, stored.Seats));
    }

    private static IEnumerable<JsonElement> Items(JsonElement page) =>
        page.ValueKind == JsonValueKind.Array ? page.EnumerateArray() : page.GetProperty("items").EnumerateArray();
}
