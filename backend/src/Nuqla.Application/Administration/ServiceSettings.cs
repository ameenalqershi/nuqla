using System.Globalization;
using System.Text.Json;
using Nuqla.Application.Finance;
using Nuqla.Application.Geography;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Administration;

/// <summary>Values staff change from the control app. Null means nobody has changed this one, so the
/// deployment's value applies. An empty text means it was switched off.</summary>
public interface IServiceSettings
{
    /// <param name="at">Null for the value now; otherwise the value that applied at that time.</param>
    Task<string?> ReadAsync(string key, DateTimeOffset? at, CancellationToken ct);
}

public sealed record CollectionDetails(string? Name = null, string? Beneficiary = null, string? Account = null, string? Address = null, string? Hours = null);

/// <summary>Every setting, its accepted form and its meaning for the service that uses it.</summary>
public static class ServiceSettings
{
    public const string SupportPhone = "support.phone", Demand = "demand.levels", TripsPerCaptain = "demand.trips_per_captain",
        WeeklyGoal = "captain.weekly_goal", Transfer = "collection.transfer", Wallet = "collection.wallet", Office = "collection.office", InvitationReward = "invitation.reward";
    public static readonly string[] All = [SupportPhone, Demand, TripsPerCaptain, WeeklyGoal, InvitationReward, Transfer, Wallet, Office, .. OperatingValues.All];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>These move company money, so a second person has to agree.</summary>
    public static bool NeedsSecondPerson(string key) => key is WeeklyGoal or InvitationReward or Transfer or Wallet or Office || OperatingValues.NeedsSecondPerson(key);

    /// <returns>The one accepted spelling of the value, or null when it is not valid.</returns>
    public static string? Normalize(string key, string? value)
    {
        value = value?.Trim() ?? "";
        if (value.Length > 2000 || value.Any(char.IsControl)) return null;
        if (OperatingValues.All.Contains(key, StringComparer.Ordinal)) return OperatingValues.Normalize(key, value);
        if (value.Length == 0) return key is SupportPhone or WeeklyGoal or InvitationReward or Transfer or Wallet or Office ? "" : null;
        switch (key)
        {
            case SupportPhone: return value.Length is >= 8 and <= 16 && value[0] == '+' && value.Skip(1).All(char.IsAsciiDigit) ? value : null;
            case Demand: return Pair(value) is (var low, var high) && low is >= 100 and < 100_000 && high > low && high <= 100_000 ? $"{low}:{high}" : null;
            case TripsPerCaptain: return Whole(value) is >= 1 and <= 10 and var trips ? $"{trips}" : null;
            case WeeklyGoal: return Pair(value) is (var count, var reward) && count is >= 1 and <= 1000 && reward is >= 100 and <= 100_000_000 ? $"{count}:{reward}" : null;
            case InvitationReward: return Amount(value) is { } gift ? $"{gift}" : null;
            case Transfer or Wallet or Office:
                try
                {
                    var details = JsonSerializer.Deserialize<CollectionDetails>(value, Json);
                    if (details is null || Channel(key, details) is not { } channel) return null;
                    return JsonSerializer.Serialize(key == Office ? new CollectionDetails(Address: channel.Address, Hours: channel.Hours)
                        : new CollectionDetails(channel.Name, channel.Beneficiary, channel.Account), Json);
                }
                catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
            default: return null;
        }
    }

    public static async Task<string?> PhoneAsync(this IServiceSettings? settings, string? configured, CancellationToken ct) =>
        settings is null ? configured : await settings.ReadAsync(SupportPhone, null, ct) switch { null => configured, "" => null, var phone => phone };

    public static async Task<FleetDemandReadPolicy> ApplyAsync(this IServiceSettings? settings, FleetDemandReadPolicy configured, CancellationToken ct) =>
        settings is not null && Pair(await settings.ReadAsync(Demand, null, ct)) is (var low, var high)
            ? new(configured.MaximumAge, (int)low, (int)high, configured.MaximumZones) : configured;

