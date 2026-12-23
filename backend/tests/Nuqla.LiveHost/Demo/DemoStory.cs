using System.Text.Json.Nodes;

namespace Demo;

internal sealed class DemoRider(DemoEngine engine, string phone, string name, City city) : DemoMember(engine, "rider", phone, name)
{
    public readonly City City = city;
    public string State = "نشط";
    public bool Wallet;
    public double Generous = engine.Dice.NextDouble();
}

internal sealed class DemoCaptain(DemoEngine engine, string phone, string name, City city, int category) : DemoMember(engine, "captain", phone, name)
{
    public readonly City City = city;
    public readonly int Category = category;
    /// <summary>How well this captain serves, 0 to 1. Ratings and refusals follow it.</summary>
    public readonly double Care = Math.Sqrt(engine.Dice.NextDouble());
    public string State = "معتمد";
    public bool Approved, OnDuty;
    public int Small;
    private Guid trip;
    public void Take(Guid id) { trip = id; Busy = true; }
    /// <summary>Free again, unless another trip has begun since.</summary>
    public void Leave(Guid id) { if (trip == id) Busy = false; }
    public long Sequence;
    public (double Lat, double Lng) At;
    public Guid? Payout;

    public async Task MoveAsync((double Lat, double Lng) to, double speed = 0)
    {
        At = to; Sequence = Math.Max(Sequence + 1, Engine.Now.ToUnixTimeMilliseconds());
        await Post("captains/me/location", new
        {
            point = new { latitude = Math.Round(to.Lat, 6), longitude = Math.Round(to.Lng, 6) }, recordedAt = Engine.Now,
            accuracyMeters = 8.0, headingDegrees = 90.0, speedMetersPerSecond = Math.Round(speed, 1), sequence = Sequence,
        });
    }
    /// <summary>The papers of the person, as the joining screens send them.</summary>
    public async Task IdentityAsync(int n, DateTimeOffset identityUntil, DateTimeOffset licenseUntil) => await Post("captains/me/identity", new
    {
        nationalNumber = $"010{n:00000000}", identityUploadId = await UploadAsync("captains/me/documents/upload", "identity", n * 10),
        drivingLicenseUploadId = await UploadAsync("captains/me/documents/upload", "identity", n * 10 + 1), identityExpiresAt = identityUntil, drivingLicenseExpiresAt = licenseUntil,
    });

    /// <summary>The car and its two papers.</summary>
    public async Task VehicleAsync(int n, Func<DateTimeOffset> until)
    {
        var car = DemoWorld.Cars.Where(c => c.Category == Category).ElementAt(n % (Category == 0 ? 4 : 3));
        await Put("captains/me/vehicle", new
        {
            categoryId = DemoWorld.Categories[Category].Id, make = car.Make, model = car.Model, plate = $"{1 + n % 9}-{10000 + n * 73 % 89999}", color = DemoWorld.Colors[n % 6],
            seats = DemoWorld.Categories[Category].Seats, manufactureYear = 2012 + n % 13,
        }, 1);
        foreach (var kind in new[] { "vehicle_registration", "vehicle_insurance" })
            await Post("captains/me/documents", new { kind, uploadId = await UploadAsync("captains/me/documents/upload", "vehicleDocument", n * 10 + kind.Length), expiresAt = until() });
    }

    public async Task AvailableAsync(object state) => await Put("captains/me/availability", state, (long)(await Get("captains/me"))["version"]!);
}

/// <summary>The month: who joins, who drives, who rides, what goes wrong and what the staff do about it.</summary>
internal sealed partial class DemoStory(DemoEngine engine, DemoSize size, (string Name, string Email, string Password, string Totp)[] owners)
{
    private static readonly Guid Cash = Guid.Parse("8434293b-ae71-4edc-b9fa-1b9348ae078e");
    private readonly List<DemoStaff> staff = [];
    private readonly List<DemoCaptain> captains = [];
    private readonly List<DemoRider> riders = [];
    private DemoStaff owner = null!, partner = null!;

