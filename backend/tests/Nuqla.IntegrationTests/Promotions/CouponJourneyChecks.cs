using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Nuqla.Api.Http;
using Nuqla.Application.Common;
using Nuqla.Application.Finance;
using Nuqla.Application.Promotions;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Finance;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Promotions;

/// <summary>One coupon through the whole real cash journey: offer, check, three bookings of
/// which two are cancelled, completion, cash, receipt and the captain's weekly settlement.</summary>
internal static class CouponJourneyChecks
{
    public const string Code = "FIRST20";
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();

    public static void Configure(Dictionary<string, string?> settings)
    {
        settings["Promotions:Enabled"] = "true";
        settings["Promotions:MaximumUsesPerRider"] = "1";
        settings["Promotions:InviteUrl"] = "https://api.example.test/invite/";
        settings["CashFinance:SettlementTimeZone"] = "Asia/Aden";
        settings["CashFinance:SettlementWeekStartsOn"] = "Saturday";
        settings["CashFinance:WeeklyGoal:Trips"] = "2";
        settings["CashFinance:WeeklyGoal:RewardMinor"] = "500000";
    }

    public static async Task OfferAsync(IServiceProvider services, HttpClient client, string rider, FareQuote quote,
        DateTimeOffset now, Func<(string Code, Money Discount), Task<HttpResponseMessage>> book)
    {
        string staff;
        Guid city;
        await using (var scope = services.CreateAsyncScope())
        {
            // The offer is written by a staff member of the city of the journey's only service zone.
            var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
            city = Assert.Single((await new Nuqla.Infrastructure.Geography.ZoneRepository(db).ListAsync(null, null, 10, default))
                .Select(z => z.CityId).Distinct());
            var id = Guid.NewGuid();
            await Coverage.PromotionCityData.AssignAsync(db, id, city);
            var account = await db.Set<UserAccount>().SingleAsync(a => a.Id == id);
            account.SetPermissions(["eng-01.listPromotions", "eng-01.createPromotion", "eng-01.updatePromotion"]);
            staff = scope.ServiceProvider.GetRequiredService<Nuqla.Application.Identity.SessionService>().Create(account).AccessToken;
            await db.SaveChangesAsync();
        }
        var input = new PromotionInput(Code, "خصم أول رحلة", now.AddMinutes(-1), now.AddDays(30), true, "percentage", "firstTrip", city, DiscountBasisPoints: 2000);
        using (var rejected = await Send(client, HttpMethod.Post, "/api/v1/promotions", rider, input, Guid.NewGuid().ToString("N")))
            Assert.Equal(HttpStatusCode.Forbidden, rejected.StatusCode);
        var key = Guid.NewGuid().ToString("N");
        var offer = await Read<Promotion>(await Send(client, HttpMethod.Post, "/api/v1/promotions", staff, input, key));
        Assert.Equal(offer, await Read<Promotion>(await Send(client, HttpMethod.Post, "/api/v1/promotions", staff, input, key)));
        Assert.Equal(offer, Assert.Single((await Read<PromotionPage>(await Send(client, HttpMethod.Get, "/api/v1/promotions", rider))).Items));

        async Task<CouponResult> Check(string code) =>
            await Read<CouponResult>(await Send(client, HttpMethod.Post, "/api/v1/coupons/check", rider, new CouponCheck(code, quote.Id)));
        Assert.Equal((true, 98L), ((await Check(Code)).Eligible, (await Check(Code)).Discount!.MinorUnits));
        Assert.Equal("coupon_not_found", (await Check("WRONG")).ReasonCode);

        // A different discount from the one calculated here is never booked, nor an unknown code.
        foreach (var wrong in new[] { (Code, new Money(97, "YER")), ("WRONG", new Money(98, "YER")) })
        {
            using var refused = await book(wrong);
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Equal("coupon_unavailable", Wire.Decode<Problem>(await refused.Content.ReadAsStringAsync()).Code);
        }
        using (var half = await book((Code, new Money(0, "YER")))) Assert.Equal(HttpStatusCode.BadRequest, half.StatusCode);
        await using (var scope = services.CreateAsyncScope())
            Assert.Empty(await scope.ServiceProvider.GetRequiredService<NuqlaDbContext>().Set<QuotedCoupon>().ToListAsync());
    }

