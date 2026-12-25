import 'package:flutter/widgets.dart';
import '../../shell/screen_shell.dart';
import '../rider_cash_booking_controller.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../tracked_journey.dart';
import '../trip_text.dart';
import 'journey_recovery.dart';

/// Where the rider's current trip stands, and whether another may be started.
final class RiderJourney implements TrackedJourney {
  RiderJourney(this.shell, this.booking, {required bool recovers}) {
    recovery = JourneyRecovery(
      shell,
      required: () => recovers && booking?.recoveryRequired == true,
      recover: () => booking!.recover(),
      error: () => booking?.error,
      screen: () => screen,
    );
  }

  final ScreenShell shell;

  /// Null while cash trips are switched off.
  final RiderCashBookingController? booking;
  late final JourneyRecovery recovery;

  @override
  Trip? get trackedTrip => booking?.trip;

  @override
  bool get unresolved => booking?.unresolved == true || booking?.cancellationUnresolved == true;

  @override
  bool get busy => booking?.busy == true;

  /// The original screen of the current state.
  int? get screen => switch (booking?.trip?.status) {
    'searching' => 32,
    'assigned' || 'arriving' => 33,
    'arrived' => 34,
    'inProgress' => 36,
    'completed' => 9,
    'cancelled' || 'noShow' => 50,
    _ => null,
  };

  /// Opens the running trip instead of a second one. True when there was one.
  bool returnToRunning(BuildContext c) {
    final trip = booking?.trip;
    if (trip == null || endedTripStatuses.contains(trip.status)) return false;
    shell.notice(c, 'رحلتك الحالية لم تنته بعد. تحجز غيرها بعد انتهائها');
    if (screen case final next?) shell.go(c, next, replace: true);
    return true;
  }

  /// Whether a new trip may be prepared from here; explains why when not.
  Future<bool> mayStart(BuildContext c) async {
    if (!await recovery.clear(c) || !c.mounted) return false;
    if (booking?.unresolved == true || booking?.cancellationUnresolved == true) {
      shell.notice(c, 'تحقق من نتيجة الطلب السابق أولاً');
      return false;
    }
    return !returnToRunning(c);
  }

  /// Opens the screen of the new state. Screen 35 shows the start code of a
  /// trip whose captain arrived, so it stays in front during that state.
  bool follow(BuildContext c, int shown) {
    final next = screen;
    if (next == null || next == shown || shown == 35 && next == 34) return false;
    shell.go(c, next, replace: true);
    return true;
  }
}
