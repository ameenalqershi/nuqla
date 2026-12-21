using System.Text.Json.Nodes;

namespace Demo;

internal sealed partial class DemoStory
{
    private readonly Dictionary<string, JsonNode> addresses = [];
    private static readonly string[] Kind = ["كابتن محترم وقيادة هادئة", "وصل في الوقت تمامًا", "السيارة نظيفة ومكيفة", "شكرًا على حسن التعامل", "رحلة ممتازة"];
    private static readonly string[] Fair = ["الرحلة جيدة لكن تأخر قليلًا", "السيارة تحتاج تنظيفًا", "مقبول"];
    private static readonly string[] Harsh = ["قيادة سريعة ومزعجة", "تأخر كثيرًا ولم يعتذر", "السيارة غير نظيفة", "سلك طريقًا أطول"];

    private async Task<JsonNode> FindAsync(DemoPhone who, Place place)
    {
        if (addresses.TryGetValue(place.Name, out var known)) return known.DeepClone();
        var found = (await who.Post("locations/search", new { query = place.Name }))["items"]!.AsArray()[0]!;
        addresses[place.Name] = found.DeepClone();
        return found.DeepClone();
    }
    private static (double Lat, double Lng) Point(JsonNode address) => ((double)address["point"]!["latitude"]!, (double)address["point"]!["longitude"]!);
    private static object Geo((double Lat, double Lng) p) => new { latitude = Math.Round(p.Lat, 6), longitude = Math.Round(p.Lng, 6) };

    private DemoRider? Someone()
    {
        var free = riders.Where(r => r.Id != default && !r.Busy && !r.Closed).ToArray();
        // Regular customers ride more often than the rest.
        return free.Length == 0 ? null : free[(int)(Math.Pow(engine.Dice.NextDouble(), 1.8) * free.Length)];
    }

    private async Task RideAsync()
    {
        if (Someone() is not { } rider) return;
        rider.Busy = true;
        try { await RideAsync(rider, engine.Dice.NextDouble()); }
        finally { rider.Busy = false; }
    }

    /// <param name="fate">Decides how the trip goes: most end well.</param>
    private async Task<JsonNode?> RideAsync(DemoRider rider, double fate, bool hold = false, (Place From, Place To)? route = null)
    {
        var from = route?.From ?? engine.Pick(rider.City.Places); var to = route?.To ?? engine.Pick(rider.City.Places.Where(p => p != from).ToArray());
        var (pickup, destination) = (await FindAsync(rider, from), await FindAsync(rider, to));
        var coupon = engine.Chance(.12) ? engine.Pick(new[] { "NUQLA20", "AHLAN", "WEEKEND10" }) : null;
        if (coupon is not null && !(bool)(await rider.Post("coupons/check", new { code = coupon }))["eligible"]!) coupon = null;
        var ask = new { pickup, destination };
        JsonNode? quote = null;
        try
        {
            var quotes = (await rider.Post("fare-quotes/options", ask))["quotes"]!.AsArray().Where(q => (bool)q!["available"]!).ToArray();
            if (quotes.Length > 0) quote = quotes[Math.Min(quotes.Length - 1, engine.Chance(.65) ? 0 : engine.Roll(0, 3))];
        }
        catch (DemoFault e) when (e.Status is 404 or 409 && coupon is null) { } // nobody is near: the rider sees it and leaves
        if (quote is null) return null;
        // Some only wanted to know the price.
        if (!hold && engine.Chance(.06)) return null;
        await engine.After(engine.Roll(8, 70));
        var booking = new JsonObject { ["quoteId"] = Id(quote), ["paymentMethodId"] = Cash, ["pickup"] = pickup.DeepClone(), ["destination"] = destination.DeepClone() };
        if (coupon is not null)
        {
            var discount = await rider.Post("coupons/check", new { code = coupon, quoteId = Id(quote) });
            if ((bool)discount["eligible"]!) { booking["couponCode"] = coupon; booking["couponDiscount"] = discount["discount"]!.DeepClone(); }
        }
        JsonNode trip;
        try { trip = await rider.Post("trips", booking); }
        catch (DemoFault e) when (e.Status == 409) { Note("book", e); return null; } // the last near car was taken meanwhile
        var id = Id(trip);
        if (fate > .985) { await engine.After(engine.Roll(3, 15)); await CancelAsync(rider, id, "plans_changed"); return null; }
        var captain = await AssignAsync(id, rider, fate);
        if (captain is null) return null;
        try { return await DriveAsync(captain, rider, id, fate, hold); }
        finally { captain.Leave(id); }
    }

