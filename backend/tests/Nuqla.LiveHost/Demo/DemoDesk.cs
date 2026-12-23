using System.Text.Json.Nodes;

namespace Demo;

internal sealed partial class DemoStory
{
    private async Task PromotionsAsync()
    {
        // Every offer belongs to one city; most run in the capital, one in Aden.
        async Task Offer(string code, string title, int? percent, long? amount, int from, int until, string who = "all", bool enabled = true, long? most = null, int city = 0) =>
            await owner.Post("promotions", new JsonObject
            {
                ["code"] = code, ["cityId"] = DemoWorld.Cities[city].Id, ["title"] = title, ["discountKind"] = percent is null ? "fixed" : "percentage", ["eligibility"] = who, ["enabled"] = enabled,
                ["discountBasisPoints"] = percent * 100, ["discountAmount"] = amount is { } a ? System.Text.Json.JsonSerializer.SerializeToNode(Yer(a)) : null,
                ["maximumDiscount"] = most is { } m ? System.Text.Json.JsonSerializer.SerializeToNode(Yer(m)) : null,
                ["validFrom"] = started.AddDays(from), ["validTo"] = started.AddDays(until),
            }.Where(p => p.Value is not null).Aggregate(new JsonObject(), (all, p) => { all[p.Key] = p.Value!.DeepClone(); return all; }));
        await Offer("NUQLA20", "خصم 20% على رحلتك", 20, null, 0, size.Days + 30, most: 500);
        await Offer("AHLAN", "أهلًا بك: 300 ريال على أول رحلة", null, 300, 0, size.Days + 60, "firstTrip");
        await Offer("WEEKEND10", "خصم نهاية الأسبوع", 10, null, 0, size.Days + 10, most: 400, city: 1);
        await Offer("OPENING", "عرض الافتتاح", 30, null, 0, Math.Max(1, size.Days / 3), most: 800);
        await Offer("RAMADAN", "عرض رمضان القادم", 15, null, size.Days + 40, size.Days + 70);
        await Offer("STOPPED", "عرض أوقفته الإدارة", 25, null, 0, size.Days + 30, enabled: false);
    }

    private async Task MorningAsync(int day)
    {
        while (staff.Count < 9) await engine.After(60);
        var last = day >= size.Days;
        foreach (var city in DemoWorld.Cities) { await TicketsAsync(city, day, last); await SafetyAsync(city, last); await AccountsAsync(city, last); }
        await RisksAsync(last);
        await ChangesAsync(day);
        await PeopleAsync(day);
    }

    private async Task EveningAsync(int day)
    {
        await WalletsAsync(day);
        for (var n = 0; n < captains.Count; n++)
        {
            if (!captains[n].Approved) continue;
            if (n % 10 == 0) await SaverAsync(captains[n]);
            else if (engine.Chance(.18)) await WithdrawAsync(captains[n], engine.Chance(.15) ? 1013 : null);
        }
        if (day % 2 == 0) foreach (var city in DemoWorld.Cities) await SettlementsAsync(city);
        if (day % 4 == 1) await NoticeAsync(day);
        await ReportsAsync(day);
    }

    internal static readonly (string Subject, string Category, string Words, string Answer)[] RiderAsks =
    [
        ("نسيت حقيبتي في السيارة", "trip", "نسيت حقيبة سوداء في المقعد الخلفي", "تواصلنا مع الكابتن والحقيبة معه، وسيتصل بك لتسليمها"),
        ("خُصم المبلغ مرتين", "payment", "دفعت من المحفظة ثم طلب الكابتن نقدًا", "راجعنا العملية وسنعيد المبلغ إلى محفظتك"),
        ("الكابتن لم يصل", "trip", "انتظرت ربع ساعة ثم أُلغيت الرحلة", "نعتذر منك. تابعنا الأمر مع الكابتن"),
        ("كيف أغيّر رقم هاتفي؟", "account", "اشتريت شريحة جديدة وأريد نقل حسابي", "من الملف الشخصي اختر تغيير رقم الهاتف"),
        ("القسيمة لا تعمل", "payment", "الكود يقول غير صالح", "القسيمة لأول رحلة فقط، وقد استُخدمت من قبل"),
        ("سلوك غير مناسب", "safety", "الكابتن كان يتحدث في الهاتف طوال الطريق", "سُجلت الشكوى وراجعها فريق السلامة"),
    ];
    private static readonly (string Subject, string Category, string Words, string Answer)[] CaptainAsks =
    [
        ("التسوية غير صحيحة", "payment", "العمولة أعلى من حسابي لهذا الأسبوع", "أرسلنا لك تفصيل الرحلات، والمبلغ مطابق"),
        ("تأخر السحب", "payment", "طلبت السحب أمس ولم يصل", "تم التحويل اليوم"),
        ("أريد تغيير السيارة", "account", "اشتريت سيارة جديدة", "حدّث بيانات المركبة وارفع وثائقها للمراجعة"),
        ("الراكب لم يدفع كاملًا", "trip", "بقي من الأجرة 200 ريال", "سجلنا الملاحظة على حساب الراكب"),
    ];

