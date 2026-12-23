using System.Text.Json.Nodes;

namespace Demo;

/// <summary>Keeps work on the desk of a served demo: whoever tries the control app approves, refuses and answers,
/// so new captains, tickets, reports, withdrawals, refunds and trips arrive as the old ones are finished.</summary>
internal sealed class DemoWork(DemoEngine engine, DemoPeople people)
{
    private const int Captains = 5, Tickets = 4, Incidents = 2, Withdrawals = 3, Refunds = 2;
    private static readonly Guid Cash = Guid.Parse("8434293b-ae71-4edc-b9fa-1b9348ae078e");
    private readonly Dictionary<string, DemoStaff> staff = [];

    public void Start()
    {
        Keep("a captain applies", 20, "SELECT count(DISTINCT \"CaptainId\") FROM captain_onboarding.document_reviews WHERE \"State\"='Pending'", Captains, ApplyAsync);
        engine.Start(engine.Now.AddSeconds(10), "papers come back", ResendAsync);
        Keep("a rider asks", 30, "SELECT count(*) FROM support.tickets WHERE \"Status\"='Open'", Tickets, AskAsync);
        Keep("a rider reports", 40, "SELECT count(*) FROM safety.incidents WHERE \"Status\"=0", Incidents, ReportAsync);
        Keep("a captain withdraws", 50, "SELECT count(*) FROM payments.payouts WHERE \"Status\"='Pending'", Withdrawals, WithdrawAsync);
        Keep("an accountant refunds", 60, "SELECT count(*) FROM payments.refund_requests WHERE \"Status\"='Pending'", Refunds, RefundAsync);
        foreach (var city in DemoWorld.Cities) engine.Start(engine.Now.AddSeconds(engine.Roll(30, 200)), "rides go on", () => RidesAsync(city));
    }

    /// <summary>Looks every two minutes and adds one when fewer than <paramref name="least"/> wait.</summary>
    private void Keep(string name, int after, string waiting, int least, Func<Task> add)
    {
        engine.Start(engine.Now.AddSeconds(after), name, async () =>
        {
            while (true)
            {
                var few = (long)(await engine.Query(waiting))[0][0]! < least;
                if (few) engine.Start(engine.Now, name, add);
                await engine.After(few ? 25 : 120);
            }
        });
    }

    private static City CityOf(string name) => DemoWorld.Cities.First(c => c.Name == name);
    private DemoRider Rider(City? city = null)
    {
        var one = engine.Pick(people.Riders.Where(r => r.State == "نشط" && (city is null || r.City == city.Name)).ToArray());
        return new(engine, one.Phone, one.Name, CityOf(one.City));
    }

    private async Task ApplyAsync()
    {
        var known = (long)(await engine.Query("SELECT count(*) FROM identity.accounts WHERE \"Role\"='captain' AND \"Phone\" LIKE '+9677029%'"))[0][0]!;
        var n = 90_000 + (int)known; // far from the numbers of the month before
        var captain = new DemoCaptain(engine, $"+9677029{known:00000}", DemoWorld.Man(n), engine.Pick(DemoWorld.Cities), n % 3);
        DateTimeOffset Papers() => new(engine.Now.UtcDateTime.Date.AddDays(engine.Roll(90, 900)), TimeSpan.Zero);
        await captain.Post("captains/me/registration", new { fullName = captain.Name, cityId = captain.City.Id });
        await captain.IdentityAsync(n, Papers(), Papers());
        await captain.VehicleAsync(n, Papers);
    }

    /// <summary>A captain whose paper was refused sends a new photo some minutes later, so nobody waits with nothing left to decide.</summary>
    private async Task ResendAsync()
    {
        while (true)
        {
            var refused = await engine.Query("""
                SELECT a."Phone",a."FullName",d."Kind" FROM captain_onboarding.document_reviews d JOIN identity.accounts a ON a."Id"=d."CaptainId"
                WHERE d."State"='Rejected' AND d."DecidedAt"<now()-interval '5 minutes' AND a."Status"='active' AND a."Phone" LIKE '+967702%'
                AND NOT EXISTS (SELECT 1 FROM captain_onboarding.document_reviews l WHERE l."CaptainId"=d."CaptainId" AND l."Kind"=d."Kind" AND l."SubmittedAt">d."SubmittedAt")
                """);
            foreach (var papers in refused.GroupBy(row => (Phone: (string)row[0]!, Name: (string)row[1]!)))
                engine.Start(engine.Now, "a paper comes back", async () =>
                {
                    var captain = new DemoCaptain(engine, papers.Key.Phone, papers.Key.Name, DemoWorld.Cities[0], 0);
                    foreach (var kind in papers.Select(row => (string)row[2]!).Distinct())
                    {
                        var photo = await captain.UploadAsync("captains/me/documents/upload", kind.StartsWith("vehicle") ? "vehicleDocument" : "identity", 900_000 + engine.Roll(0, 40_000));
                        await captain.Post("captains/me/documents", new { kind, uploadId = photo, expiresAt = new DateTimeOffset(engine.Now.UtcDateTime.Date.AddDays(engine.Roll(200, 900)), TimeSpan.Zero) });
                    }
                });
            await engine.After(120);
        }
    }