    private async Task<DemoCaptain?> AssignAsync(Guid trip, DemoRider rider, double fate)
    {
        var asked = engine.Now; var vain = 0;
        while (engine.Now - asked < TimeSpan.FromMinutes(fate > .95 ? 2 : 6))
        {
            List<object?[]> offer = [];
            await engine.WorkersAsync("offer", async () => (offer = await engine.Query("SELECT \"Id\",\"CaptainId\" FROM dispatch.offers WHERE \"TripId\"=$1 AND \"State\"='Pending' AND \"ExpiresAt\">$2", trip, engine.Now)).Count > 0, vain == 0 ? 9 : 4, false);
            // Everyone near has been asked: the rider waits a little and gives up.
            if (offer.Count == 0) { if (++vain > 9) break; await engine.After(4); continue; }
            vain = 0;
            var captain = captains.Single(c => c.Id == (Guid)offer[0][1]!);
            await engine.After(engine.Roll(3, 9));
            var seen = (await captain.Get("offers"))["items"]!.AsArray().FirstOrDefault(o => Id(o!) == (Guid)offer[0][0]!);
            if (seen is null) continue;
            if (engine.Chance(.14 - captain.Care * .09))
            { await captain.Post($"offers/{Id(seen)}/reject", new { reasonCode = engine.Pick(new[] { "too_far", "destination", "vehicle_problem", "other" }) }, Version(seen)); await engine.After(2); continue; }
            if (engine.Chance(.07)) { await engine.After(22); continue; } // did not look at the phone
            captain.Take(trip);
            try { await captain.Post($"offers/{Id(seen)}/accept", null, Version(seen)); return captain; }
            catch (DemoFault e) when (e.Status == 409) { captain.Leave(trip); await engine.After(3); }
            catch { captain.Leave(trip); throw; }
        }
        await CancelAsync(rider, trip, "long_wait");
        return null;
    }

    private async Task CancelAsync(DemoPhone who, Guid trip, string reason)
    {
        var quote = await who.Post($"trips/{trip}/cancellation-quote", new { reasonCode = reason });
        await who.Post($"trips/{trip}/actions", new { action = "cancel", reasonCode = reason, cancellationQuoteId = Id(quote) }, (long)quote["tripVersion"]!);
    }

