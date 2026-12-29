import '../../maps/key_free_maps.dart';
import '../../maps/map_screens.dart';
import '../../authentication/presentation/sign_in_screens.dart';
import '../../authentication/presentation/sign_out_screens.dart';
import '../../captains/captain_documents_controller.dart';
import '../../captains/captain_joining_controller.dart';
import '../../captains/presentation/joining_screens.dart';
import '../../captains/presentation/own_document_screens.dart';
import '../../device_location/captain_location_publisher.dart';
import '../../dispatch/captain_dispatch_controller.dart';
import '../../dispatch/presentation/captain_shift.dart';
import '../../dispatch/presentation/captain_trip_screens.dart';
import '../../dispatch/presentation/duty_screens.dart';
import '../../dispatch/presentation/homeward_screens.dart';
import '../../dispatch/presentation/offer_screens.dart';
import '../../documents/document_picker.dart';
import '../../finance/captain_insight.dart';
import '../../finance/cash_earnings_controller.dart';
import '../../finance/expense_desk.dart';
import '../../finance/presentation/captain_settlement_screens.dart';
import '../../finance/presentation/earnings_screens.dart';
import '../../finance/presentation/expense_screens.dart';
import '../../finance/presentation/performance_screens.dart';
import '../../finance/settlement_desk.dart';
import '../../fleet/application/captain_duty_controller.dart';
import '../../geography/application/location_search_controller.dart';
import '../../geography/application/zone_desk.dart';
import '../../geography/presentation/demand_screens.dart';
import '../../notifications/application/notice_inbox_controller.dart';
import '../../notifications/presentation/inbox_screens.dart';
import '../../notifications/presentation/notice_watch.dart';
import '../../payments/money_desk.dart';
import '../../payments/presentation/captain_payment_screens.dart';
import '../../profiles/account_privacy.dart';
import '../../profiles/application/profile_controller.dart';
import '../../profiles/data/preferences_repository.dart';
import '../../profiles/data/profile_repository.dart';
import '../../profiles/presentation/preference_screens.dart';
import '../../profiles/presentation/privacy_screens.dart';
import '../../profiles/presentation/profile_screens.dart';
import '../../promotions/presentation/captain_goal_screens.dart';
import '../../promotions/promotion_desk.dart';
import '../../safety/presentation/captain_safety_screens.dart';
import '../../shell/screen_feature.dart';
import '../../shell/switched_off_slots.dart';
import '../../support/presentation/captain_support_screens.dart';
import '../../trips/presentation/rating_screens.dart';
import '../../trips/presentation/trip_history_screens.dart';
import '../../shell/connection_screens.dart';
import '../../trips/presentation/trip_poller.dart';
import '../../trips/presentation/trip_tracking_screens.dart';
import '../../trips/trip_history_controller.dart';
import '../../trips/trip_text.dart' show endedTripStatuses;
import '../../trips/trip_rating_controller.dart';
import '../../trips/viewed_trip.dart';
import '../../wallets/presentation/wallet_screens.dart';
import '../../wallets/wallet_read_controller.dart';
import 'app_composition.dart';

/// The 53 original captain screens.
final class CaptainComposition extends AppComposition {
  CaptainComposition(super.dependencies, super.redraw) : super(role: 'captain');

  static const _targets = {15, 20, 21, 45, 53};

  @override
  bool opens(int? target) => target == null || _targets.contains(target);

