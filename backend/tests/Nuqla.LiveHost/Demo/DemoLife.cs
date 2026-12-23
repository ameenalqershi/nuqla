namespace Demo;

/// <summary>Keeps a served demo alive in real time: some captains stay on the map, and whoever books — also
/// you, from the app — is answered, driven and charged in cash.</summary>
internal sealed class DemoLife(DemoEngine engine, DemoPeople people)
{
    private static readonly Guid Cash = Guid.Parse("8434293b-ae71-4edc-b9fa-1b9348ae078e");
    private readonly Dictionary<Guid, DemoCaptain> captains = [];

    public void Start()
    {
        foreach (var city in DemoWorld.Cities)
            foreach (var login in people.Captains.Where(c => c.City == city.Name && c.State == "معتمد").Take(city.Share > .5 ? 8 : 3))
            {
                var captain = new DemoCaptain(engine, login.Phone, login.Name, city, 0);
                engine.Start(engine.Now.AddSeconds(engine.Roll(0, 20)), "captain", () => WaitAsync(captain));
            }
        new DemoWork(engine, people).Start();
        new DemoColleague(engine, people).Start();
        engine.Start(engine.Now.AddSeconds(5), "faults", async () =>
        {
            var shown = 0;
            while (true)
            {
                await engine.After(15);
                lock (engine.Faults) { foreach (var fault in engine.Faults.Skip(shown)) Console.WriteLine($"{fault.Key}: {fault.Value.First.Split('\n')[0]}"); shown = engine.Faults.Count; }
            }
        });
    }

    private async Task WaitAsync(DemoCaptain captain)
    {
        System.Text.Json.Nodes.JsonNode me;
        while (true) // a demo started twice in a minute must wait for its next sign-in code
            try { me = await captain.Get("captains/me"); break; }
            catch (DemoFault e) when (e.Status == 429) { await engine.After(30); }
        var id = (Guid)me["id"]!;
        if ((string)me["availability"]! is "busy")
        {
            // The demo was stopped during this trip: go on from where the car stood.
            var open = await engine.Query("SELECT t.\"Id\",l.\"Latitude\",l.\"Longitude\" FROM trips.trips t JOIN geography.captain_locations l ON l.\"CaptainId\"=t.\"CaptainId\" WHERE t.\"CaptainId\"=$1 AND t.\"Status\" IN ('Assigned','Arriving','Arrived','InProgress') LIMIT 1", id);
            if (open.Count == 0) return;
            captain.At = ((double)open[0][1]!, (double)open[0][2]!);
            captain.Sequence = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            try { await DriveAsync(captain, (Guid)open[0][0]!); } catch (DemoFault e) when (e.Status is 409 or 412) { }
            me = await captain.Get("captains/me");
        }
        captain.At = Near(captain.City, captain.City.Places[engine.Roll(0, captain.City.Places.Length)]);
        if ((string)me["availability"]! != "online") await captain.AvailableAsync(new { state = "online" });
        captain.Sequence = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var seen = DateTimeOffset.MinValue;
        while (true)
        {
            if (await HeldAsync("l.\"CaptainId\"=$1", id)) { await engine.After(15); continue; }
            if (DateTimeOffset.UtcNow - seen > TimeSpan.FromSeconds(60))
            { await captain.MoveAsync((captain.At.Lat + (engine.Dice.NextDouble() - .5) * .002, captain.At.Lng + (engine.Dice.NextDouble() - .5) * .002), 6); seen = DateTimeOffset.UtcNow; }
            var offer = (await captain.Get("offers"))["items"]!.AsArray().FirstOrDefault();
            if (offer is null) { await engine.After(4); continue; }
            // A person who holds a phone gets time to read the same offer first.
            var rival = await HeldAsync("l.\"CaptainId\" IN (SELECT o.\"CaptainId\" FROM dispatch.offers o WHERE o.\"TripId\"=$1 AND o.\"State\"='Pending')", (Guid)offer["tripId"]!);
            await engine.After(rival ? 14 : 3);
            try { await captain.Post($"offers/{(Guid)offer["id"]!}/accept", null, (long)offer["version"]!); }
            catch (DemoFault e) when (e.Status is 404 or 409 or 412) { continue; }
            try { await DriveAsync(captain, (Guid)offer["tripId"]!); }
            catch (DemoFault e) when (e.Status is 409 or 412) { } // the rider cancelled
        }
    }

    /// <summary>Whether a real phone reported for one of these captains lately. The demo's own reports always
    /// carry the same accuracy and heading.</summary>
    private async Task<bool> HeldAsync(string which, Guid id) => (await engine.Query(
        "SELECT 1 FROM geography.captain_locations l WHERE l.\"RecordedAt\">now()-interval '2 minutes' AND NOT (l.\"AccuracyMeters\"=8 AND l.\"HeadingDegrees\" IS NOT DISTINCT FROM 90) AND " + which, id)).Count > 0;

    private async Task DriveAsync(DemoCaptain captain, Guid id)
    {
        var trip = await captain.Get($"trips/{id}");
        var (from, to) = (Point(trip["pickup"]!), Point(trip["destination"]!)); var start = captain.At;
        if ((string)trip["status"]! is "assigned" or "arriving")
        {
            for (var step = 1; step <= 9; step++) { await engine.After(4); await captain.MoveAsync(DemoStreets.Along(start, from, step / 9.0), 9); }
            trip = await captain.Post($"trips/{id}/actions", new { action = "arrive" }, (long)(await captain.Get($"trips/{id}"))["version"]!);
        }
        if ((string)trip["status"]! == "arrived")
        {
            await engine.After(20);
            var rows = await engine.Query("SELECT \"Phone\",\"FullName\" FROM identity.accounts WHERE \"Id\"=$1", (Guid)trip["riderId"]!);
            var rider = new DemoMember(engine, "rider", (string)rows[0][0]!, (string)rows[0][1]!);
            var code = (string)(await rider.Get($"trips/{id}/start-code"))["code"]!;
            await captain.MoveAsync(from);
            trip = await captain.Post($"trips/{id}/actions", new { action = "start", startCode = code }, (long)trip["version"]!);
            start = from;
        }
        var steps = Math.Max(3, (int)(DemoWorld.Meters(start, to) / 100));
        for (var step = 1; step <= steps; step++) { await engine.After(4); await captain.MoveAsync(DemoStreets.Along(start, to, step / (double)steps), 25); }
        await captain.Post($"trips/{id}/actions", new { action = "complete" }, (long)(await captain.Get($"trips/{id}"))["version"]!);
        captain.At = to;
        await engine.After(60); // time to pay from the wallet
        trip = await captain.Get($"trips/{id}");
        if ((string)trip["paymentStatus"]! == "pending") await captain.Post($"trips/{id}/cash-confirmation", null, (long)trip["version"]!);
    }

    private (double, double) Near(City city, Place place) => (place.Lat + (engine.Dice.NextDouble() - .5) * .01, place.Lng + (engine.Dice.NextDouble() - .5) * .01);
    private static (double Lat, double Lng) Point(System.Text.Json.Nodes.JsonNode a) => ((double)a["point"]!["latitude"]!, (double)a["point"]!["longitude"]!);
}
