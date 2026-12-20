using Microsoft.Extensions.DependencyInjection.Extensions;
using Nuqla.Api.Promotions;
using Nuqla.Application.Administration;
using Nuqla.Application.Payments;
using Nuqla.Application.Pricing;
using Nuqla.Application.Promotions;
using Nuqla.Application.Trips;
using Nuqla.Infrastructure.Administration;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Safety;
using static Nuqla.Application.Administration.OperatingValues;

namespace Nuqla.Api.Administration;

public static class LiveValueRegistration
{
    /// <summary>Call last. Each policy the deployment set stays the starting value, and from then on every
    /// request reads what staff chose. A feature that is off adds no setting.</summary>
    public static void AddLiveValues(this IServiceCollection services)
    {
        if (services.SingleOrDefault(d => d.ServiceType == typeof(ConfiguredSettings))?.ImplementationInstance is not ConfiguredSettings known) return;
        var values = new Dictionary<string, string>(known.Values);
        services.AddSingleton(s => LiveSettings.Stored(s.GetRequiredService<IServiceScopeFactory>()));

        Live<CaptainLevels>(p => [(Levels, p.ToString())], (p, live) => ReadLevels(live.Text(Levels)) ?? p);
        // No reward until staff choose an amount.
        Live<InvitationTerms>(p => [(ServiceSettings.InvitationReward, ""), (JoinDays, Text(p.JoinDays)), (RewardDays, Text(p.RewardDays))], (p, live) => new(live.Whole(JoinDays, p.JoinDays), live.Whole(RewardDays, p.RewardDays)));
        Live<PromotionQuotaPolicy>(p => [(UsesPerRider, Text(p.PerActorQuota ?? 1))], (p, live) => p with { PerActorQuota = live.Whole(UsesPerRider, p.PerActorQuota ?? 1) });
        Live<InvitePage>(p => [(AndroidUrl, p.Android), (AppleUrl, p.Apple)], (p, live) => InvitePage.Create(live.Text(AndroidUrl) ?? p.Android, live.Text(AppleUrl) ?? p.Apple));
        Live<VerifiedTripArrivalPolicy>(p => [(ArrivalMeters, Text((long)p.RadiusMeters))],
            (p, live) => p with { Version = live.Version(ArrivalMeters, p.Version), RadiusMeters = OperatingValues.Number(live.Text(ArrivalMeters)) ?? p.RadiusMeters });
        Live<ReportedNoShowPolicy>(p => [(NoShowSeconds, Text(p.MinimumWaitSeconds))], (p, live) => p with { Version = live.Version(NoShowSeconds, p.Version), MinimumWaitSeconds = live.Whole(NoShowSeconds, p.MinimumWaitSeconds) });
        Live<TripStartCodePolicy>(p => [(StartCodeSeconds, Text((long)p.Lifetime.TotalSeconds))], (p, live) => new(live.Seconds(StartCodeSeconds, p.Lifetime)));
        Live<FareRequestLimits>(p => [(QuoteSeconds, Text((long)p.Lifetime.TotalSeconds))], (p, live) => p with { Lifetime = live.Seconds(QuoteSeconds, p.Lifetime) });
        Live<TripReassignmentPolicy>(p => [(Reassignments, Text(p.MaximumReleases))], (p, live) => p with { Version = live.Version(Reassignments, p.Version), MaximumReleases = live.Whole(Reassignments, p.MaximumReleases) });
        Live<TripSharePolicy>(p => [(ShareSeconds, Text((long)p.Lifetime.TotalSeconds))], (p, live) => p with { Lifetime = live.Seconds(ShareSeconds, p.Lifetime) });
        Live<RouteDeviationPolicy>(p => [(DeviationMeters, Text(p.MarginMeters))], (p, live) => new(live.Whole(DeviationMeters, p.MarginMeters)));
        Live<ElectronicPaymentPolicy>(p => [(PaymentLimits, Text(p.MinimumMinor, p.MaximumMinor))],
            (p, live) => Pair(live.Text(PaymentLimits)) is var (low, high) ? p with { MinimumMinor = low, MaximumMinor = high } : p);
        Live<RiskPolicy>(p => [(FailedTopUps, Text(p.FailedTopUps)), (DuplicateMinutes, Text(p.DuplicateMinutes)), (QuickMinutes, Text(p.QuickTransferMinutes)), (QuickPercent, Text(p.QuickTransferPercent)),
                (RiskMinimum, Text(p.MinimumMinor)), (WithdrawalMultiple, Text(p.WithdrawalMultiple)), (PairTrips, Text(p.PairTripsPerDay))],
            (p, live) => new(live.Whole(FailedTopUps, p.FailedTopUps), live.Whole(DuplicateMinutes, p.DuplicateMinutes), live.Whole(QuickMinutes, p.QuickTransferMinutes), live.Whole(QuickPercent, p.QuickTransferPercent),
                live.Number(RiskMinimum, p.MinimumMinor), live.Whole(WithdrawalMultiple, p.WithdrawalMultiple), live.Whole(PairTrips, p.PairTripsPerDay)));
        Live<CaptainRegistrationPolicy>(p => [(Cities, Of(p.Cities))], (p, live) => ReadCities(live.Text(Cities)) is { } cities ? p.Serving(cities) : p);

        services.Replace(ServiceDescriptor.Singleton(new ConfiguredSettings(values)));

        void Live<T>(Func<T, (string Key, string Value)[]> shown, Func<T, LiveSettings, T> current) where T : class
        {
            var registered = services.Where(d => d.ServiceType == typeof(T)).ToArray();
            if (registered.Length == 0) return;
            if (registered is not [{ ImplementationInstance: T configured }]) throw new InvalidOperationException($"Exactly one configured {typeof(T).Name} required.");
            foreach (var (key, value) in shown(configured)) values[key] = value;
            services.Remove(registered[0]);
            services.AddScoped(s => current(configured, s.GetRequiredService<LiveSettings>()));
        }
    }
}