    private async Task<JsonNode?> DriveAsync(DemoCaptain captain, DemoRider rider, Guid id, double fate, bool hold)
    {
        var trip = await rider.Get($"trips/{id}");
        var (from, to) = (Point(trip["pickup"]!), Point(trip["destination"]!));
        var start = captain.At;
        var minutes = Math.Clamp(DemoWorld.Meters(start, from) / 600, 2, 9);
        for (var step = 1; step <= 2; step++)
        {
            await engine.After(minutes * 20);
            await captain.MoveAsync((start.Lat + (from.Lat - start.Lat) * step / 3, start.Lng + (from.Lng - start.Lng) * step / 3), 9);
            if (step == 1 && fate > .94 && fate <= .97)
            {
                if (fate > .965 && await ReplaceAsync(captain, id) is { } other) return await Continue(other);
                await CancelAsync(fate > .955 ? captain : rider, id, fate > .955 ? "plans_changed" : "long_wait"); return null;
            }
        }
        await engine.After(minutes * 20);
        await captain.MoveAsync(from);
        trip = await captain.Post($"trips/{id}/actions", new { action = "arrive" }, Version(await captain.Get($"trips/{id}")));
        if (engine.Chance(.15)) await rider.Post($"trips/{id}/contact", new { party = "captain" });
        if (fate is > .92 and <= .94)
        {
            // Nobody came: the captain waits the full time and reports it.
            for (var wait = 0; wait < 3; wait++) { await engine.After(130); await captain.MoveAsync(from); }
            await captain.Post($"trips/{id}/contact", new { party = "rider" });
            await captain.Post($"trips/{id}/actions", new { action = "noShow" }, Version(trip)); return null;
        }
        await engine.After(engine.Roll(30, 200));
        await captain.MoveAsync(from);
        if (engine.Chance(.04)) await captain.RefusedAsync(HttpMethod.Post, $"trips/{id}/actions", new { action = "start", startCode = "000000" }, Version(trip));
        var code = (string)(await rider.Get($"trips/{id}/start-code"))["code"]!;
        trip = await captain.Post($"trips/{id}/actions", new { action = "start", startCode = code }, Version(trip));
        if (engine.Chance(.07)) { await rider.Post($"trips/{id}/share"); if (engine.Chance(.3)) await rider.SendAsync(HttpMethod.Delete, $"trips/{id}/share"); }
        var metres = DemoWorld.Meters(from, to); var speed = engine.Roll(11, 17); var steps = Math.Max(2, (int)Math.Ceiling(metres / (speed * 28)));
        var alarm = fate is > .905 and <= .92 ? engine.Roll(1, steps + 1) : 0;
        for (var step = 1; step <= steps; step++)
        {
            await engine.After(28);
            await captain.MoveAsync((from.Lat + (to.Lat - from.Lat) * step / steps, from.Lng + (to.Lng - from.Lng) * step / steps), speed);
            if (step == alarm) await ReportAsync(fate > .915 ? captain : rider, id, fate > .91);
        }
        trip = await captain.Post($"trips/{id}/actions", new { action = "complete" }, Version(await captain.Get($"trips/{id}")));
        captain.At = to;
        await engine.After(engine.Roll(15, 90));
        await PayAsync(captain, rider, trip, hold);
        captain.Leave(id);
        await engine.After(engine.Roll(20, 600));
        await RateAsync(captain, rider, id, fate);
        return trip;

        async Task<JsonNode?> Continue(DemoCaptain next) { try { return await DriveAsync(next, rider, id, .5, hold); } finally { next.Leave(id); } }
    }

    /// <summary>The captain cannot come: staff choose another near one, who must accept.</summary>
    private async Task<DemoCaptain?> ReplaceAsync(DemoCaptain captain, Guid trip)
    {
        var desk = Desk("supervisor", captain.City);
        var other = (await desk.Get($"trips/{trip}/candidates"))["items"]!.AsArray().Where(c => (bool)c!["available"]!)
            .Select(c => captains.SingleOrDefault(x => x.Id == (Guid)c!["captainId"]!)).FirstOrDefault(c => c is { Busy: false } && c != captain);
        if (other is null) return null;
        other.Take(trip);
        try
        {
            await desk.Post($"trips/{trip}/reassign", new { captainId = other.Id, reasonCode = engine.Pick(new[] { "captain_unavailable", "vehicle_problem", "rider_request" }), notes = "تعطلت سيارة الكابتن" }, Version(await desk.Get($"trips/{trip}")));
            captain.Leave(trip);
            await engine.After(4);
            var offer = (await other.Get("offers"))["items"]!.AsArray().Single(o => (Guid)o!["tripId"]! == trip)!;
            await other.Post($"offers/{Id(offer)}/accept", null, Version(offer));
            return other;
        }
        catch { other.Leave(trip); throw; }
    }

