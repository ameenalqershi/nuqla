import 'package:flutter/widgets.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../maps/key_free_maps.dart';
import '../../maps/map_screens.dart';
import '../../maps/street_painter.dart' show MapScene;
import '../../authentication/presentation/sign_in_screens.dart';
import '../../authentication/presentation/sign_out_screens.dart';
import '../../device_location/rider_device_pickup.dart';
import '../../documents/document_picker.dart';
import '../../geography/application/location_search_controller.dart';
import '../../geography/presentation/pickup_screens.dart';
import '../../notifications/application/notice_inbox_controller.dart';
import '../../notifications/presentation/inbox_screens.dart';
import '../../notifications/presentation/notice_watch.dart';
import '../../payments/money_desk.dart';
import '../../payments/presentation/payment_journey.dart';
import '../../payments/presentation/payment_result_screens.dart';
import '../../payments/presentation/tip_screens.dart';
import '../../payments/presentation/top_up_screens.dart';
import '../../payments/presentation/transfer_screens.dart';
import '../../payments/presentation/trip_payment_screens.dart';
import '../../places/application/place_draft.dart';
import '../../places/application/places_controller.dart';
import '../../places/data/api_places_repository.dart';
import '../../places/presentation/place_screens.dart';
import '../../places/presentation/place_search_screens.dart';
import '../../pricing/application/fare_options_controller.dart';
import '../../pricing/presentation/rider_fare_slots.dart';
import '../../profiles/account_privacy.dart';
import '../../profiles/application/profile_controller.dart';
import '../../profiles/data/preferences_repository.dart';
import '../../profiles/data/profile_repository.dart';
import '../../profiles/presentation/preference_screens.dart';
import '../../profiles/presentation/privacy_screens.dart';
import '../../profiles/presentation/profile_screens.dart';
import '../../promotions/presentation/rider_promotion_screens.dart';
import '../../promotions/promotion_desk.dart';
import '../../safety/presentation/rider_safety_screens.dart';
import '../../shell/screen_feature.dart';
import '../../shell/switched_off_slots.dart';
import '../../support/presentation/rider_support_screens.dart';
import '../../trips/presentation/cash_method_screens.dart';
import '../../trips/presentation/fare_screens.dart';
import '../../trips/presentation/rating_screens.dart';
import '../../trips/presentation/receipt_screens.dart';
import '../../trips/presentation/rider_journey.dart';
import '../../trips/presentation/rider_trip_screens.dart';
import '../../trips/presentation/trip_cancellation_screens.dart';
import '../../trips/presentation/trip_history_screens.dart';
import '../../shell/connection_screens.dart';
import '../../trips/presentation/trip_poller.dart';
import '../../trips/presentation/trip_tracking_screens.dart';
import '../../trips/rider_cash_booking_controller.dart';
import '../../trips/trip_history_controller.dart';
import '../../trips/trip_text.dart' show endedTripStatuses;
import '../../trips/trip_rating_controller.dart';
import '../../trips/viewed_trip.dart';
import '../../wallets/presentation/wallet_screens.dart';
import '../../wallets/wallet_read_controller.dart';
import 'app_composition.dart';

/// The 60 original rider screens.
final class RiderComposition extends AppComposition {
  RiderComposition(super.dependencies, super.redraw) : super(role: 'rider');

  static const _targets = {2, 3, 8, 10, 13, 21, 31, 47, 51};

  @override
  bool opens(int? target) => target == null || _targets.contains(target);

  /// Prices a trip to a place; it is ready once every feature is built.
  late final Future<void> Function(BuildContext, Address) _priceTo;