    private static object Yer(long rials) => new { minorUnits = rials * 100, currency = "YER" };
    private static long Minor(JsonNode money) => (long)money["minorUnits"]!;
    private static long Version(JsonNode of) => (long)of["version"]!;
    private static Guid Id(JsonNode of) => (Guid)of["id"]!;
    /// <summary>A moment of a day in Yemen, which is three hours ahead.</summary>
    private DateTimeOffset At(int day, double hour) => new DateTimeOffset(started.UtcDateTime.Date, TimeSpan.Zero).AddDays(day).AddHours(hour - 3);
    private readonly DateTimeOffset started = engine.Now;
    /// <summary>Work of the last day also happens when the demo is made at night: some hours before its end at the latest.</summary>
    private DateTimeOffset Today(int day, double hour, double before) =>
        day == size.Days && engine.End.AddHours(-before) is var late && At(day, hour) > late ? late : At(day, hour);
    private DemoStaff Desk(string role, City? city) => engine.Pick(staff.Where(s => s.Role == role && (city is null || s.City == city)).ToArray());

    public DemoPeople People() => new(
        [.. staff.Select(s => new DemoStaffLogin(s.Name, s.Role, s.City?.Name ?? "كل المدن", s.Email, s.Password, s.Totp))],
        [.. captains.Select(c => new DemoLogin(c.Name, c.Phone, c.City.Name, c.State))],
        [.. riders.Select(r => new DemoLogin(r.Name, r.Phone, r.City.Name, r.State))]);

    public async Task BuildAsync(Action<DateTimeOffset> daily)
    {
        engine.Start(engine.Now, "staff", StaffAsync);
        for (var i = 0; i < size.Captains; i++)
        {
            var n = i; var city = Spread(i, size.Captains);
            var captain = new DemoCaptain(engine, $"+9677020{i:00000}", DemoWorld.Man(i), city, i % 10 < 6 ? 0 : i % 10 < 8 ? 1 : 2);
            captains.Add(captain);
            // Most are there from the first day; the others join during the month, and the last ones still wait.
            var late = i % 6 == 5;
            engine.Start(late ? At(engine.Roll(2, Math.Max(3, size.Days)), engine.Roll(8, 18)) : At(0, 6.3 + i * .01), "captain joins", () => JoinAsync(captain, n, late));
        }
        for (var i = 0; i < size.Riders; i++)
        {
            var rider = new DemoRider(engine, $"+9677010{i:00000}", DemoWorld.Person(i), Spread(i * 7 % size.Riders, size.Riders)) { Wallet = i % 3 == 0 };
            riders.Add(rider); var n = i;
            engine.Start(i < size.Riders * .6 ? At(0, 6.5 + i * .004) : At(engine.Roll(1, size.Days + 1), engine.Roll(7, 22) + .3), "rider joins", () => ArriveAsync(rider, n));
        }
        // The road, hour by hour: quiet nights, two rushes, a longer evening before the weekend.
        double[] hours = [.4, .2, .1, .1, .2, .6, 1.6, 3, 3.4, 2.6, 2.2, 2.4, 3, 3.2, 2.6, 2.6, 3, 3.6, 3.8, 3.4, 2.8, 2.2, 1.4, .8];
        for (var day = 0; day <= size.Days; day++)
        {
            var weekday = At(day, 12).DayOfWeek;
            var trips = size.TripsPerDay * (.7 + .5 * day / size.Days) * (weekday is DayOfWeek.Thursday ? 1.3 : weekday is DayOfWeek.Friday ? .75 : 1);
            for (var t = 0; t < trips; t++)
            {
                var at = At(day, Hour() + engine.Dice.NextDouble());
                if (at > At(0, 10) && at < engine.End.AddMinutes(-2)) engine.Start(at, "ride", RideAsync);
            }
            var today = day;
            engine.Start(Today(day, 10, 4), "desk", () => MorningAsync(today));
            engine.Start(Today(day, 17, 2), "desk", () => EveningAsync(today));
            if (day % 8 == 1 || day == size.Days && size.Days > 1) engine.Start(At(day, 4.2), "same two people", () => PairAsync(today));
        }
        for (var minute = 5; started.AddMinutes(minute) < engine.End; minute += 10) engine.Start(started.AddMinutes(minute), "workers", () => engine.RingAsync());
        engine.Start(engine.End.AddMinutes(-25), "now", NowAsync);
        await engine.PlayAsync(daily);
        // The workers see the last minute too.
        await engine.RingAsync(1500);

        int Hour()
        {
            var at = engine.Dice.NextDouble() * hours.Sum();
            for (var h = 0; h < 24; h++) if ((at -= hours[h]) < 0) return h;
            return 12;
        }
        City Spread(int i, int of)
        {
            var part = (i * 37 % of + .5) / of;
            foreach (var city in DemoWorld.Cities) if ((part -= city.Share) < 0) return city;
            return DemoWorld.Cities[0];
        }
    }

