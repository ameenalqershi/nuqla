using System.Globalization;
using System.Text.Json;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Administration;

/// <param name="Scale">How many stored units make one shown unit: 60 for seconds shown as minutes.</param>
/// <param name="SecondPerson">It changes what the company pays, or weakens the watch over money.</param>
public sealed record NumberSetting(long Minimum, long Maximum, string Unit, int Scale = 1, bool SecondPerson = false);

/// <summary>The working values the owner changes from the control app: how long, how far, how many.
/// Each is applied to new work at once; a trip keeps the rule version it was recorded with.</summary>
public static class OperatingValues
{
    public const string JoinDays = "invitation.join_days", RewardDays = "invitation.reward_days", UsesPerRider = "promotion.uses_per_rider",
        ArrivalMeters = "trip.arrival_meters", NoShowSeconds = "trip.no_show_seconds", StartCodeSeconds = "trip.start_code_seconds",
        QuoteSeconds = "trip.quote_seconds", Reassignments = "trip.reassignments",
        ShareSeconds = "safety.share_seconds", DeviationMeters = "safety.deviation_meters",
        FailedTopUps = "risk.failed_top_ups", DuplicateMinutes = "risk.duplicate_minutes", QuickMinutes = "risk.quick_transfer_minutes",
        QuickPercent = "risk.quick_transfer_percent", RiskMinimum = "risk.minimum_amount", WithdrawalMultiple = "risk.withdrawal_multiple", PairTrips = "risk.pair_trips",
        PaymentLimits = "payment.limits", Levels = "captain.levels", Cities = "service.cities", AndroidUrl = "app.android_url", AppleUrl = "app.apple_url";

    public static readonly IReadOnlyDictionary<string, NumberSetting> Numbers = new Dictionary<string, NumberSetting>
    {
        [JoinDays] = new(1, 90, "يوم", SecondPerson: true),
        [RewardDays] = new(1, 365, "يوم", SecondPerson: true),
        [UsesPerRider] = new(1, 100, "مرة", SecondPerson: true),
        [ArrivalMeters] = new(50, 500, "متر"),
        [NoShowSeconds] = new(120, 1800, "دقيقة", 60),
        [StartCodeSeconds] = new(60, 900, "دقيقة", 60),
        [QuoteSeconds] = new(60, 900, "دقيقة", 60),
        [Reassignments] = new(1, 5, "مرة"),
        [ShareSeconds] = new(3600, 86_400, "ساعة", 3600),
        [DeviationMeters] = new(200, 20_000, "متر"),
        [FailedTopUps] = new(2, 100, "محاولة", SecondPerson: true),
        [DuplicateMinutes] = new(1, 60, "دقيقة", SecondPerson: true),
        [QuickMinutes] = new(1, 1440, "دقيقة", SecondPerson: true),
        [QuickPercent] = new(10, 100, "%", SecondPerson: true),
        [RiskMinimum] = new(0, 1_000_000_000, "ر.ي", 100, true),
        [WithdrawalMultiple] = new(2, 100, "ضعف", SecondPerson: true),
        [PairTrips] = new(2, 50, "رحلة", SecondPerson: true),
    };

    public static readonly string[] All = [Levels, JoinDays, RewardDays, UsesPerRider, ArrivalMeters, NoShowSeconds, StartCodeSeconds, QuoteSeconds, Reassignments,
        ShareSeconds, DeviationMeters, PaymentLimits, FailedTopUps, DuplicateMinutes, QuickMinutes, QuickPercent, RiskMinimum, WithdrawalMultiple, PairTrips, Cities, AndroidUrl, AppleUrl];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static bool NeedsSecondPerson(string key) => key == PaymentLimits || Numbers.TryGetValue(key, out var n) && n.SecondPerson;

    /// <returns>The one accepted spelling, or null. Only a download address may be empty.</returns>
    public static string? Normalize(string key, string value)
    {
        if (Numbers.TryGetValue(key, out var rule))
            return List(value) is [var n] && n >= rule.Minimum && n <= rule.Maximum && n % rule.Scale == 0 ? Text(n) : null;
        switch (key)
        {
            case PaymentLimits:
                return List(value) is [var low, var high] && low >= 100 && high > low && high <= 1_000_000_000 && low % 100 == 0 && high % 100 == 0 ? Text(low, high) : null;
            case Levels: return ReadLevels(value)?.ToString();
            case AndroidUrl: return Address(value, "play.google.com");
            case AppleUrl: return Address(value, "apps.apple.com");
            case Cities: return ReadCities(value) is { } cities ? Of(cities) : null;
            default: return null;
        }
    }