    public static async Task<ForecastPolicy> ApplyAsync(this IServiceSettings? settings, ForecastPolicy configured, CancellationToken ct)
    {
        if (settings is null) return configured;
        if (Pair(await settings.ReadAsync(Demand, null, ct)) is (var low, var high)) configured = configured with { LowBasisPoints = (int)low, HighBasisPoints = (int)high };
        return Whole(await settings.ReadAsync(TripsPerCaptain, null, ct)) is { } trips ? configured with { TripsPerCaptainPerSlot = (int)trips } : configured;
    }

    /// <summary>The goal a week started with. A change made during a week counts from the next one,
    /// so nobody's target moves after they began working towards it.</summary>
    public static async Task<CashWeeklyGoal?> GoalAsync(this IServiceSettings? settings, CashWeeklyGoal? configured, CashSettlementWeek? week, DateTimeOffset weekStart, CancellationToken ct)
    {
        if (settings is null || week is null) return configured;
        var value = await settings.ReadAsync(WeeklyGoal, weekStart, ct);
        return value is null ? configured : Pair(value) is (var trips, var reward) ? new((int)trips, reward, week) : null;
    }

    public static async Task<IReadOnlyList<CollectionChannel>> ChannelsAsync(this IServiceSettings? settings, CashCollectionChannels? configured, CancellationToken ct)
    {
        var items = (configured ?? CashCollectionChannels.None).Items;
        if (settings is null) return items;
        var result = new List<CollectionChannel>();
        foreach (var (key, method) in new[] { (Transfer, "transfer"), (Wallet, "wallet"), (Office, "office") })
        {
            var value = await settings.ReadAsync(key, null, ct);
            var channel = value is null ? items.FirstOrDefault(i => i.Method == method) : value.Length == 0 ? null : Channel(key, JsonSerializer.Deserialize<CollectionDetails>(value, Json)!);
            if (channel is not null) result.Add(channel);
        }
        return result;
    }

    /// <summary>What an inviter earns, in minor units; null when no reward is set.</summary>
    public static long? Amount(string? value) => Whole(value) is >= 100 and <= 100_000_000 and var minor ? minor : null;

    /// <summary>The value as the audit log shows it.</summary>
    public static string Describe(string key, string value)
    {
        if (value.Length == 0) return "غير محدد";
        if (OperatingValues.All.Contains(key, StringComparer.Ordinal)) return OperatingValues.Describe(key, value);
        string Ratio(long basis) => (basis / 10_000m).ToString("0.##", CultureInfo.InvariantCulture);
        switch (key)
        {
            case Demand when Pair(value) is (var low, var high): return $"منخفض أقل من {Ratio(low)} • مرتفع من {Ratio(high)}";
            case TripsPerCaptain: return $"{value} رحلات في الساعة";
            case WeeklyGoal when Pair(value) is (var trips, var reward): return $"{trips} رحلة • {reward / 100} ر.ي";
            case InvitationReward when Amount(value) is { } minor: return $"{minor / 100} ر.ي";
            case Transfer or Wallet or Office when JsonSerializer.Deserialize<CollectionDetails>(value, Json) is { } d:
                return string.Join(" • ", new[] { d.Name, d.Beneficiary, d.Account, d.Address, d.Hours }.Where(x => !string.IsNullOrEmpty(x)));
            default: return value;
        }
    }

    public static string Of(string key, CollectionChannel? channel) => channel is null ? "" : JsonSerializer.Serialize(key == Office
        ? new CollectionDetails(Address: channel.Address, Hours: channel.Hours) : new CollectionDetails(channel.Name, channel.Beneficiary, channel.Account), Json);

    private static CollectionChannel? Channel(string key, CollectionDetails d)
    {
        var section = key switch { Transfer => "Transfer", Wallet => "Wallet", _ => "Office" };
        return CashCollectionChannels.Read(k => k.StartsWith(section + ":", StringComparison.Ordinal) ? k[(section.Length + 1)..] switch
        {
            "Name" => section == "Office" ? null : d.Name, "Beneficiary" => d.Beneficiary, "Account" => d.Account, "Address" => d.Address, "Hours" => d.Hours, _ => null,
        } : null).Items.SingleOrDefault();
    }

    private static long? Whole(string? text) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
    private static (long First, long Second)? Pair(string? text) => text?.Split(':') is [var a, var b] && Whole(a) is { } first && Whole(b) is { } second ? (first, second) : null;
}