    private async Task ReportAsync(DemoMember who, Guid trip, bool urgent)
    {
        var (kind, words) = urgent && engine.Chance(.5) ? ("sos", "أحتاج مساعدة الآن") : engine.Pick(new[]
            { ("accident", "حادث بسيط مع سيارة أخرى ولا توجد إصابات"), ("other", "الكابتن يقود بسرعة كبيرة"), ("other", "الراكب يتصرف بشكل غير لائق"), ("other", "توقفنا في مكان غير آمن") });
        await who.Post("incidents", new { tripId = trip, category = kind, description = words });
        if (kind == "sos" && engine.Chance(.3)) { await engine.After(1); await who.Post("incidents", new { tripId = trip, category = kind, description = "أرجو الإسراع" }); }
    }

    private async Task PayAsync(DemoCaptain captain, DemoRider rider, JsonNode trip, bool hold)
    {
        var id = Id(trip); var paid = false;
        if (rider.Wallet && engine.Chance(.75))
            try
            {
                var fresh = await rider.Get($"trips/{id}");
                var amount = fresh["finalFare"]!.DeepClone();
                if (fresh["discount"] is { } less) amount["minorUnits"] = Minor(amount) - Minor(less);
                var balance = Minor((await rider.Get("wallet"))["available"]!);
                var direct = balance < Minor(amount) && engine.Chance(.5);
                if (balance >= Minor(amount) * 11 / 10 || direct)
                {
                    var methods = (await rider.Get("payment-methods"))["items"]!.AsArray();
                    var method = engine.Pick(methods.Where(m => (bool)m!["enabled"]! && (string)m["kind"]! == (direct ? "provider" : "wallet")).ToArray())!;
                    var payment = await rider.Post("payments", new { tripId = id, paymentMethodId = Id(method), amount });
                    await engine.After(5);
                    await engine.WorkersAsync("payment", async () => (string)(payment = await rider.Get($"payments/{Id(payment)}"))["status"]! != "pending", 8, false);
                    paid = (string)payment["status"]! == "succeeded";
                    if (paid && rider.Generous > .6 && (await engine.Query("SELECT 1 FROM payments.auto_tips WHERE \"RiderId\"=$1 AND \"BasisPoints\">0", rider.Id)).Count == 0 && Minor((await rider.Get("wallet"))["available"]!) >= 20000) await rider.Post("tips", new { tripId = id, amount = Yer(engine.Pick(new[] { 50, 100, 150, 200 })) });
                }
            }
            // The fare may still be settled in cash.
            catch (DemoFault e) when (e.Status is 409 or 400) { Note("pay electronically", e); }
        // Now and then a captain forgets to confirm the cash.
        if (!paid && !(engine.Chance(.015) && !hold)) await captain.Post($"trips/{id}/cash-confirmation", null, Version(await captain.Get($"trips/{id}")));
    }

    private void Note(string step, DemoFault e)
    {
        var key = $"{step} (then handled) {e.Status} {e.Code}";
        engine.Faults[key] = engine.Faults.TryGetValue(key, out var old) ? (old.Times + 1, old.First) : (1, e.Message);
    }

    private async Task RateAsync(DemoCaptain captain, DemoRider rider, Guid trip, double fate)
    {
        if (engine.Chance(.7))
        {
            var bad = fate is > .905 and <= .92;
            var score = bad ? engine.Roll(1, 3) : engine.Chance(.35 + captain.Care * .6) ? 5 : engine.Chance(.75) ? 4 : engine.Roll(2, 4);
            var words = !engine.Chance(.4) ? null : score >= 5 ? engine.Pick(Kind) : score >= 4 ? engine.Pick(Fair) : engine.Pick(Harsh);
            await rider.Post($"trips/{trip}/rating", words is null ? new { score } : new { score, comment = words });
        }
        if (engine.Chance(.6)) await captain.Post($"trips/{trip}/rating", new { score = engine.Chance(.85) ? 5 : engine.Roll(2, 5) });
    }
}
