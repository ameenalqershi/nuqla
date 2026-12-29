import 'dart:async';
import 'package:flutter/widgets.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../captains/captain_documents_controller.dart';
import '../../device_location/captain_location_publisher.dart';
import '../../shell/screen_shell.dart';
import '../../trips/presentation/journey_recovery.dart';
import '../../trips/tracked_journey.dart';
import '../captain_dispatch_controller.dart';
import '../../fleet/application/captain_duty_controller.dart';

/// What the captain's working day shares between its screens: availability,
/// the current offer or trip, and the location that both depend on.
final class CaptainShift implements TrackedJourney {
  CaptainShift(this.shell, {this.duty, this.dispatch, this.gps, this.documents, required bool recovers}) {
    recovery = JourneyRecovery(
      shell,
      required: () => recovers && dispatch?.recoveryRequired == true,
      recover: () => dispatch!.recover(),
      error: () => dispatch?.error,
      screen: () => tripScreen,
      beforeReturn: (c) {
        if (dispatch?.needsOriginalStartCode == true) {
          shell.notice(c, 'أعد إدخال رمز البدء الأصلي للتحقق من الطلب السابق');
        }
      },
    );
    shell.beforeRedraw(syncLocation);
  }

  final ScreenShell shell;

  /// All three are null while cash trips are switched off; [gps] is also null
  /// when this phone's location is not published.
  final CaptainDutyController? duty;
  final CaptainDispatchController? dispatch;
  final CaptainLocationPublisher? gps;
  late final JourneyRecovery recovery;

  /// The captain's papers; null where the app does not send them.
  final CaptainDocumentsController? documents;

  /// The account waits for the captain, not for the staff.
  bool get needsNewCopy => duty?.data?.status == 'pending' && documents?.needsNewCopy == true;

  /// True while availability is being changed; nothing else may change it.
  bool changing = false;

  /// The offer is being read, so the location it needs is not released yet.
  bool loadingOffer = false;
  bool _heldForOffer = false;

  /// The screen that was just opened because the server confirmed its state.
  int? confirmedEntry;

  @override
  Trip? get trackedTrip => dispatch?.trip;

  @override
  bool get unresolved => dispatch?.unresolved == true;

  @override
  bool get busy => dispatch?.busy == true;

  /// The original screen of the current trip.
  int? get tripScreen => switch (dispatch?.trip?.status) {
    'assigned' || 'arriving' => 3,
    'arrived' => dispatch?.pendingKind == 'start' ? 5 : 4,
    'inProgress' => 6,
    'completed' => 7,
    'cancelled' || 'noShow' => 1,
    _ => null,
  };

  /// The location is published only while work or a trip needs it.
  void syncLocation() {
    final gps = this.gps;
    if (gps == null) return;
    final trip = dispatch?.trip, state = duty?.data;
    final active = const ['assigned', 'arriving', 'arrived', 'inProgress'].contains(trip?.status);
    final working =
        state?.availability == 'online' || state?.availability == 'break' && state?.resumeMode == 'automatic';
    gps.require(active || trip == null && working);
    gps.setMeteredTrip(trip?.status == 'inProgress' ? trip?.id : null);
    // Expiration is bounded by the original server offer. Do not suppress
    // heartbeats indefinitely after the user abandons the offer screen.
    if (_heldForOffer && !loadingOffer && (dispatch?.offer == null || dispatch?.expired == true)) releaseOffer();
  }

  Future<void> holdForOffer() async {
    _heldForOffer = true;
    await gps?.hold();
  }

  void releaseOffer() {
    if (!_heldForOffer) return;
    _heldForOffer = false;
    gps?.release();
  }

  Future<void> loadDuty(BuildContext c, int screen) async {
    final duty = this.duty;
    if (duty == null || duty.busy || !await duty.load() || !shell.here(c)) return;
    // The app was closed while the captain was working: without a position the
    // server soon stops offering trips, although the screen says "online".
    if (duty.data?.availability == 'online') unawaited(gps?.authorize());
    if (duty.data?.status == 'pending') unawaited(documents?.load());
    final entry = switch (duty.data?.availability) {
      'offline' when screen != 47 => 21,
      'online' => 1,
      'break' => 43,
      _ => screen,
    };
    if (entry != screen) _enter(c, entry);
  }

  Future<void> setOnline(BuildContext c, bool online) async {
    // Only an approved account may work; the others are told why, and nothing is sent.
    final why = online ? captainNotApproved(duty?.data?.status) : null;
    if (why != null) {
      if (needsNewCopy) {
        shell
          ..go(c, 16)
          ..notice(c, 'إحدى وثائقك انتهت أو لم تُقبل. ارفع نسخة سارية لتعود إلى العمل');
      } else {
        shell.notice(c, why);
      }
      return;
    }
    await changeDuty(c, (duty) => duty.setOnline(online), needsLocation: online, entry: online ? 1 : 21);
  }

  /// Changes availability and opens the [entry] screen of the new state.
  Future<void> changeDuty(
    BuildContext c,
    Future<bool> Function(CaptainDutyController) change, {
    required bool needsLocation,
    required int entry,
  }) async {
    final duty = this.duty, gps = this.gps;
    if (duty == null || duty.busy || changing || !await recovery.clear(c)) return;
    changing = true;
    try {
      if (gps != null) {
        if (needsLocation && (!await gps.authorize() || !shell.here(c))) {
          if (shell.here(c)) shell.notice(c, gps.error ?? 'اسمح بالموقع الدقيق');
          return;
        }
        _heldForOffer = false;
        await gps.hold();
      }
      // GPS heartbeats change the server composite duty revision.
      if ((gps != null || duty.data == null) && !await duty.load()) {
        if (shell.here(c)) shell.notice(c, duty.error ?? 'تعذر تحميل الحالة');
        return;
      }
      if (!shell.here(c)) return;
      final changed = await change(duty);
      if (!shell.here(c)) return;
      changed ? _enter(c, entry) : shell.notice(c, duty.error ?? 'تعذر تغيير حالة التوفر');
    } finally {
      changing = false;
      syncLocation();
      gps?.release();
    }
  }

  void _enter(BuildContext c, int entry) {
    confirmedEntry = entry;
    shell.go(c, entry, replace: true);
  }
}

/// Why a captain whose account is in [status] cannot start work; null when it is approved or unknown.
String? captainNotApproved(String? status) => switch (status) {
  'pending' => 'حسابك قيد المراجعة. يمكنك بدء العمل بعد اعتماده',
  'rejected' => 'لم يُعتمد حسابك. تواصل مع الدعم لمعرفة السبب',
  'suspended' => 'حسابك موقوف. تواصل مع الدعم',
  _ => null,
};