    private async Task TicketsAsync(City city, int day, bool last)
    {
        for (var i = 0; i < (city.Share > .5 ? 3 : 1); i++)
        {
            var fromCaptain = engine.Chance(.35);
            DemoMember? who = fromCaptain ? captains.Where(c => c.City == city && c.Approved).OrderBy(_ => engine.Roll(0, 9999)).FirstOrDefault() : riders.Where(r => r.City == city && r.Id != default && !r.Closed).OrderBy(_ => engine.Roll(0, 9999)).FirstOrDefault();
            if (who is null) continue;
            var ask = engine.Pick(fromCaptain ? CaptainAsks : RiderAsks);
            var trip = ask.Category == "trip" ? (await who.Get("trips?limit=5"))["items"]!.AsArray().FirstOrDefault() : null;
            var body = new JsonObject { ["subject"] = ask.Subject, ["category"] = ask.Category, ["message"] = ask.Words };
            if (trip is not null) body["tripId"] = Id(trip);
            if (engine.Chance(.2)) body["attachmentIds"] = new JsonArray(await who.UploadAsync("attachments/uploads", "ticket", 900_000 + day * 100 + i + city.Places.Length * 10_000));
            var ticket = await who.Post("tickets", body);
            if (last && i > 0) continue; // waits for an answer
            await engine.After(engine.Roll(300, 3600));
            var desk = Desk("support", city);
            var path = $"tickets/{Id(ticket)}";
            ticket = await desk.Put(path, new { status = "inProgress", assignedStaffId = desk.Id, message = ask.Answer }, Version(await desk.Get(path)));
            if (engine.Chance(.5)) await who.Post($"{path}/messages", new { body = engine.Pick(new[] { "شكرًا لكم", "هل يمكن الإسراع؟", "لم يصلني شيء حتى الآن" }) });
            if (engine.Chance(last ? .2 : .85)) await desk.Put(path, new { status = "closed", assignedStaffId = desk.Id, message = "أُغلقت التذكرة. نسعد بخدمتك" }, Version(await desk.Get(path)));
        }
    }

    private async Task SafetyAsync(City city, bool last)
    {
        var desk = Desk("support", city);
        foreach (var row in (await desk.All("incidents")).Where(i => (string)i["status"]! != "resolved"))
        {
            if (last && engine.Chance(.7)) continue;
            var path = $"incidents/{Id(row)}"; var one = row;
            if (one["assignedStaffId"] is null) one = await desk.Post($"{path}/assignment", new { staffId = desk.Id }, Version(one));
            if (engine.Chance(.15) && (Guid?)one["assignedStaffId"] == desk.Id)
                await desk.Post($"{path}/decision", new { decision = "escalate", assignedStaffId = Desk("supervisor", city).Id, reasonCode = "escalated", notes = "يحتاج قرار المشرف" }, Version(one));
            else if (engine.Chance(.25)) await desk.Post($"{path}/decision", new { decision = "investigate", reasonCode = "under_review" }, Version(one));
            else await desk.Post($"{path}/decision", new { decision = "resolve", reasonCode = "handled", notes = "تواصلنا مع الطرفين والجميع بخير" }, Version(one));
        }
    }