    /// <summary>A city in use is switched off, never removed: its trips and captains still refer to it.</summary>
    public static bool Follows(string key, string current, string next) => key != Cities || current.Length == 0 ||
        ReadCities(current)!.All(old => ReadCities(next)!.Any(c => c.Id == old.Id));

    public static string Describe(string key, string value)
    {
        if (Numbers.TryGetValue(key, out var rule))
            return $"{(Number(value) is { } n ? ((decimal)n / rule.Scale).ToString("0.##", CultureInfo.InvariantCulture) : value)} {rule.Unit}";
        return key switch
        {
            PaymentLimits when List(value) is [var low, var high] => $"من {low / 100} إلى {high / 100} ر.ي",
            Levels when ReadLevels(value) is { } l => string.Join(" • ", l.Steps.Select(s => FormattableString.Invariant($"{Names[s.Tier]} {s.Trips} رحلة وتقييم {s.Rating:0.0#}"))),
            Cities when ReadCities(value) is { } cities => string.Join("، ", cities.Select(c => c.Enabled ? c.Name : c.Name + " (موقوفة)")),
            _ => value,
        };
    }

    public static long? Number(string? value) => List(value) is [var n] ? n : null;
    public static (long Low, long High)? Pair(string? value) => List(value) is [var low, var high] ? (low, high) : null;
    public static string Text(params long[] numbers) => string.Join(':', numbers.Select(n => n.ToString(CultureInfo.InvariantCulture)));
    public static string Of(IEnumerable<City> cities) => JsonSerializer.Serialize(cities.OrderBy(c => c.Id), Json);

    public static CaptainLevels? ReadLevels(string? value) => List(value) is [var a, var ar, var b, var br, var c, var cr] && new[] { a, b, c }.All(n => n is >= 1 and <= 3000)
        && new[] { ar, br, cr }.All(n => n is >= 100 and <= 500) && a < b && b < c && ar <= br && br <= cr
        ? new((int)a, ar / 100.0, (int)b, br / 100.0, (int)c, cr / 100.0) : null;

    public static IReadOnlyList<City>? ReadCities(string? value)
    {
        City[]? cities;
        try { cities = JsonSerializer.Deserialize<City[]>(value ?? "", Json)?.Select(c => c with { Name = c.Name?.Trim() ?? "" }).OrderBy(c => c.Id).ToArray(); }
        catch (Exception e) when (e is JsonException or NullReferenceException) { return null; }
        return cities is { Length: >= 1 and <= 100 } && cities.All(c => c.Id != Guid.Empty && c.Name.Length is >= 2 and <= 100 && !c.Name.Any(char.IsControl)) && cities.Any(c => c.Enabled) &&
            cities.DistinctBy(c => c.Id).Count() == cities.Length && cities.DistinctBy(c => c.Name).Count() == cities.Length ? cities : null;
    }

    private static readonly Dictionary<string, string> Names = new() { ["silver"] = "فضي", ["gold"] = "ذهبي", ["platinum"] = "بلاتيني" };
    private static string? Address(string value, string host) => value.Length == 0 ? "" :
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host == host && uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.AbsolutePath.Length > 1 ? uri.AbsoluteUri : null;
    private static long[]? List(string? value)
    {
        var parts = (value ?? "").Split(':');
        var numbers = new long[parts.Length];
        for (var i = 0; i < parts.Length; i++) if (!long.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i])) return null;
        return numbers;
    }
}

/// <summary>Trips of the last 30 days and the riders' rating that earn each level. Recognition only.</summary>
public sealed record CaptainLevels(int SilverTrips, double SilverRating, int GoldTrips, double GoldRating, int PlatinumTrips, double PlatinumRating)
{
    public static readonly CaptainLevels Initial = new(50, 4.4, 120, 4.6, 200, 4.8);
    public IEnumerable<(string Tier, int Trips, double Rating)> Steps => [("silver", SilverTrips, SilverRating), ("gold", GoldTrips, GoldRating), ("platinum", PlatinumTrips, PlatinumRating)];

    /// <summary>A captain nobody has rated yet starts at bronze.</summary>
    public (string Tier, int? NextTrips) Of(int trips, double? rating)
    {
        var reached = Steps.TakeWhile(s => trips >= s.Trips && (rating ?? 0) >= s.Rating).Count();
        return (reached == 0 ? "bronze" : Steps.ElementAt(reached - 1).Tier, reached == 3 ? null : Steps.ElementAt(reached).Trips);
    }
    public override string ToString() => OperatingValues.Text(Steps.SelectMany(s => new[] { (long)s.Trips, (long)Math.Round(s.Rating * 100) }).ToArray());
}

/// <summary>How long a new rider may name who invited them, and how long the inviter's discount lasts.</summary>
public sealed record InvitationTerms(int JoinDays, int RewardDays)
{
    public static readonly InvitationTerms Initial = new(14, 60);
}
