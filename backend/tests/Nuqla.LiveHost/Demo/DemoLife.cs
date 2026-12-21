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
        var me = await captain.Get("captains/me");
        if ((string)me["availability"]! is "busy") return; // a trip of the story is still theirs
        captain.At = Near(captain.City, captain.City.Places[engine.Roll(0, captain.City.Places.Length)]);
        if ((string)me["availability"]! != "online") await captain.AvailableAsync(new { state = "online" });
        captain.Sequence = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var seen = DateTimeOffset.MinValue;
        while (true)
        {
            if (DateTimeOffset.UtcNow - seen > TimeSpan.FromSeconds(60))
            { await captain.MoveAsync((captain.At.Lat + (engine.Dice.NextDouble() - .5) * .002, captain.At.Lng + (engine.Dice.NextDouble() - .5) * .002), 6); seen = DateTimeOffset.UtcNow; }
            var offer = (await captain.Get("offers"))["items"]!.AsArray().FirstOrDefault();
            if (offer is null) { await engine.After(4); continue; }
            await engine.After(3);
            try { await captain.Post($"offers/{(Guid)offer["id"]!}/accept", null, (long)offer["version"]!); }
            catch (DemoFault e) when (e.Status is 404 or 409 or 412) { continue; }
            try { await DriveAsync(captain, (Guid)offer["tripId"]!); }
            catch (DemoFault e) when (e.Status is 409 or 412) { } // the rider cancelled
        }
    }

    private async Task DriveAsync(DemoCaptain captain, Guid id)
    {
        var trip = await captain.Get($"trips/{id}");
        var (from, to) = (Point(trip["pickup"]!), Point(trip["destination"]!)); var start = captain.At;
        for (var step = 1; step <= 6; step++) { await engine.After(6); await captain.MoveAsync(Between(start, from, step / 6.0), 9); }
        trip = await captain.Post($"trips/{id}/actions", new { action = "arrive" }, (long)(await captain.Get($"trips/{id}"))["version"]!);
        await engine.After(20);
        var rows = await engine.Query("SELECT \"Phone\",\"FullName\" FROM identity.accounts WHERE \"Id\"=$1", (Guid)trip["riderId"]!);
        var rider = new DemoMember(engine, "rider", (string)rows[0][0]!, (string)rows[0][1]!);
        var code = (string)(await rider.Get($"trips/{id}/start-code"))["code"]!;
        await captain.MoveAsync(from);
        trip = await captain.Post($"trips/{id}/actions", new { action = "start", startCode = code }, (long)trip["version"]!);
        var steps = Math.Max(3, (int)(DemoWorld.Meters(from, to) / 250));
        for (var step = 1; step <= steps; step++) { await engine.After(10); await captain.MoveAsync(Between(from, to, step / (double)steps), 25); }
        await captain.Post($"trips/{id}/actions", new { action = "complete" }, (long)(await captain.Get($"trips/{id}"))["version"]!);
        captain.At = to;
        await engine.After(60); // time to pay from the wallet
        trip = await captain.Get($"trips/{id}");
        if ((string)trip["paymentStatus"]! == "pending") await captain.Post($"trips/{id}/cash-confirmation", null, (long)trip["version"]!);
    }

    private (double, double) Near(City city, Place place) => (place.Lat + (engine.Dice.NextDouble() - .5) * .01, place.Lng + (engine.Dice.NextDouble() - .5) * .01);
    private static (double Lat, double Lng) Point(System.Text.Json.Nodes.JsonNode a) => ((double)a["point"]!["latitude"]!, (double)a["point"]!["longitude"]!);
    private static (double, double) Between((double Lat, double Lng) a, (double Lat, double Lng) b, double part) => (a.Lat + (b.Lat - a.Lat) * part, a.Lng + (b.Lng - a.Lng) * part);
}