    private async Task RisksAsync(bool last)
    {
        foreach (var city in DemoWorld.Cities)
        {
            var desk = Desk("supervisor", city);
            foreach (var row in (await desk.All("fraud-reviews")).Where(r => (string)r["status"]! == "pending"))
            {
                if (last || engine.Chance(.25)) continue;
                await desk.Post($"fraud-reviews/{Id(row)}/decision", engine.Chance(.3) ? new { decision = "reject", reasonCode = engine.Pick(new[] { "confirmed_fraud", "account_misuse", "agreed_trips" }) } : new { decision = "approve" }, Version(row));
            }
        }
    }

    /// <summary>Changes of rules, each on its own day: one person asks and another one agrees.</summary>
    private async Task ChangesAsync(int day)
    {
        var desk = Desk("supervisor", DemoWorld.Cities[0]); var second = staff.First(s => s.Role == "supervisor" && s.City == desk.City && s != desk);
        async Task Setting(string key, string value, bool alone)
        {
            async Task<long> Now() => Version((await owner.All("settings")).Single(s => (string)s["key"]! == key));
            await owner.Put($"settings/{key}", new { value }, await Now());
            if (!alone) await partner.Put($"settings/{key}", new { value, approve = true }, await Now());
        }
        async Task Decide(string path, object input, long version, DemoStaff approver)
        {
            await desk.Post($"{path}/approval-requests", input, version);
            // The second person sends the very same change, as the app does.
            for (var tries = 0; ; tries++)
                try { await approver.Put(path, input, version); return; }
                catch (DemoFault e) when (e.Status == 409 && tries < 10) { Note("approve a change", e); await engine.After(30); } // a trip is looking for such a car now
        }
        switch (day)
        {
            case 1: await Setting("invitation.reward", "50000", false); break;
            case 2: await Setting("trip.no_show_seconds", "360", true); await Setting("trip.arrival_meters", "120", true); break;
            case 3: await Setting("captain.weekly_goal", "8:200000", false); break;
            case 4:
                var rule = (await owner.Get("dispatch-rules"))["items"]!.AsArray()[0]!;
                await owner.Put($"dispatch-rules/{Id(rule)}", new { radiusMeters = 6000, offerTimeoutSeconds = 20, maxAttempts = 5, etaWeightBasisPoints = 4500, distanceWeightBasisPoints = 2000, ratingWeightBasisPoints = 2000, fairnessWeightBasisPoints = 1500 }, Version(rule));
                break;
            case 6 or 14:
                var price = (await desk.All("pricing-rules")).First(p => (Guid)p["zoneId"]! == DemoWorld.Cities[0].ZoneId && (Guid)p["categoryId"]! == DemoWorld.Categories[day == 6 ? 0 : 2].Id);
                await Decide($"pricing-rules/{Id(price)}", new
                {
                    baseFare = price["baseFare"], perKm = Yer(day == 6 ? 190 : 260), perMinute = price["perMinute"], minimumFare = price["minimumFare"], waitingPerMinute = price["waitingPerMinute"],
                    peakMultiplierBasisPoints = (int)price["peakMultiplierBasisPoints"]!, commissionBasisPoints = (int)price["commissionBasisPoints"]!, effectiveFrom = engine.Now.AddHours(6), enabled = true,
                }, Version(price), second);
                break;
            case 8: await Setting("risk.pair_trips", "3", false); break;
            case 9:
                var kind = (await owner.Get("vehicle-categories"))["items"]!.AsArray().Single(c => Id(c!) == DemoWorld.Categories[2].Id)!;
                await Decide($"vehicle-categories/{Id(kind)}", new { name = "عائلي", seats = 6, enabled = true, vehicleRequirements = "مركبة واسعة بستة مقاعد وموديل 2012 أو أحدث" }, Version(kind), partner); // categories belong to every city
                // New requirements take back the approval of every car of the category until staff look at it again.
                foreach (var captain in captains.Where(c => c.Category == 2 && c.Approved))
                {
                    var reviewer = Desk("supervisor", captain.City);
                    var car = (await reviewer.Get($"captains/{captain.Id}"))["captain"]!["vehicle"]!;
                    await reviewer.Post($"vehicles/{Id(car)}/decision", new { decision = "approve" }, Version(car));
                }
                break;
            case 11:
                await desk.Post("zones/approval-requests", new { input = new { name = "المطار", polygon = new[] { Geo((15.45, 44.20)), Geo((15.48, 44.20)), Geo((15.48, 44.24)), Geo((15.45, 44.24)) }, enabled = false, cityId = DemoWorld.Cities[0].Id, priceMultiplierBasisPoints = 10000 } });
                break;
            case 12:
                var provider = (await owner.Get("payment-providers"))["items"]!.AsArray()[6]!;
                await owner.Put($"payment-providers/{Id(provider)}", new { enabled = false, mode = "sandbox" }, Version(provider));
                break;
            case 13:
                var policy = await owner.Get("security/policy");
                await owner.Put("security/policy", new { staffMfaRequired = true, sessionMinutes = 720, maxLoginAttempts = 5, financialApprovalRequired = true }, Version(policy));
                break;
            case 16: await Setting("captain.levels", "40:430:90:450:160:470", true); break;
        }
        // The newest request waits for the second person, whenever the demo is opened.
        if (day == size.Days) await owner.Put("settings/payment.limits", new { value = "10000:60000000" }, Version((await owner.All("settings")).Single(s => (string)s["key"]! == "payment.limits")));
    }