    public static async Task SettleAsync(Func<NuqlaDbContext> context, IServiceProvider services, HttpClient client, TimeProvider clock,
        string rider, string captain, Guid trip, Guid captainId, long fare, long commission)
    {
        await using var check = context();
        // Both cancelled bookings gave the coupon back; only the completed trip used it.
        var used = Assert.Single(await check.Set<CouponRedemption>().AsNoTracking().ToListAsync());
        Assert.Equal((trip, 98L, true), (used.BookingId, used.DiscountMinor, used.ClaimsFirstTrip));
        var again = await Read<CouponResult>(await Send(client, HttpMethod.Post, "/api/v1/coupons/check", rider, new CouponCheck(Code)));
        Assert.False(again.Eligible);

        // The weekly goal counts the confirmed trip.
        var goal = Assert.Single((await Read<IncentivePage>(await Send(client, HttpMethod.Get, "/api/v1/incentives", captain))).Items);
        Assert.Equal((1, 2, 500000L), (goal.Progress, goal.Target, goal.Reward.MinorUnits));

        // The invitation is created once and its page opens without signing in.
        var invitations = await Task.WhenAll(Invitation(), Invitation());
        Assert.Equal(invitations[0], invitations[1]);
        Assert.Equal("https://api.example.test/invite/" + invitations[0].Code, invitations[0].ShareUrl);
        using (var page = await client.GetAsync(new Uri(invitations[0].ShareUrl).AbsolutePath))
        {
            page.EnsureSuccessStatusCode();
            Assert.Contains("نقلة", await page.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        async Task<Referral> Invitation() => await Read<Referral>(await Send(client, HttpMethod.Get, "/api/v1/referral", rider));

        // The captain collected less than the fare. The week is settled so that the captain keeps
        // the same share, and the reward of a reached goal is added.
        var configured = services.GetRequiredService<CashWeeklyGoal>();
        var (from, to) = configured.Period(clock.GetUtcNow());
        var later = new Later(to.AddHours(1));
        var policy = services.GetRequiredService<CashSettlementPolicy>();
        Assert.Equal(0, configured.Earned(from, to, 1));
        Assert.Equal(0, configured.Earned(from.AddDays(1), to, 2));
        var settled = await new CashSettlementDraftService(check, later, policy, goal: configured with { Trips = 1 }).PrepareAsync(captainId, from, to, default);
        Assert.Equal((fare, commission, 98L, 500000L), (settled.Gross.MinorUnits, settled.Commission.MinorUnits, settled.Discount!.MinorUnits, settled.Bonus!.MinorUnits));
        Assert.Equal(fare - 98, settled.CashCollected.MinorUnits);
        Assert.Equal(("captain", 500000 + 98 - commission), (settled.DueTo, settled.Due!.MinorUnits));
        // Cash kept plus the amount received equals the normal share plus the reward.
        Assert.Equal(fare - commission + 500000, settled.CashCollected.MinorUnits + settled.Due.MinorUnits);

        // The database accepts only the exact signed amount as the payment of this settlement.
        var draft = await check.Set<CashSettlementDraft>().AsNoTracking().SingleAsync();
        var asker = new UserAccount(Guid.NewGuid(), "admin:asker", "control", clock.GetUtcNow());
        var reviewer = new UserAccount(Guid.NewGuid(), "admin:reviewer", "control", clock.GetUtcNow());
        var at = later.GetUtcNow();
        var proposal = new CashSettlementApproval(draft, asker.Id, new string('a', 64), new string('b', 64), at, TimeSpan.FromHours(1));
        check.AddRange(asker, reviewer); await check.SaveChangesAsync();
        check.Add(proposal); await check.SaveChangesAsync();
        check.Add(new CashSettlementApprovalDecision(proposal, reviewer.Id, true, new string('c', 64), new string('b', 64), at)); await check.SaveChangesAsync();
        var wrong = await Assert.ThrowsAsync<PostgresException>(() => check.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO finance.cash_remittances ("SettlementId","CaptainId","RecordedBy","AmountMinor","Method","Reference","RecordedAt")
            VALUES ({draft.Id},{captainId},{reviewer.Id},{commission},'transfer','TRX-1',{at})
            """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, wrong.SqlState);
        check.Add(new CashRemittance(draft, reviewer.Id, "transfer", "TRX-1", at)); await check.SaveChangesAsync();
        Assert.Equal(commission - 98 - 500000, (await check.Set<CashRemittance>().AsNoTracking().SingleAsync()).AmountMinor);

        // Promised discounts cannot be lost by going back to an older version.
        Assert.Equal(98, (await check.Set<TripLifecycle>().AsNoTracking().SingleAsync(t => t.Id == trip)).AppliedDiscountMinor);
    }

    private sealed class Later(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, string bearer, object? body = null, string? key = null)
    {
        using var message = new HttpRequestMessage(method, path);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (body is not null) message.Content = JsonContent.Create(body);
        if (key is not null) message.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(message);
    }
    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        using (response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, text);
            return Wire.Decode<T>(text);
        }
    }
}