  @override
  List<ScreenFeature> compose() {
    final d = dependencies, client = d.sessionApi;
    final profile = shell.watch(ProfileController(ProfileRepository(d.api)));
    final places = shell.watch(PlacesController(ApiPlacesRepository(d.api)));
    shell
      ..holdFieldsWhile(() => profile.busy)
      ..holdFieldsWhile(() => places.busy);
    final wallet = shell.watch(WalletReadController(d.api, auth, 'rider'));
    final promotions = d.enablePromotions ? shell.watch(PromotionDesk(auth, client)) : null;
    final profiles = ProfileScreens(shell, profile, trustedPhoneScreens: d.enableSafety ? const {41, 57} : const {});

    final booking = _booking(), journey = RiderJourney(shell, booking, recovers: d.enableTripRecovery);
    final history = d.enableTripHistory ? shell.watch(TripHistoryController(auth, client, 'rider')) : null;
    final viewed = ViewedTrip(history: history, booking: booking);
    final ratings = RatingScreens(
      shell,
      d.enableTripRatings ? shell.watch(TripRatingController(auth, client, 'rider')) : null,
      viewed,
      gate,
    );
    final tracking = d.enableTripTracking
        ? TripTrackingScreens(
            shell,
            journey,
            foreground: foreground,
            sessionApi: client,
            showsMap: d.enableGoogleTripMap || d.streetMap,
            mapBuilder: d.tripMapBuilder,
            waitingMap: d.streetMap ? streetWaitingMap : null,
          )
        : null;

    final support = d.enableSupport
        ? RiderSupportScreens(
            shell,
            shell.watch(d.supportDesk()),
            DocumentPicker(shell, d.documentImages!),
            dial: d.dial,
            runningTrip: () => journey.trackedTrip,
          )
        : null;
    final safety = d.enableSafety
        ? RiderSafetyScreens(
            shell,
            tripSafety(
              trip: () => journey.trackedTrip,
              trustedPhone: () => profile.profile?.emergencyPhone,
              contactSupport: support?.contact,
            ),
          )
        : null;
    final cancellation = TripCancellationScreens(
      shell,
      journey,
      viewed,
      reasons: d.riderFareQualification?.cancellationReasons ?? const {},
    );
    final rebook = d.riderFareQualification == null ? null : (BuildContext c, Address place) => _priceTo(c, place);
    final trips = RiderTripScreens(
      shell,
      journey,
      viewed,
      ratings: ratings,
      cancellation: cancellation,
      tracking: tracking,
      contactText: safety == null ? null : () => safety.contactText,
      safety: safety != null,
      rebook: rebook,
    );

    final earlier = TripHistoryScreens(
      shell,
      viewed,
      ratings: ratings,
      paysOnline: d.enablePayments,
      reports: support != null,
      rebook: rebook,
    );
    final subjects = <String, NoticeSubject>{
      if (history != null)
        'trip': (
          label: 'عرض الرحلة',
          open: (c, notice) async {
            final running = journey.trackedTrip;
            running?.id == notice.resourceId && !endedTripStatuses.contains(running!.status)
                ? shell.go(c, journey.screen!)
                : await earlier.openId(c, notice.resourceId!);
          },
        ),
      if (support != null) 'ticket': (label: 'عرض التذكرة', open: (c, notice) => support.openId(c, notice.resourceId!)),
      if (d.enablePayments) 'payment': (label: 'عرض المحفظة', open: (c, _) async => shell.go(c, 7)),
      if (promotions != null) 'promotion': (label: 'عرض القسائم', open: (c, _) async => shell.go(c, 27)),
    };

    return [
      if (d.streetMap) MapScreens(shell, {'rider-history-map-09': () => tripScene(viewed.trip)}),
      SignInScreens(shell, d.api, dial: d.dial),
      if (d.enablePayments) ..._payments(viewed),
      if (promotions != null) RiderPromotionScreens(shell, promotions, openLink: d.openLink),
      if (d.enableAccountPrivacy) PrivacyScreens(shell, shell.watch(AccountPrivacy(auth, client)), profiles, wallet),
      ?safety,
      ?support,
      WalletScreens(shell, wallet, payable: d.enablePayments),
      InboxScreens(
        shell,
        shell.watch(NoticeInboxController(d.api, sessionChanges: d.sessionChanges)),
        gate,
        subjects: subjects,
      ),
      ratings,
      earlier,
      SignOutScreens(shell),
      ..._departure(journey, places, promotions, profiles),
      profiles,
      PreferenceScreens(shell, PreferencesRepository(d.api)),
      CashMethodScreens(shell, booking),
      cancellation,
      ReceiptScreens(shell, viewed, openLink: d.openLink),
      trips,
      ?tracking,
      if (d.tripPollInterval case final interval?)
        TripPoller(
          shell,
          interval: interval,
          foreground: foreground,
          screens: const {32, 33, 34, 35, 36, 9},
          paused: (screen) => journey.recovery.running || viewed.fromHistory && screen == 9,
          poll: trips.poll,
        ),
      ConnectionScreens(
        shell,
        d.connection,
        page: 46,
        covers: const {32, 33, 34, 36},
        ping: d.api.health,
      ),
      NoticeWatch(shell, client, gate, inbox: 58, journey: const {9, 32, 33, 34, 35, 36}),
      const SwitchedOffSlots(),
    ];
  }