    private async Task StaffAsync()
    {
        foreach (var o in owners) staff.Add(new DemoStaff(engine, o.Name, o.Email, o.Password, o.Totp, null, "owner"));
        (owner, partner) = (staff[0], staff[1]);
        var roles = (await owner.Get("staff/roles"))["items"]!.AsArray().Select(r => r!).ToArray();
        // The supervisor of this demo also reviews captains and is the second person for sensitive changes.
        var held = roles[1]["permissions"]!.AsArray().Select(p => (string)p!);
        var wider = owner.Permissions.Where(p => p is not ("id-02.updateStaffRole" or "id-02.createStaff" or "id-02.updateStaff" or "adm-02.updateSecurityPolicy")).Union(held).ToArray();
        await owner.Put($"staff/roles/{Id(roles[1])}", new { name = "مشرف العمليات", permissions = wider }, Version(roles[1]));
        var number = 0;
        foreach (var city in DemoWorld.Cities)
            foreach (var (role, position, count) in new[] { ("supervisor", 1, 2), ("accountant", 2, 2), ("support", 3, city.Share > .5 ? 3 : 1) })
                for (var i = 0; i < count; i++)
                {
                    var name = DemoWorld.Person(700 + number * 11); var email = $"{role}{++number}@nuqla.demo"; var password = DemoHost.Secret();
                    var made = await owner.Post("staff", new { name, email, roleId = Id(roles[position]), cityId = city.Id, active = true });
                    var opened = await engine.SendAsync("", HttpMethod.Post, "auth/admin/activate", new { email, activationCode = (string)made["activationCode"]!, password });
                    var member = new DemoStaff(engine, name, email, password, (string)opened["totpSecret"]!, city, role);
                    await member.Get("trips?limit=1");
                    staff.Add(member);
                }
        // One invited and never came, one who left.
        await owner.Post("staff", new { name = "موظف لم يفعّل حسابه", email = "invited@nuqla.demo", roleId = Id(roles[3]), cityId = DemoWorld.Cities[1].Id, active = true });
        var left = await owner.Post("staff", new { name = "موظف سابق", email = "former@nuqla.demo", roleId = Id(roles[3]), cityId = DemoWorld.Cities[0].Id, active = true });
        await owner.Put($"staff/{Id(left)}", new { name = "موظف سابق", email = "former@nuqla.demo", roleId = Id(roles[3]), cityId = DemoWorld.Cities[0].Id, active = false }, Version(left));
        await owner.RefusedAsync(HttpMethod.Post, "staff", new { name = "مكرر", email = "former@nuqla.demo", roleId = Id(roles[3]), cityId = DemoWorld.Cities[0].Id, active = true });
        await PromotionsAsync();
    }

    private DateTimeOffset Papers(int from, int below) => new(engine.End.UtcDateTime.Date.AddDays(engine.Roll(from, below)), TimeSpan.Zero);

