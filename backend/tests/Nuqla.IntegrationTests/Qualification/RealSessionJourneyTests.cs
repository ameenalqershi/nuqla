using System.Text.Json;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Qualification;

/// <summary>Journeys on the real program for operations that the other journeys reach only through a stand-in for
/// sign-in, or not at all: signing in, out and up, and every report a real staff session reads.</summary>
public sealed class RealSessionJourneyTests
{
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();
    private static OperationSpec Op(string id) => OperationSpec.All.Single(o => o.Id == id);
    private static string Json(object value) => JsonSerializer.Serialize(value);

    private static async Task<JsonElement> Ok(OperationHost host, string id, string actor, object? body = null)
    {
        var op = Op(id);
        var (status, text) = await host.Send(op, actor, body is null ? null : Json(body), pair: true);
        Assert.True(status is 200 or 201 or 204, $"{id} {status} {text}");
        if (op.SuccessSchema(status) is not { } schema) { Assert.Equal("", text); return default; }
        using var document = JsonDocument.Parse(text);
        Assert.Empty(Wire.Validate(schema, document.RootElement));
        return document.RootElement.Clone();
    }

    private static async Task Refused(OperationHost host, string id, string actor, int expected, object? body = null)
    {
        var (status, text) = await host.Send(Op(id), actor, body is null ? null : Json(body));
        Assert.True(status == expected, $"{id} as {actor}: {status} {text}");
        using var document = JsonDocument.Parse(text);
        Assert.Empty(Wire.Validate("Problem", document.RootElement));
        Assert.Equal(expected, document.RootElement.GetProperty("status").GetInt32());
    }

    [PostgresFact]
    public async Task A_person_signs_up_renews_the_session_and_signs_out_for_good()
    {
        await using var host = await OperationHost.StartAsync();
        var phone = IdentityTestHost.Phone();
        var challenge = (await Ok(host, "requestOtp", "anon", new { phone, purpose = "signUp", role = "rider" })).GetProperty("challengeId").GetGuid();
        var first = await Ok(host, "verifyOtp", "anon", new { challengeId = challenge, code = host.Sms.Codes[challenge] });
        host.SignIn("first", first.GetProperty("accessToken").GetString()!);
        var renewed = await Ok(host, "refreshSession", "anon", new { refreshToken = first.GetProperty("refreshToken").GetString() });
        host.SignIn("renewed", renewed.GetProperty("accessToken").GetString()!);
        await Ok(host, "getProfile", "renewed");
        // The renewed session replaces the one before it.
        await Refused(host, "getProfile", "first", 401);
        await Ok(host, "logout", "renewed");
        await Refused(host, "getProfile", "renewed", 401);
        await Refused(host, "refreshSession", "anon", 401, new { refreshToken = renewed.GetProperty("refreshToken").GetString() });
    }

    [PostgresFact]
    public async Task A_new_member_of_staff_activates_signs_in_and_reads_only_what_the_role_grants()
    {
        await using var host = await OperationHost.StartAsync();
        const string email = "qualified@example.test", password = "a-long-test-only-password";
        var roles = (await Ok(host, "listStaffRoles", "owner")).GetProperty("items").EnumerateArray().ToArray();
        // A role that does not read reports.
        var role = roles.First(r => !r.GetProperty("permissions").EnumerateArray().Any(p => p.GetString()!.EndsWith(".queryReport", StringComparison.Ordinal)));
        var staff = await Ok(host, "createStaff", "owner", new { name = "Synthetic staff", email, roleId = role.GetProperty("id").GetGuid(), cityId = global::RouteRegistrationTests.TestCity });
        var activated = await Ok(host, "activateStaff", "anon", new { email, activationCode = staff.GetProperty("activationCode").GetString(), password });
        // A minute later: a six-digit code counts once.
        host.Clock.Now = host.Clock.Now.AddMinutes(1);
        var code = IdentityTestHost.Totp(activated.GetProperty("totpSecret").GetString()!, host.Clock.Now);
        var session = await Ok(host, "adminLogin", "anon", new { email, password, otpCode = code });
        host.SignIn("member", session.GetProperty("accessToken").GetString()!);
        await Refused(host, "queryReport", "member", 403, Period(host, kind: "trips"));
        await Ok(host, "logout", "member");
        await Refused(host, "queryReport", "member", 401, Period(host, kind: "trips"));
    }

    private static object Period(OperationHost host, string? kind = null)
    {
        var (from, to) = (host.Clock.Now.AddDays(-7), host.Clock.Now);
        return kind is null ? new { from, to } : new { kind, from, to };
    }

    [PostgresFact]
    public async Task Every_report_answers_a_granted_real_session_and_refuses_every_other_by_the_contract()
    {
        await using var host = await OperationHost.StartAsync();
        // A forecast is made for the zones of a city, so there must be one.
        await using (var db = host.Db())
        {
            await using var work = await new EfUnitOfWork(db).BeginAsync("qualification-zone", default);
            new ZoneRepository(db).Add(new(Guid.NewGuid(), global::RouteRegistrationTests.TestCity, "Synthetic zone", [new(15.2, 44.1), new(15.2, 44.4), new(15.5, 44.4), new(15.5, 44.1)], true, 10_000, 1));
            await work.CommitAsync(default);
        }
        foreach (var (id, body) in new (string, object?)[] { ("getDashboard", null), ("queryReport", Period(host, "trips")), ("getDemandForecast", null),
            ("getAnalyticsSummary", null), ("getRevenueReport", Period(host)) })
        {
            await Ok(host, id, "owner", body);
            foreach (var actor in OperationHost.EndedSessions.Select(kind => kind + "-control").Concat(["anon", "forged"])) await Refused(host, id, actor, 401, body);
            foreach (var actor in new[] { "narrow", "rider", "captain" }) await Refused(host, id, actor, 403, body);
        }
    }

    [PostgresFact]
    public async Task Health_answers_anyone()
    {
        await using var host = await OperationHost.StartAsync();
        await Ok(host, "health", "anon");
    }
}