    private async Task PeopleAsync(int day)
    {
        async Task Account(DemoStaff desk, string path, string action, string reason, DateTimeOffset? until, string notes)
        {
            var one = await desk.Get(path); var now = Version(one["captain"] ?? one["profile"] ?? one);
            await desk.Post($"{path}/account-actions", until is { } t ? new { action, reasonCode = reason, until = t, notes } : new { action, reasonCode = reason, notes }, now);
        }
        // A captain is stopped for a while, another one until a review, a third comes back.
        var captain = captains.Where(c => c.Approved && !c.Busy).OrderBy(c => c.Care).FirstOrDefault();
        if (day is 5 or 12 or 20 && captain is not null)
        {
            var desk = Desk("supervisor", captain.City);
            while (captain.OnDuty && captain.Busy) await engine.After(60);
            captain.Approved = false; captain.State = "موقوف";
            if (captain.OnDuty) await captain.AvailableAsync(new { state = "offline" });
            await Account(desk, $"captains/{captain.Id}", "suspend", engine.Pick(new[] { "safety_complaint", "documents_problem", "misconduct", "fraud_suspicion" }), day == 12 ? engine.Now.AddDays(3) : null, "شكاوى متكررة من الركاب");
            captain.Forget();
            if (day == 5)
            {
                await engine.After(86400 * 2);
                await Account(desk, $"captains/{captain.Id}", "reactivate", "review_completed", null, "اكتملت المراجعة");
                captain.Approved = true; captain.State = "معتمد";
            }
        }
        var rider = riders.Where(r => r.Id != default && !r.Busy && !r.Closed && !r.Wallet).OrderBy(_ => engine.Roll(0, 9999)).FirstOrDefault();
        if (rider is null) return;
        if (day % 9 == 3)
        {
            rider.Closed = true; rider.State = "موقوف";
            await Account(owner, $"riders/{rider.Id}", "suspend", "misconduct", null, "بلاغات متكررة من الكباتن");
        }
        else if (day % 9 == 5)
        {
            var sent = await rider.Post("me/deletion/challenge");
            await rider.Post("me/deletion", new { reasonCode = engine.Pick(new[] { "not_using", "privacy", "service", "other" }), challengeId = (Guid)sent["challengeId"]!, code = engine.Code(rider.Phone) });
            rider.Closed = true; rider.State = "طلب حذف حسابه";
        }
        else if (day % 9 == 7)
        {
            var fresh = $"+9677040{day:00000}";
            var sent = await rider.Post("me/phone-change/challenge", new { newPhone = fresh });
            await rider.Post("me/phone-change/confirm", new { challengeId = (Guid)sent["challengeId"]!, code = engine.Code(fresh) }, Version(await rider.Get("me")));
            rider.Phone = fresh; rider.State = "غيّر رقمه"; rider.Forget();
        }
    }