  @override
  List<ScreenFeature> compose() {
    final d = dependencies, client = d.sessionApi;
    final profile = shell.watch(ProfileController(ProfileRepository(d.api)));
    shell.holdFieldsWhile(() => profile.busy);
    final profiles = ProfileScreens(shell, profile, trustedPhoneScreens: d.enableSafety ? const {18} : const {});
    final wallet = shell.watch(WalletReadController(d.api, auth, 'captain'));

    final documents = d.enableCaptainDocuments
        ? shell.watch(
            CaptainDocumentsController(
              auth,
              client,
              d.privateFiles,
              d.documentKindLabels,
              d.vehicleDocumentKinds,
              scanInterval: d.documentScanInterval,
            ),
          )
        : null;
    final shift = _shift(documents);
    final history = d.enableTripHistory ? shell.watch(TripHistoryController(auth, client, 'captain')) : null;
    final viewed = ViewedTrip(history: history);
    final insight = d.enableSettlements ? shell.watch(CaptainInsight(auth, client)) : null;
    String? endedTrip() => shift.trackedTrip?.status == 'completed' ? shift.trackedTrip!.id : null;
    if (insight != null) {
      // The money of a trip is read as soon as the trip ends.
      shift.dispatch?.addListener(() {
        if (!viewed.fromHistory) insight.loadTrip(endedTrip());
      });
    }
    final ratings = RatingScreens(
      shell,
      d.enableTripRatings ? shell.watch(TripRatingController(auth, client, 'captain')) : null,
      viewed,
      gate,
    );
    final tracking = d.enableTripTracking
        ? TripTrackingScreens(
            shell,
            shift,
            foreground: foreground,
            sessionApi: client,
            showsMap: d.enableGoogleTripMap || d.streetMap,
            mapBuilder: d.tripMapBuilder,
            waitingMap: d.streetMap ? (trip) => streetWaitingMap(trip, note: 'نحدد موقعك الآن') : null,
          )
        : null;
    final picker = d.documentImages == null ? null : DocumentPicker(shell, d.documentImages!);
    final support = d.enableSupport
        ? CaptainSupportScreens(
            shell,
            shell.watch(d.supportDesk()),
            picker!,
            dial: d.dial,
            viewedTrip: () => viewed.trip,
          )
        : null;
    final safety = d.enableSafety
        ? CaptainSafetyScreens(
            tripSafety(
              trip: () => shift.trackedTrip,
              trustedPhone: () => profile.profile?.emergencyPhone,
              contactSupport: support?.contact,
            ),
          )
        : null;
    final trips = CaptainTripScreens(
      shell,
      shift,
      ratings: ratings,
      tracking: tracking,
      money: insight?.tripMoney,
      callText: safety == null ? null : () => safety.callText,
      reportsNoShow: d.enableReportedNoShow,
    );

    final offers = OfferScreens(shell, shift);
    final zones = d.enableZones ? shell.watch(ZoneDesk(auth, client)) : null;
    final joining = d.enableCaptainRegistration
        ? shell.watch(CaptainJoiningController(auth, client, d.privateFiles, scanInterval: d.documentScanInterval))
        : null;

    final earlier = TripHistoryScreens(
      shell,
      viewed,
      ratings: ratings,
      reports: support != null,
      captainMoney: insight?.tripMoney,
      onOpened: (trip) {
        if (trip.status == 'completed') insight?.loadTrip(trip.id, again: true);
      },
    );
    final subjects = <String, NoticeSubject>{
      if (history != null)
        'trip': (
          label: 'عرض الرحلة',
          open: (c, notice) async {
            final running = shift.trackedTrip;
            running?.id == notice.resourceId && !endedTripStatuses.contains(running!.status)
                ? shell.go(c, shift.tripScreen!)
                : await earlier.openId(c, notice.resourceId!);
          },
        ),
      if (support != null) 'ticket': (label: 'عرض التذكرة', open: (c, notice) => support.openId(c, notice.resourceId!)),
      if (d.enableSettlements) 'settlement': (label: 'عرض التسويات', open: (c, _) async => shell.go(c, 14)),
      if (d.enablePayments) 'payment': (label: 'عرض طلبات السحب', open: (c, _) async => shell.go(c, 51)),
      if (d.enableCaptainDocuments) 'captain': (label: 'عرض الوثائق', open: (c, _) async => shell.go(c, 16)),
    };

    return [
      if (d.streetMap)
        MapScreens(shell, {
          'captain-home-map-01': () => selfScene(shift.gps?.measured),
          'captain-offer-map-02': () {
            final offer = shift.dispatch?.offer;
            return offer == null
                ? selfScene(shift.gps?.measured)
                : endsScene(offer.pickup, offer.destination, self: shift.gps?.measured);
          },
          'captain-demand-map-10': () => zonesScene(zones?.demand?.zones, self: shift.gps?.measured),
        }),
      SignInScreens(shell, d.api, registersCaptains: d.enableCaptainRegistration, dial: d.dial),
      if (d.enablePayments) CaptainPaymentScreens(shell, shell.watch(CaptainMoney(auth, client))),
      if (d.enableSettlements) CaptainSettlementScreens(shell, shell.watch(SettlementDesk(auth, client))),
      if (d.enablePromotions) CaptainGoalScreens(shell, shell.watch(PromotionDesk(auth, client))),
      if (d.enableZones) DemandScreens(shell, zones!, openLink: d.openLink),
      if (d.enableSettlements) ExpenseScreens(shell, shell.watch(ExpenseDesk(auth, client))),
      if (d.enableHomeward && shift.duty != null)
        HomewardScreens(shell, shift, shift.duty!, shell.watch(LocationSearchController(d.api))),
      if (d.enableAccountPrivacy) PrivacyScreens(shell, shell.watch(AccountPrivacy(auth, client)), profiles, wallet),
      ?safety,
      ?support,
      if (d.enableCaptainRegistration)
        JoiningScreens(shell, joining!, picker!),
      if (documents != null)
        OwnDocumentScreens(
          shell,
          documents,
          picker!,
          refusals: d.documentRejectionReasons,
          joining: () => joining?.captain != null && joining!.captain!.status != 'approved',
        ),
      WalletScreens(shell, wallet),
      InboxScreens(
        shell,
        shell.watch(NoticeInboxController(d.api, sessionChanges: d.sessionChanges)),
        gate,
        subjects: subjects,
      ),
      ratings,
      earlier,
      SignOutScreens(shell),
      PreferenceScreens(shell, PreferencesRepository(d.api)),
      offers,
      trips,
      ?tracking,
      if (insight != null) PerformanceScreens(insight, endedTrip: endedTrip),
      DutyScreens(shell, shift, insight: insight),
      EarningsScreens(d.enableCashEarnings ? shell.watch(CashEarningsController(d.api, auth)) : null),
      profiles,
      if (d.tripPollInterval case final interval?)
        TripPoller(
          shell,
          interval: interval,
          foreground: foreground,
          screens: const {3, 4, 5, 6, 7},
          paused: (_) => shift.recovery.running,
          poll: trips.poll,
        ),
      if (d.tripPollInterval != null && d.locationPolicy != null)
        TripPoller(
          shell,
          // Just before the next position is sent, because that withdraws the offers made for the last one.
          interval: d.locationPolicy!.interval - const Duration(seconds: 1),
          foreground: foreground,
          screens: const {1, 2, 38, 53},
          paused: (_) => shift.recovery.running,
          poll: offers.watch,
        ),
      // Not while driving: only where the captain waits for an offer or for the rider.
      ConnectionScreens(
        shell,
        d.connection,
        page: 22,
        covers: const {1, 4},
        ping: d.api.health,
        keepsTrip: () => shift.dispatch?.trip != null,
      ),
      NoticeWatch(shell, client, gate, inbox: 19, journey: const {1, 2, 3, 4, 5, 6, 7}),
      const SwitchedOffSlots(),
    ];
  }

  CaptainShift _shift(CaptainDocumentsController? documents) {
    final d = dependencies;
    if (!d.enableCashCycle) return CaptainShift(shell, documents: documents, recovers: false);
    final source = d.locationSource, policy = d.locationPolicy;
    return CaptainShift(
      shell,
      recovers: d.enableTripRecovery,
      documents: documents,
      duty: shell.watch(CaptainDutyController(d.api, auth)),
      dispatch: shell.watch(
        CaptainDispatchController(
          d.api,
          auth,
          scopedApi: d.enableTripRecovery ? d.sessionApi : null,
          cashJournal: d.cashConfirmationJournal,
          commandJournal: d.captainCommandJournal,
        ),
      ),
      gps: source == null || policy == null
          ? null
          : shell.watch(
              CaptainLocationPublisher(
                d.sendCaptainLocation,
                auth,
                source,
                policy,
                // The meter only trusts a trip that the server still runs.
                verifyMeteredTrip: (session, id) async {
                  final trip = await d.sessionApi(session).getTrip(id: id);
                  return trip.id == id && trip.captainId == session.actorId && trip.status == 'inProgress';
                },
              ),
            ),
    );
  }
}