    private async Task JoinAsync(DemoCaptain captain, int n, bool late)
    {
        await captain.Get("captains/me").ContinueWith(_ => { }); // the app asks first; a new captain is not there yet
        await captain.Post("captains/me/registration", new { fullName = captain.Name, cityId = captain.City.Id });
        // A few stop half way, at each step of joining.
        if (late && n % 30 == 5) { captain.State = "سجّل ولم يرفع وثائقه"; return; }
        await engine.After(120);
        var soon = n % 15 == 2 ? Papers(3, 12) : Papers(90, 900);
        await captain.IdentityAsync(n, Papers(200, 2000), soon);
        if (late && n % 30 == 11) { captain.State = "ينقصه تسجيل المركبة"; return; }
        await captain.VehicleAsync(n, () => Papers(60, 700));
        captain.State = "ينتظر المراجعة";
        if (late && n % 30 == 17) return;
        // The review: some cars and captains are refused, some papers come back once.
        while (staff.Count < 9) await engine.After(60);
        await engine.After(late ? engine.Roll(3600, 40000) : engine.Roll(60, 1200));
        var desk = Desk("supervisor", captain.City);
        var again = n % 9 == 4;
        foreach (var paper in await desk.All($"captains/{captain.Id}/documents"))
        {
            if ((string)paper["status"]! != "pending") continue;
            if (paper["file"]?["id"] is { } file) await desk.Get($"attachments/{(Guid)file}/access");
            var refuse = again && (string)paper["kind"]! == "vehicle_insurance";
            if (late && n % 30 == 23 && (string)paper["kind"]! == "driving_license")
            {
                await desk.Post($"documents/{Id(paper)}/decision", new { decision = "reject", reasonCode = "data_mismatch", reuploadInstructions = "الاسم لا يطابق الهوية" }, Version(paper));
                captain.State = "مرفوض"; return;
            }
            await desk.Post($"documents/{Id(paper)}/decision", refuse
                ? new { decision = "reject", reasonCode = "unclear_photo", reuploadInstructions = "الصورة غير واضحة. صوّر الوثيقة كاملة في ضوء جيد" } : new { decision = "approve" }, Version(paper));
        }
        if (again)
        {
            captain.State = "طُلب منه إعادة وثيقة";
            if (n % 18 == 4) return;
            await engine.After(engine.Roll(1800, 9000));
            await captain.Post("captains/me/documents", new { kind = "vehicle_insurance", uploadId = await captain.UploadAsync("captains/me/documents/upload", "vehicleDocument", n * 10 + 7), expiresAt = Papers(60, 700) });
            foreach (var paper in (await desk.All($"captains/{captain.Id}/documents")).Where(p => (string)p["status"]! == "pending"))
            {
                if (paper["file"]?["id"] is { } file) await desk.Get($"attachments/{(Guid)file}/access");
                await desk.Post($"documents/{Id(paper)}/decision", new { decision = "approve" }, Version(paper));
            }
        }
        var vehicle = (await desk.Get($"captains/{captain.Id}"))["captain"]!["vehicle"]!;
        if (late && n % 30 == 29)
        {
            await desk.Post($"vehicles/{Id(vehicle)}/decision", new { decision = "reject", reasonCode = "data_mismatch" }, Version(vehicle));
            captain.State = "رُفضت مركبته"; return;
        }
        await desk.Post($"vehicles/{Id(vehicle)}/decision", new { decision = "approve" }, Version(vehicle));
        var file2 = (await desk.Get($"captains/{captain.Id}"))["captain"]!;
        await desk.Post($"captains/{captain.Id}/decision", new { decision = "approve" }, Version(file2));
        captain.Approved = true; captain.State = "معتمد"; captain.At = Near(engine.Pick(captain.City.Places));
        var day = (int)(engine.Now - At(0, 0)).TotalDays;
        for (var d = day; d <= size.Days; d++)
        {
            if ((d + n) % 7 == 6 && d != size.Days) continue; // a day of rest
            var from = d == size.Days ? 6 + n % 10 * .5 : n % 4 == 3 ? 14 + n % 3 : 6.5 + n % 5;
            var at = Today(d, from, 3 - n % 10 * .1);
            if (d == day && at < engine.Now) at = engine.Now.AddMinutes(1);
            var until = at.AddHours(d == size.Days ? 20 : engine.Roll(6, 11));
            var final = d == size.Days;
            engine.Start(at, "shift", async () =>
            {
                while (final && captain.OnDuty) await engine.After(120); // yesterday's evening has not ended
                await ShiftAsync(captain, n, until);
            });
        }

    }

    private (double, double) Near(Place place, double metres = 900)
    {
        var turn = engine.Dice.NextDouble() * Math.Tau; var far = engine.Dice.NextDouble() * metres / 111_000;
        return (place.Lat + Math.Sin(turn) * far, place.Lng + Math.Cos(turn) * far);
    }

