using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Identity;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Sign-in, profile, preferences, places, phone change and deletion: malformed input is
/// refused with a problem code, staff cannot use rider/captain routes, and refusals change nothing.</summary>
public sealed class CAccountCoverageTests
{
    private static readonly HttpMethod Post = HttpMethod.Post, Put = HttpMethod.Put, Get = HttpMethod.Get, Delete = HttpMethod.Delete;

    [PostgresFact]
    public async Task AnonymousSignInRoutesRefuseMalformedBodies()
    {
        await using var h = await CHost.StartAsync("acct_anon");
        await h.Unchanged(async () =>
        {
            await h.Invalid(Post, "/auth/otp", null, "{}");
            await h.Invalid(Post, "/auth/otp", null, new { phone = "+967712345678", purpose = "teleport", role = "rider" });
            await h.Invalid(Post, "/auth/otp", null, new { phone = "+967712345678", purpose = "signIn", role = "control" });
            await h.Invalid(Post, "/auth/otp/verify", null, new { challengeId = "not-a-uuid", code = "123456" });
            await h.Invalid(Post, "/auth/otp/verify", null, "{\"code\":\"123456\"}");
            await h.Invalid(Post, "/auth/admin", null, "{\"email\":\"owner@example.test\"}");
            await h.Invalid(Post, "/auth/admin", null, "{\"email\":42,\"password\":\"x\"}");
            await h.Invalid(Post, "/auth/refresh", null, "{}");
            await h.Invalid(Post, "/auth/refresh", null, "{\"refreshToken\":7}");
            await h.Invalid(Post, "/auth/admin/activate", null, "{\"email\":\"owner@example.test\"}");
            await h.Invalid(Post, "/auth/admin/activate", null, "{\"email\":\"owner@example.test\",\"activationCode\":1,\"password\":true}");
        });
        // A real one-time code request still works afterwards.
        await h.Ok(Post, "/auth/otp", null, new { phone = IdentityTestHost.Phone(), purpose = "signUp", role = "rider" });
    }

    [PostgresFact]
    public async Task StaffCannotUsePersonalRoutesAndNothingChanges()
    {
        await using var h = await CHost.StartAsync("acct_forbid");
        var rider = h.People["rider"];
        await h.Ok(Post, "/me/places", "rider", new { label = "Home", kind = "home", address = Address() });
        await h.Unchanged(async () =>
        {
            await h.Expect(403, Get, "/me/preferences", "owner");
            await h.Expect(403, Put, "/me/preferences", "owner", new { language = "ar", pushEnabled = true, marketingEnabled = false });
            await h.Expect(403, Put, "/me", "owner", new { fullName = "Changed" }, 1);
            await h.Expect(403, Post, "/me/places", "owner", new { label = "Home", kind = "home", address = Address() });
            await h.Expect(403, Post, "/me/places", "captain", new { label = "Home", kind = "home", address = Address() });
            await h.Expect(403, Put, "/me/places/" + Guid.NewGuid(), "captain", new { label = "Home", kind = "home", address = Address() }, 1);
            await h.Expect(403, Delete, "/me/places/" + Guid.NewGuid(), "owner", null, 1);
            await h.Expect(403, Post, "/me/phone-change/challenge", "owner", new { newPhone = IdentityTestHost.Phone() });
            await h.Expect(403, Post, "/me/phone-change/confirm", "owner", new { challengeId = Guid.NewGuid(), code = "123456" }, 1);
            await h.Expect(403, Post, "/me/deletion", "owner", new { challengeId = Guid.NewGuid(), code = "123456" });
            await h.Expect(403, Get, "/support/contact", "owner");
            await h.Expect(403, Post, "/auth/logout", "narrow");
        });
        await h.Ok(Get, "/me/preferences", "rider");
        await h.Ok(Get, "/support/contact", "captain");
        await using var db = h.Context();
        Assert.Equal("active", (await db.Set<UserAccount>().SingleAsync(a => a.Id == h.People["owner"].Id)).Status);
        Assert.Equal(rider.Phone, (await db.Set<UserAccount>().SingleAsync(a => a.Id == rider.Id)).Phone);
    }

    [PostgresFact]
    public async Task PersonalRoutesRefuseMalformedInputAndUnknownIds()
    {
        await using var h = await CHost.StartAsync("acct_invalid");
        var place = await h.Ok(Post, "/me/places", "rider", new { label = "Work", kind = "work", address = Address() });
        var placeId = place.GetProperty("id").GetString();
        var version = place.TryGetProperty("version", out var v) ? v.GetInt64() : 1;
        await h.Unchanged(async () =>
        {
            await h.Invalid(Put, "/me/preferences", "rider", "{\"language\":\"ar\"}");
            await h.Invalid(Put, "/me/preferences", "rider", new { language = "ar", pushEnabled = true, marketingEnabled = false, autoTipBasisPoints = 20000 });
            await h.Invalid(Put, "/me", "rider", "{}", 1);
            await h.Invalid(Put, "/me", "rider", new { fullName = new string('x', 500) }, 1);
            await h.Invalid(Post, "/me/places", "rider", new { label = "Home", kind = "castle", address = Address() });
            await h.Invalid(Post, "/me/places", "rider", "{\"label\":\"Home\",\"kind\":\"home\"}");
            await h.Invalid(Put, "/me/places/" + placeId, "rider", new { label = "Home", kind = "castle", address = Address() }, version);
            await h.Expect(404, Put, "/me/places/" + Guid.NewGuid(), "rider", new { label = "Home", kind = "home", address = Address() }, 1);
            await h.Expect(404, Delete, "/me/places/" + Guid.NewGuid(), "rider", null, 1);
            // Another rider's place is out of reach.
            await h.Expect(404, Delete, "/me/places/" + placeId, "other", null, version);
            await h.Invalid(Post, "/me/phone-change/challenge", "rider", "{}");
            await h.Invalid(Post, "/me/phone-change/challenge", "rider", new { newPhone = "not a phone" });
            await h.Invalid(Post, "/me/phone-change/confirm", "rider", new { challengeId = "nope", code = "123456" }, 1);
            await h.Invalid(Post, "/me/deletion", "rider", "{}");
            await h.Invalid(Post, "/me/deletion", "rider", new { challengeId = "nope", code = "1" });
            await h.Invalid(Put, "/notifications/devices/current", "rider", new { token = "abc", platform = "windows" });
            await h.Invalid(Put, "/notifications/devices/current", "rider", "{\"platform\":\"android\"}");
        });
        await h.Expect(204, Delete, "/me/places/" + placeId, "rider", null, version);
    }

    // A missing token used to answer 410 share_expired_or_revoked, as if a real link had ended.
    [PostgresFact]
    public async Task SharedTripWithoutTokenIsMalformed()
    {
        await using var h = await CHost.StartAsync("acct_share");
        await h.Invalid(Get, "/shared-trip", null);
        await h.Invalid(Get, "/shared-trip?token=", null);
    }

    private static object Address() => new { id = Guid.NewGuid(), label = "Street", formattedAddress = "Test street 1", point = new { latitude = 15.35, longitude = 44.2 } };
}
