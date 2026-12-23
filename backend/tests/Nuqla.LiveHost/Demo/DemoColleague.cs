using System.Text.Json.Nodes;

namespace Demo;

/// <summary>The second person of a served demo. What one member of staff asks for needs the answer of another one, so someone
/// who tries the control app alone would never see it finish: the other owner agrees some minutes later.</summary>
internal sealed class DemoColleague(DemoEngine engine, DemoPeople people)
{
    /// <summary>Long enough to sign in as the second person and answer by hand.</summary>
    private const string Waiting = "p.\"CreatedAt\"<now()-interval '4 minutes' AND p.\"CreatedAt\">now()-interval '2 hours' AND p.\"ExpiresAt\">now()";
    private readonly DemoStaff[] owners = [.. people.Staff.Take(2).Select(s => new DemoStaff(engine, s.Name, s.Email, s.Password, s.TotpSecret, null, s.Role))];

    private readonly HashSet<Guid> answered = [];

    public void Start() => engine.Start(engine.Now.AddSeconds(45), "a colleague answers", async () =>
    {
        while (true)
        {
            foreach (var row in await engine.Query($"""
                SELECT p."Id",p."CommandDigest",a."Email" FROM finance.cash_settlement_approvals p JOIN identity.accounts a ON a."Id"=p."RequesterId"
                WHERE {Waiting} AND NOT EXISTS (SELECT 1 FROM finance.cash_settlement_approval_decisions d WHERE d."ApprovalId"=p."Id")
                """))
                await TryAsync("a colleague agrees to a settlement", (Guid)row[0]!, () => Other(row[2]).Post($"approvals/{row[0]}/decision", new { decision = "approve", commandDigest = (string)row[1]! }, 1));
            foreach (var row in await engine.Query($"""
                SELECT p."Kind",p."ResourceId",p."ProposalId",p."ResourceVersion",p."Payload",a."Email" FROM "authorization".change_proposals p JOIN identity.accounts a ON a."Id"=p."RequesterId" WHERE {Waiting}
                """))
                await TryAsync($"a colleague agrees to a {row[0]}", (Guid)row[2]!, () => AgreeAsync(Other(row[5]), (string)row[0]!, (Guid)row[1]!, (long)row[3]!, (string)row[4]!));
            await engine.After(60);
        }
    });

    private DemoStaff Other(object? requester) => owners.First(o => !o.Email.Equals(requester as string, StringComparison.OrdinalIgnoreCase));

    /// <summary>One answer that is refused, such as while a trip looks for a car, is tried again at the next look.</summary>
    private async Task TryAsync(string name, Guid request, Func<Task> answer)
    {
        if (answered.Contains(request)) return;
        engine.Start(engine.Now, name, async () => { await answer(); answered.Add(request); });
        await engine.After(2);
    }

    private async Task AgreeAsync(DemoStaff second, string kind, Guid resource, long version, string payload)
    {
        if (kind == "setting")
        {
            var setting = (await second.All("settings")).FirstOrDefault(s => (string?)s["pendingValue"] == payload);
            if (setting is not null) await second.Put($"settings/{(string)setting["key"]!}", new { value = payload, approve = true }, (long)setting["version"]!);
            return;
        }
        var input = JsonNode.Parse(payload)!;
        if (kind == "tariff") await second.Put($"pricing-rules/{resource}", input, version);
        else if (kind == "category")
        {
            // New requirements take back the approval of every car of the category until staff look at it again.
            var cars = await engine.Query($"SELECT \"CaptainId\" FROM fleet.vehicles WHERE \"CategoryId\"='{resource}' AND \"Approval\"='Approved'");
            await second.Put($"vehicle-categories/{resource}", input, version);
            foreach (var row in cars)
            {
                var car = (await second.Get($"captains/{row[0]}"))["captain"]!["vehicle"]!;
                if ((string?)car["status"] != "approved") await second.Post($"vehicles/{(Guid)car["id"]!}/decision", new { decision = "approve" }, (long)car["version"]!);
            }
        }
        else if ((await second.All("zones")).FirstOrDefault(z => (Guid)z["id"]! == resource) is { } zone) await second.Put($"zones/{resource}", input, (long)zone["version"]!);
        else await second.Post("zones", input);
    }
}
