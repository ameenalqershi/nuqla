import 'dart:async';
import 'package:flutter/material.dart';
import '../../shell/screen_shell.dart';
import '../../trips/viewed_trip.dart';
import '../money_desk.dart';

/// Where a rider's payment leads: waiting, done, failed, or back home. A
/// top-up and the fare of a finished trip share the same way.
final class PaymentJourney {
  PaymentJourney(this.shell, this.desk, this.trip);

  final ScreenShell shell;
  final RiderMoney desk;

  /// The finished trip that is open: paid from here, or given a tip.
  final ViewedTrip trip;

  void home(BuildContext c) {
    desk.unwatch();
    final navigator = Navigator.of(c);
    final trip = desk.payment?.kind == 'fare';
    navigator.popUntil((r) => r.isFirst || r.settings.name == (trip ? '/screen/9' : '/screen/7'));
    // After a fare the trip stays underneath, so going back from the wallet returns to it.
    if (trip) {
      navigator.pushNamed('/screen/7');
    } else {
      navigator.pushReplacementNamed('/screen/7');
    }
  }

  void finish(BuildContext c) {
    final done = desk.payment?.status == 'succeeded';
    if (done && desk.payment?.kind == 'fare') unawaited(trip.settled());
    Navigator.of(c).pushReplacementNamed('/screen/${done ? 44 : 43}');
  }

  Future<bool> start(BuildContext c, bool sent) async {
    if (!c.mounted || !shell.here(c)) return true;
    if (!sent) {
      shell.notice(c, desk.error ?? 'تعذر بدء الدفع');
      return true;
    }
    if (desk.payment?.status == 'pending') {
      Navigator.of(c).pushReplacementNamed('/screen/45');
    } else {
      finish(c);
    }
    return true;
  }
}
