using System.Text.Json.Nodes;

namespace Demo;

internal sealed partial class DemoStory
{
    private async Task<JsonNode> TopUpAsync(DemoRider rider, long rials, bool wait = true, bool usual = false)
    {
        var provider = engine.Pick(usual ? (await rider.Get("payment-providers/available"))["items"]!.AsArray().Where(p => (bool)p!["enabled"]!).Take(1).ToArray() : (await rider.Get("payment-providers/available"))["items"]!.AsArray().Where(p => (bool)p!["enabled"]!).ToArray())!;
        var quote = await rider.Post("wallet/top-up-quotes", new { amount = Yer(rials), paymentMethodId = Id(provider) });
        var made = await rider.Post("wallet/top-ups", new { quoteId = Id(quote) });
        if (!wait) return made;
        await engine.After(5);
        return await rider.Get($"payments/{Id(made)}");
    }

    private async Task SendMoneyAsync(DemoRider from, DemoRider to, long rials, string? words)
    {
        var quote = await from.Post("wallet/transfer-quotes", words is null ? new { recipientPhone = to.Phone, amount = Yer(rials) } : new { recipientPhone = to.Phone, amount = Yer(rials), notes = words });
        await from.Post("wallet/transfers", new { quoteId = Id(quote) });
    }

    /// <summary>Everyday money: topping up again, sending to a friend, and what the risk watch must notice.</summary>
    private async Task WalletsAsync(int day)
    {
        var active = riders.Where(r => r.Wallet && r.Id != default && !r.Closed && !r.Busy).ToArray();
        if (active.Length < 4) return;
        for (var i = 0; i < 2; i++)
        {
            var from = engine.Pick(active); var to = engine.Pick(active);
            if (from != to && Minor((await from.Get("wallet"))["available"]!) > 250_000) await SendMoneyAsync(from, to, engine.Roll(2, 20) * 100, engine.Pick<string?>([null, "شكرًا", "حق الغداء", "أجرة المشوار"]));
        }
        var one = engine.Pick(active);
        foreach (var rider in active.Where(r => r != one && engine.Chance(.16))) await TopUpAsync(rider, engine.Roll(4, 40) * 500);
        switch (day % 5)
        {
            case 0: await TopUpAsync(one, 1013); break; // the provider refuses
            case 1: await TopUpAsync(one, 2014, false); break; // the provider never answers, so it lapses
            case 2 when day > 1: // paid twice by mistake
                await TopUpAsync(one, 6000, usual: true); await engine.After(40); await TopUpAsync(one, 6000, usual: true); break;
            case 3: // topped up, and nearly all of it sent away at once
                var friend = engine.Pick(active.Where(r => r != one).ToArray());
                if ((string)(await TopUpAsync(one, 30000))["status"]! == "succeeded") { await engine.After(200); await SendMoneyAsync(one, friend, 28000, null); }
                break;
            case 4: for (var i = 0; i < 6; i++) { await TopUpAsync(one, 5013); await engine.After(90); } break; // keeps failing
        }
    }

    /// <summary>Two captains use one wallet number now and then, which the risk watch must notice.</summary>
    private string Purse(DemoCaptain captain) { var n = captains.IndexOf(captain); return n % 20 == 3 ? captains[n - 1].Phone : captain.Phone; }

    /// <summary>Small withdrawals for a while, then everything at once.</summary>
    private async Task SaverAsync(DemoCaptain captain)
    {
        var balance = Minor((await captain.Get("wallet"))["available"]!) / 100;
        if (captain.Small < 3 && balance >= 500) { await WithdrawAsync(captain, 500); captain.Small++; }
        else if (captain.Small >= 3 && balance >= 5200) { await WithdrawAsync(captain, balance / 100 * 100); captain.Small = 0; }
    }

    /// <summary>The same two people, trip after trip before dawn: coupons and weekly goals would pay for it.</summary>
    private async Task PairAsync(int day)
    {
        var captain = captains.FirstOrDefault(c => c.Approved && c.City == DemoWorld.Cities[0] && c.Category == 0 && !c.OnDuty && !c.Busy);
        var rider = riders.FirstOrDefault(r => r.City == DemoWorld.Cities[0] && r.Id != default && !r.Closed && !r.Busy && !r.Wallet);
        if (captain is null || rider is null) return;
        (captain.OnDuty, rider.Busy) = (true, true);
        try
        {
            Place a = DemoWorld.Cities[0].Places[6], b = DemoWorld.Cities[0].Places[14];
            await captain.AvailableAsync(new { state = "online" }); await captain.MoveAsync(Near(a, 300));
            for (int i = 0, done = 0; i < 9 && done < 5; i++)
            {
                await captain.MoveAsync(captain.At);
                if (await RideAsync(rider, .5, true, done % 2 == 0 ? (a, b) : (b, a)) is not null) done++;
                await engine.After(60);
            }
            while (captain.Busy) await engine.After(60);
            if (captain.Approved) await captain.AvailableAsync(new { state = "offline" });
        }
        finally { (captain.OnDuty, rider.Busy) = (false, false); }
    }