    private async Task ShiftAsync(DemoCaptain captain, int n, DateTimeOffset until)
    {
        if (!captain.Approved || captain.OnDuty || captain.Closed) return;
        captain.At = Near(engine.Pick(captain.City.Places));
        await captain.AvailableAsync(new { state = "online" });
        captain.OnDuty = true;
        try
        {
            await captain.MoveAsync(captain.At);
            var rest = engine.Now.AddHours(3 + n % 3);
            while (engine.Now < until && captain.Approved)
            {
                await engine.After(engine.Roll(700, 860));
                if (captain.Busy || !captain.Approved) continue;
                if (engine.Now > rest && n % 2 == 0)
                {
                    rest = engine.End.AddDays(1);
                    var back = engine.Now.AddMinutes(engine.Roll(15, 40));
                    await captain.AvailableAsync(new { state = "break", breakUntil = back, resumeMode = n % 4 == 0 ? "automatic" : "manual" });
                    await engine.Until(back.AddSeconds(5)); await engine.RingAsync();
                    if (!captain.Approved) break; // stopped by the staff meanwhile
                    if ((string)(await captain.Get("captains/me"))["availability"]! != "online") await captain.AvailableAsync(new { state = "online" });
                }
                if (captain.Busy) continue;
                await captain.MoveAsync(Near(engine.Pick(captain.City.Places)));
                if (n % 11 == 3 && until - engine.Now < TimeSpan.FromMinutes(60) && until - engine.Now > TimeSpan.FromMinutes(42))
                {
                    var home = captain.City.Places[n % captain.City.Places.Length];
                    await captain.Put("captains/me/homeward-mode", new { destination = new { latitude = home.Lat, longitude = home.Lng }, until = engine.Now.AddMinutes(40), enabled = true }, (long)(await captain.Get("captains/me"))["version"]!);
                }
            }
            while (captain.Busy) await engine.After(60);
            if (captain.Approved) await captain.AvailableAsync(new { state = "offline" });
        }
        finally { captain.OnDuty = false; }
        if (engine.Chance(.45) && captain.Approved) await SpendAsync(captain);
    }

    private async Task SpendAsync(DemoCaptain captain)
    {
        var (kind, low, high, note) = engine.Pick(new[] { ("fuel", 3000, 12000, "تعبئة بترول"), ("fuel", 3000, 9000, "تعبئة بترول"), ("cleaning", 500, 1500, "غسيل السيارة"), ("maintenance", 4000, 30000, "تغيير زيت وفلتر"), ("fine", 2000, 5000, "مخالفة وقوف"), ("other", 500, 2000, "شحن رصيد") });
        var made = await captain.Post("expenses", new { amount = Yer(engine.Roll(low / 100, high / 100) * 100), category = kind, incurredAt = engine.Now.AddMinutes(-engine.Roll(5, 300)), notes = note });
        if (engine.Chance(.04)) await captain.SendAsync(HttpMethod.Delete, $"expenses/{Id(made)}");
    }

    private async Task ArriveAsync(DemoRider rider, int n)
    {
        var me = await rider.Get("me");
        // Some never give a name: they signed in, looked and left.
        if (n % 23 == 9) { rider.State = "لم يكمل ملفه"; rider.Closed = true; return; }
        await rider.Put("me", n % 4 == 0 ? new { fullName = rider.Name, email = (string?)$"rider{n}@example.test", emergencyPhone = (string?)$"+9677030{n:00000}" } : new { fullName = rider.Name, email = (string?)null, emergencyPhone = (string?)null }, Version(me));
        if (n % 5 == 0) await rider.Put("me/preferences", new { language = n % 20 == 0 ? "en" : "ar", pushEnabled = n % 10 != 0, marketingEnabled = n % 3 == 0, autoTipBasisPoints = n % 15 == 0 ? 1000 : 0 });
        if (n % 3 == 0)
            foreach (var (label, kind, place) in new[] { ("المنزل", "home", rider.City.Places[n % rider.City.Places.Length]), ("العمل", "work", rider.City.Places[(n + 4) % rider.City.Places.Length]), ("بيت الأهل", "other", rider.City.Places[(n + 2) % rider.City.Places.Length]) }.Take(1 + n % 3))
                await rider.Post("me/places", new { label, kind, address = await FindAsync(rider, place) });
        if (n % 12 == 7 && riders.Where(r => r.Id != default && r != rider && !r.Closed).ToArray() is { Length: > 0 } friends)
        {
            var friend = engine.Pick(friends);
            await rider.Post("referral/redemptions", new { code = (string)(await friend.Get("referral"))["code"]! });
        }
        if (rider.Wallet) { await engine.After(engine.Roll(300, 7200)); await TopUpAsync(rider, engine.Roll(4, 40) * 500); }
    }
}