    private async Task NoticeAsync(int day)
    {
        var desk = Desk("supervisor", DemoWorld.Cities[0]);
        var (title, body, who) = engine.Pick(new[] { ("صيانة مجدولة", "تتوقف الخدمة يوم الجمعة من 3 إلى 4 فجرًا", "all"), ("خصم نهاية الأسبوع", "استخدم الكود WEEKEND10 في رحلتك القادمة", "riders"), ("ساعات الذروة", "الطلب مرتفع بين 4 و8 مساءً", "captains"), ("اجتماع الفريق", "اجتماع العمليات غدًا 9 صباحًا", "staff") });
        var body2 = day % 8 == 5 ? (object)new { title, body, audience = who, cityId = DemoWorld.Cities[0].Id, scheduledAt = engine.Now.AddHours(3) } : new { title, body, audience = who, cityId = DemoWorld.Cities[0].Id };
        var preview = await desk.Post("notifications/preview", body2);
        await desk.Post("notifications", new { previewId = Id(preview) });
        await engine.RingAsync();
        foreach (var rider in riders.Where(r => r.Id != default && !r.Closed && engine.Chance(.1)))
            foreach (var notice in (await rider.Get("notifications?limit=10"))["items"]!.AsArray().Where(n => n!["readAt"] is null)) await rider.Post($"notifications/{Id(notice!)}/read");
    }

    private async Task ReportsAsync(int day)
    {
        await owner.Get("dashboard"); // staff look at it each evening
        if (day % 5 != 0) return;
        var kinds = new[] { "trips", "revenue", "captains", "riders", "payments" }; // the audit log never leaves the system
        await ExportAsync(kinds[day / 5 % 5], Math.Max(1, Math.Min(7, day)), day % 2 == 0 ? "pdf" : "csv");
    }

    /// <summary>The file is made while its owner is still signed in.</summary>
    private async Task ExportAsync(string kind, int days, string format)
    {
        var made = await owner.Post("reports/exports", new { kind, from = engine.Now.AddDays(-days), to = engine.Now, exportFormat = format });
        await engine.WorkersAsync("report", async () => (string)(await owner.Get($"reports/exports/{Id(made)}"))["status"]! is "ready" or "failed", 200);
    }

    /// <summary>The last minutes: one trip in every state, so each live screen has something to show.</summary>
    private async Task NowAsync()
    {
        var day = size.Days;
        foreach (var rider in riders.Where(r => r.Id != default && !r.Closed && !r.Busy).Take(12).ToArray())
        {
            rider.Busy = true;
            engine.Start(engine.Now.AddMinutes(engine.Roll(0, 24)), "on the road now", async () => { try { await RideAsync(rider, .5, true); } finally { rider.Busy = false; } });
        }
        foreach (var captain in captains.Where(c => c.Approved).Take(8)) await WithdrawAsync(captain);
        await ExportAsync("revenue", Math.Min(7, day), "pdf"); await ExportAsync("trips", Math.Min(7, day), "csv");
        var one = riders.First(r => r.Wallet && r.Id != default && !r.Closed);
        await engine.Until(engine.End.AddMinutes(-3));
        await TopUpAsync(one, 3014, false);
        var city = DemoWorld.Cities[0];
        var asking = riders.First(r => r.City == city && r.Id != default && !r.Closed);
        await asking.Post("tickets", new { subject = "أحتاج فاتورة الرحلة", category = "trip", message = "أريد فاتورة باسم الشركة" });
        var told = await asking.Post("incidents", new { category = "accident", description = "صدمتنا دراجة عند الإشارة ولا توجد إصابات" });
        var guard = Desk("support", city); var watched = await guard.Post($"incidents/{Id(told)}/assignment", new { staffId = guard.Id }, Version(told));
        await guard.Post($"incidents/{Id(told)}/decision", new { decision = "investigate", reasonCode = "under_review" }, Version(watched));
        await asking.Post("incidents", new { category = "other", description = "وجدت إعلانًا ينتحل اسم التطبيق" });
    }
}