    private async Task AskAsync()
    {
        var who = Rider(); var ask = engine.Pick(DemoStory.RiderAsks);
        var body = new JsonObject { ["subject"] = ask.Subject, ["category"] = ask.Category, ["message"] = ask.Words };
        if (ask.Category == "trip" && (await who.Get("trips?limit=1"))["items"]!.AsArray().FirstOrDefault() is { } trip) body["tripId"] = (Guid)trip["id"]!;
        if (engine.Chance(.5)) body["attachmentIds"] = new JsonArray(await who.UploadAsync("attachments/uploads", "ticket", 950_000 + engine.Roll(0, 40_000)));
        await who.Post("tickets", body);
    }

    private async Task ReportAsync()
    {
        var (category, words) = engine.Pick(new[] { ("accident", "احتكاك بسيط بسيارة أخرى ولا توجد إصابات"), ("other", "الكابتن طلب مبلغًا أعلى من الأجرة"), ("other", "وجدت هاتفًا في المقعد الخلفي") });
        await Rider().Post("incidents", new { category, description = words });
    }

    private async Task WithdrawAsync()
    {
        var one = engine.Pick(people.Captains.Where(c => c.State == "معتمد").ToArray());
        var captain = new DemoCaptain(engine, one.Phone, one.Name, CityOf(one.City), 0);
        var rials = (long)(await captain.Get("wallet"))["available"]!["minorUnits"]! / 100;
        if (rials < 1000) return; // the next look asks someone else
        var provider = engine.Pick((await captain.Get("payment-providers/available"))["items"]!.AsArray().Where(p => (bool)p!["enabled"]!).ToArray())!;
        var purse = await captain.Post("payout-methods", new { providerId = (Guid)provider["id"]!, accountPhone = captain.Phone });
        await captain.Post("withdrawals", new { amount = new { minorUnits = rials / 200 * 100 * 100, currency = "YER" }, payoutMethodId = (Guid)purse["id"]! });
    }

    private async Task RefundAsync()
    {
        var login = engine.Pick(people.Staff.Where(s => s.Role == "accountant").ToArray());
        if (!staff.TryGetValue(login.Email, out var desk))
            staff[login.Email] = desk = new(engine, login.Name, login.Email, login.Password, login.TotpSecret, CityOf(login.City), login.Role);
        var paid = (await desk.All("payments", 100)).Where(p => (string?)p["kind"] == "fare" && (string)p["status"]! == "succeeded" && (long)p["amount"]!["minorUnits"]! > 50_000).ToArray();
        if (paid.Length == 0) return;
        try
        {
            await desk.Post("refunds", new { paymentId = (Guid)engine.Pick(paid)["id"]!, amount = new { minorUnits = 20_000, currency = "YER" }, reasonCode = engine.Pick(new[] { "wrong_amount", "service" }), refundMethod = "wallet" });
        }
        catch (DemoFault e) when (e.Status == 409) { } // already given back
    }

    /// <summary>Someone books every few minutes, less at night, so the dashboard, the map and the reports of today are never empty.</summary>
    private async Task RidesAsync(City city)
    {
        while (true)
        {
            engine.Start(engine.Now, "a rider books", () => BookAsync(city));
            var night = engine.Now.AddHours(3).Hour is < 6;
            await engine.After(engine.Roll(300, 700) / Math.Max(.35, city.Share) * (night ? 3 : 1));
        }
    }

    private async Task BookAsync(City city)
    {
        var rider = Rider(city);
        var from = engine.Pick(city.Places); var to = engine.Pick(city.Places.Where(p => p != from).ToArray());
        async Task<JsonNode> Find(Place place) => (await rider.Post("locations/search", new { query = place.Name }))["items"]!.AsArray()[0]!.DeepClone();
        try
        {
            var (pickup, destination) = (await Find(from), await Find(to));
            var quote = (await rider.Post("fare-quotes/options", new { pickup, destination }))["quotes"]!.AsArray().FirstOrDefault(q => (bool)q!["available"]!);
            if (quote is null) return;
            await rider.Post("trips", new JsonObject { ["quoteId"] = (Guid)quote["id"]!, ["paymentMethodId"] = Cash, ["pickup"] = pickup.DeepClone(), ["destination"] = destination.DeepClone() });
        }
        catch (DemoFault e) when (e.Status is 400 or 403 or 404 or 409) { } // a rider without a name or suspended by staff, no car is near, or this rider already has a trip
    }
}