  RiderCashBookingController? _booking() {
    final d = dependencies;
    if (!d.enableCashCycle || d.riderFareQualification == null && !d.enableTripRecovery) return null;
    return shell.watch(
      RiderCashBookingController(
        d.api,
        auth,
        journal: d.bookingJournal,
        cancellationJournal: d.cancellationJournal,
        scopedApi: d.enableTripRecovery ? d.sessionApi : null,
      ),
    );
  }

  /// From a pickup point and a destination to the offers for them. Each step
  /// leads to another feature, so the steps meet here.
  List<ScreenFeature> _departure(
    RiderJourney journey,
    PlacesController places,
    PromotionDesk? promotions,
    ProfileScreens profiles,
  ) {
    final d = dependencies, config = d.riderFareQualification;
    final locations = shell.watch(LocationSearchController(d.api, auth: config == null ? null : auth));
    final draft = PlaceDraft();
    RiderFareSlots? slots;
    RiderDevicePickup? device;
    if (config != null) {
      slots = RiderFareSlots(
        shell.watch(FareOptionsController(d.api, auth: auth)),
        economyCategoryId: config.economyCategoryId,
        taxiCategoryId: config.taxiCategoryId,
        familyCategoryId: config.familyCategoryId,
      );
      if (d.pickupSource != null && d.pickupPolicy != null) {
        device = shell.watch(RiderDevicePickup(auth, d.sessionApi, d.pickupSource!, d.pickupPolicy!));
      }
    }
    late final PickupScreens pickup;
    final fares = FareScreens(
      shell,
      journey,
      slots: slots,
      confirmedPickup: config?.confirmedPickup,
      device: device,
      promotions: promotions,
      ensureName: profiles.ensureName,
      choosePickup: (BuildContext c, Address? destination) => pickup.begin(c, destination: destination),
    );
    _priceTo = fares.load;
    pickup = PickupScreens(
      shell,
      device,
      foreground: foreground,
      mayStart: journey.mayStart,
      onStart: fares.clear,
      onDestination: (c, destination) => fares.load(c, destination, replace: true),
      editingPlace: () => draft.active,
      showsMap: d.enableGooglePickupMap || d.streetMap,
      mapBuilder: d.pickupMapBuilder,
    );
    MapScene? here() {
      final known = [
        ?device?.measured,
        for (final kind in const ['home', 'work']) ...places.items.where((p) => p.kind == kind).map((p) => p.address.point),
      ];
      return device?.measured != null
          ? MapScene(self: device!.measured)
          : known.isEmpty
          ? null
          : MapScene(around: known.first);
    }

    return [
      if (d.streetMap)
        MapScreens(shell, {
          'rider-home-map-02': here,
          for (final n in const ['04', '05', '06'])
            'rider-fare-map-$n': () => switch (fares.ends) {
              (final from, final to) => endsScene(from, to),
              null => here(),
            },
          'rider-settings-map-30': here,
          'rider-search-map-32': () => tripScene(journey.trackedTrip ?? journey.booking?.trip, waits: true),
        }),
      pickup,
      PlaceScreens(shell, places, draft, onDestination: slots == null ? null : fares.load),
      PlaceSearchScreens(
        shell,
        locations,
        draft,
        onTyping: slots == null ? null : fares.clear,
        onDestination: slots == null ? null : fares.load,
        onMap: device == null ? null : pickup.choose,
      ),
      fares,
    ];
  }

  /// One desk holds the money; each feature shows a part of it.
  List<ScreenFeature> _payments(ViewedTrip viewed) {
    final desk = shell.watch(RiderMoney(auth, dependencies.sessionApi));
    final journey = PaymentJourney(shell, desk, viewed);
    return [
      TripPaymentScreens(shell, desk, journey),
      TopUpScreens(shell, desk, journey),
      PaymentResultScreens(shell, desk, journey, interval: dependencies.paymentPollInterval),
      TransferScreens(shell, desk, journey),
      TipScreens(shell, desk, viewed),
    ];
  }
}