    private async Task WithdrawAsync(DemoCaptain captain, long? exact = null)
    {
        // One request at a time: the next one waits for the accountant.
        if ((await captain.All("withdrawals")).Any(w => (string)w["status"]! is "pending" or "processing" or "approved")) return;
        if (captain.Payout is null)
        {
            var provider = engine.Pick((await captain.Get("payment-providers/available"))["items"]!.AsArray().Where(p => (bool)p!["enabled"]!).ToArray())!;
            captain.Payout = Id(await captain.Post("payout-methods", new { providerId = Id(provider), accountPhone = Purse(captain) }));
        }
        var balance = Minor((await captain.Get("wallet"))["available"]!) / 100;
        if (balance < (exact ?? 1000)) return;
        var amount = exact is { } e && e <= balance ? e : engine.Chance(.3) ? balance / 100 * 100 : Math.Max(500, balance / 200 * 100);
        if (amount % 100 is 13 or 14 && exact is null) amount -= 20;
        try { await captain.Post("withdrawals", new { amount = Yer(amount), payoutMethodId = captain.Payout }); }
        // Their wallet company was stopped: next time they add another one.
        catch (DemoFault refusal) when (refusal.Status == 409) { Note("withdraw", refusal); captain.Payout = null; }
    }

    /// <summary>The accountant's day: withdrawals, refunds and matching, always in their own city.</summary>
    private async Task AccountsAsync(City city, bool last)
    {
        var desk = staff.Where(s => s.Role == "accountant" && s.City == city).ToArray();
        foreach (var row in await desk[0].All("withdrawals"))
            if ((string)row["status"]! == "pending" && !(last && engine.Chance(.6)))
            {
                var refuse = engine.Chance(.12);
                await desk[0].Post($"withdrawals/{Id(row)}/decision", refuse ? new { decision = "reject", reasonCode = "wrong_account" } : new { decision = "approve" }, Version(row));
            }
        var paid = (await desk[0].All("payments", 100)).Where(p => (string?)p["kind"] == "fare" && (string)p["status"]! == "succeeded" && Minor(p["amount"]!) > 50_000).ToArray();
        if (paid.Length > 0 && (last || engine.Chance(.7)))
        {
            var payment = engine.Pick(paid); var part = engine.Chance(.5) ? Minor(payment["amount"]!) / 200 * 100 : 20_000;
            try
            {
                var refund = await desk[0].Post("refunds", new { paymentId = Id(payment), amount = new { minorUnits = part, currency = "YER" }, reasonCode = engine.Pick(new[] { "duplicate", "trip_cancelled", "wrong_amount", "service" }), refundMethod = engine.Chance(.5) ? "original" : "wallet" });
                if (!last) await desk[1].Post($"refunds/{Id(refund)}/decision", engine.Chance(.2) ? new { decision = "reject", reasonCode = "not_justified" } : new { decision = "approve" }, Version(refund));
            }
            catch (DemoFault e) when (e.Status == 409) { Note("refund", e); } // already given back
        }
        foreach (var row in (await desk[1].All("reconciliations", 100)).Where(r => (string)r["status"]! == "matched").Take(last ? 2 : 12))
            await desk[1].Post($"reconciliations/{Id(row)}/decision", new { decision = "approve" }, Version(row));
    }

    /// <summary>The week's cash: one accountant proposes, another decides, and the captain pays the commission.</summary>
    private async Task SettlementsAsync(City city)
    {
        var desk = staff.Where(s => s.Role == "accountant" && s.City == city).ToArray();
        var number = 0;
        foreach (var week in await desk[0].All("settlements"))
        {
            number++;
            if ((string)week["status"]! == "pending" && week["pendingApproval"] is null && number % 6 != 5)
            {
                var asked = await desk[0].Post($"settlements/{Id(week)}/approval-requests", new { decision = "approve" }, Version(week));
                if (number % 9 == 4) continue; // still waits for the second person
                await desk[1].Post($"approvals/{Id(asked)}/decision", new { decision = number % 13 == 7 ? "reject" : "approve", commandDigest = (string)asked["commandDigest"]! }, 1);
            }
            else if ((string)week["status"]! == "approved" && engine.Chance(.75) && Minor(week["due"]!) > 0 && (string?)week["dueTo"] == "company")
            {
                var way = engine.Pick(new[] { "transfer", "wallet", "office" });
                await desk[0].Post($"settlements/{Id(week)}/decision", new { decision = "approve", collectionMethod = way, externalReference = $"{way[..2].ToUpperInvariant()}-{engine.Roll(100000, 999999)}" }, Version(week));
            }
        }
    }
}
