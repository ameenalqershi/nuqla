import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/money_text.dart';
import '../../shared/numbers.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../../trips/presentation/rating_screens.dart';
import '../../trips/presentation/trip_tracking_screens.dart';
import '../../trips/trip_recovery.dart' show tripDue;
import '../../trips/trip_text.dart';
import '../captain_dispatch_controller.dart';
import 'captain_shift.dart';

/// The captain's running trip on the original 3 to 7, and reporting a customer
/// who did not come on 31.
final class CaptainTripScreens extends ScreenFeature {
  CaptainTripScreens(
    this.shell,
    this.shift, {
    required this.ratings,
    this.tracking,
    this.money,
    this.callText,
    this.reportsNoShow = false,
  });

  final ScreenShell shell;
  final CaptainShift shift;
  final RatingScreens ratings;
  final TripTrackingScreens? tracking;

  /// Commission and net of the trip; null while they are not read.
  final String Function(String key, String? tripId)? money;

  /// What the call button says; null while safety is switched off.
  final String Function()? callText;
  final bool reportsNoShow;

  static const _screens = [3, 4, 5, 6, 7];
  static const _noShowButton = 'captain-04-fig-32:2698';

  @override
  Widget? value(String key, Text original) {
    final d = shift.dispatch;
    if (key == 'trip-start-input') {
      return shell.input(
        key,
        original,
        secret: true,
        digits: true,
        length: 6,
        hint: '••••••',
        keyboard: TextInputType.number,
        autofocus: true,
        // A scheduled read must not close the keyboard while the code is typed.
        enabled:
            d?.trip?.status == 'arrived' &&
            (d?.unresolved == false || d?.needsOriginalStartCode == true),
      );
    }
    if (key.startsWith('no-show-')) {
      return slotText(original, switch (key) {
        'no-show-title' => 'بلاغ عدم حضور الراكب',
        'no-show-wait' => 'تُراجع مدة انتظارك',
        'no-show-reason' => 'بلاغ الكابتن',
        'no-show-fee' => 'دون رسوم',
        'no-show-confirm' =>
          d?.busy == true
              ? 'جارٍ التحقق'
              : d?.unresolved == true
              ? 'إعادة المحاولة'
              : 'تأكيد البلاغ',
        _ => 'غير متاح',
      });
    }
    if (!key.startsWith('captain-trip-')) return null;
    final text = _text(key);
    return key == 'captain-trip-map' && tracking != null
        ? tracking!.describe(original, text)
        : slotText(original, text);
  }

  static String _waitedText(Trip trip) {
    final since = trip.arrivedAt;
    if (since == null || trip.status != 'arrived') return 'مدة الانتظار غير متاحة';
    return 'وقت الانتظار ${minutesText(appClock.now().difference(since).inMinutes)}';
  }

  String _text(String key) {
    final d = shift.dispatch, trip = d?.trip;
    if (key == 'captain-trip-map')
      return shift.gps?.error != null ? 'الموقع غير متاح' : shift.gps?.backgroundNotice ?? 'خريطة غير حية';
    if (key == 'captain-trip-title')
      return trip == null
          ? 'الرحلة غير متاحة'
          : d!.stale
          ? 'تعذر تحديث الرحلة'
          : switch (trip.status) {
              'assigned' || 'arriving' => 'اتجه إلى نقطة الالتقاء',
              'arrived' => 'وصلت إلى نقطة الالتقاء',
              'inProgress' => 'اتجه إلى الوجهة',
              'completed' => 'تمت الرحلة بنجاح',
              'cancelled' => 'ألغيت الرحلة',
              'noShow' => 'بلاغ عدم حضور',
              _ => 'غير متاح',
            };
    if (key == 'captain-trip-commission' || key == 'captain-trip-net')
      return money == null ? 'غير متاح' : money!(key, trip?.id);
    if (trip == null) return '—';
    return switch (key) {
      'captain-trip-rider' => trip.rider.displayName,
      'captain-trip-pickup' => trip.pickup.label,
      'captain-trip-destination' => trip.destination.label,
      'captain-trip-eta' =>
        tracking != null
            ? (tracking!.distanceAndEta ?? 'المسار غير متاح')
            : trip.pickupEtaSeconds == null
            ? 'وقت الوصول غير متاح'
            : minutesText(wholeMinutes(trip.pickupEtaSeconds!)),
      'captain-trip-unavailable' => callText?.call() ?? 'الاتصال غير متاح',
      'captain-trip-wait' => _waitedText(trip),
      'captain-trip-remaining' => tracking?.distanceAndEta ?? 'المسار غير متاح',
      'captain-trip-fare' => trip.finalFare == null ? '—' : moneyText(tripDue(trip)),
      'captain-trip-payment' =>
        trip.discount == null
            ? trip.paymentMethod.label
            : '${trip.paymentMethod.label} • خصم ${plainNumber(trip.discount!.minorUnits, 2)} على نقلة',
      'captain-trip-measurement' => measuredText(trip),
      'captain-trip-state' => switch (trip.status) {
        'assigned' || 'arriving' => 'في الطريق',
        'arrived' => 'انتظار',
        'inProgress' => 'رحلة جارية',
        'completed' => 'مكتملة',
        _ => 'غير متاح',
      },
      _ => '—',
    };
  }

  /// Nobody came: only after arriving, and never beside another open command.
  bool _mayReportNoShow(CaptainDispatchController d) =>
      reportsNoShow && d.trip?.status == 'arrived' && (!d.unresolved || !d.busy && d.pendingKind == 'noShow');

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    final d = shift.dispatch;
    if (d == null) return shown;
    if (screen.number == 31) {
      return [
        for (final a in shown)
          if (a.target == null ? !d.unresolved : _mayReportNoShow(d)) a,
      ];
    }
    if (!_screens.contains(screen.number)) return shown;
    if (d.trip == null) return const [];
    return [
      for (final a in shown)
        if (a.id != _noShowButton || _mayReportNoShow(d)) a,
    ];
  }

  @override
  void enter(BuildContext context, int screen) {
    final gps = shift.gps;
    if (gps != null && const [3, 4, 5, 6].contains(screen) && shift.dispatch?.trip != null && !gps.authorized) {
      unawaited(gps.authorize());
    }
    if (screen == 4) _wrongCodes = 0;
    if (screen == 5 && shift.dispatch?.pendingKind != 'start') shell.field('trip-start-input').clear();
  }

  @override
  Set<int>? get pressScreens => const {3, 4, 5, 6, 7, 31, 42};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final d = shift.dispatch, t = action.target;
    if (screen == 42 && t != 17) {
      Navigator.of(c).pop();
      return true;
    }
    if (d == null || screen != 31 && !_screens.contains(screen)) return null;
    final arrived = d.trip?.status == 'arrived';
    switch ((screen, t)) {
      case (3, 4):
        await _command(c, 'arrive');
      case (4, 31) when _mayReportNoShow(d):
        shell.go(c, 31);
      case (31, null) when !d.unresolved:
        return false;
      case (31, _):
        if (t == 1 && reportsNoShow && arrived) await _command(c, 'noShow');
      case (4, 5) when arrived && !d.unresolved:
        shell.go(c, 5, replace: true);
      case (5, 6):
        await _command(c, 'start');
      case (5, null) when !d.unresolved:
        shell.field('trip-start-input').clear();
        shell.go(c, 4, replace: true);
      case (6, 7):
        await _command(c, 'complete');
      case (7, 28):
        await _command(c, 'cash');
      case (_, null):
        shell.notice(c, screen == 7 ? 'أكّد استلام الأجرة أولًا' : 'الرحلة جارية. أكملها لتعود إلى بقية الشاشات');
      default:
        shell.notice(c, 'هذا الإجراء غير متاح');
    }
    return true;
  }

  bool _sending = false;

  /// Wrong start codes in a row on this trip.
  int _wrongCodes = 0;

  /// The first wrong code is said on the spot; from the second on, the original 42 offers help.
  bool _codeRefused(BuildContext c, CaptainDispatchController d) {
    if (d.trip?.status != 'arrived' || d.error?.contains('رمز') != true || ++_wrongCodes < 2) return false;
    shell.go(c, 42);
    return true;
  }

  /// One press is one command: a second press while the first is on its way is ignored.
  /// A press during a scheduled read of the trip waits for it and is then sent.
  Future<void> _command(BuildContext c, String action) async {
    if (_sending) return;
    _sending = true;
    try {
      await _idle();
      if (c.mounted && shell.here(c)) await _send(c, action);
    } finally {
      _sending = false;
    }
  }

  Future<void> _idle() => shell.whenIdle(shift.dispatch!, () => shift.dispatch!.busy);

  Future<void> _send(BuildContext c, String action) async {
    final d = shift.dispatch!;
    final code = action == 'start' ? shell.text('trip-start-input') : null;
    if (code != null && (!d.unresolved || d.needsOriginalStartCode) && !RegExp(r'^[0-9]{6}$').hasMatch(code)) {
      shell.notice(c, 'أدخل رمز الرحلة المكوّن من ستة أرقام');
      return;
    }
    if (d.unresolved && d.pendingKind != action) {
      shell.notice(c, 'تحقق من نتيجة العملية السابقة أولاً');
      return;
    }
    if (shift.gps != null && action != 'cash' && !d.unresolved && !await _locate(c)) return;
    // Another read may have started while the position was found.
    await _idle();
    if (!c.mounted || !shell.here(c)) return;
    final done = d.unresolved && !d.needsOriginalStartCode ? await d.retry() : await d.transition(action, code: code);
    if (!shell.here(c)) return;
    if (!done) {
      if (action == 'start' && (!d.unresolved || d.needsOriginalStartCode)) shell.field('trip-start-input').clear();
      if (action != 'start' || !_codeRefused(c, d)) shell.notice(c, d.error ?? 'تعذر تأكيد العملية');
      return;
    }
    shell.field('trip-start-input').clear();
    action == 'cash' && d.cashConfirmed ? _finishCash(c, d) : _continue(c, d, action);
  }

  /// A command of the trip is only accepted from a recent position.
  Future<bool> _locate(BuildContext c) async {
    final gps = shift.gps!;
    if (!await gps.authorize() || !shell.here(c)) {
      if (shell.here(c)) shell.notice(c, gps.error ?? 'اسمح بالموقع الدقيق');
      return false;
    }
    if (!await gps.ensureFresh() || !shell.here(c)) {
      if (shell.here(c)) shell.notice(c, gps.error ?? 'يلزم موقع GPS حديث');
      return false;
    }
    return true;
  }

  void _finishCash(BuildContext c, CaptainDispatchController d) {
    final rated = ratings.open(c, d.trip);
    d.finishConfirmed();
    shift.duty?.invalidate();
    shell.notice(c, d.error ?? 'تم تأكيد استلام الأجرة');
    shell.restart(c, rated ? 28 : 1);
  }

  void _continue(BuildContext c, CaptainDispatchController d, String action) {
    if (d.error != null) shell.notice(c, d.error!);
    if (d.trip == null && !d.unresolved) {
      tracking?.clear();
      shift.duty?.invalidate();
      shell.restart(c, 1);
      return;
    }
    if (d.releaseTerminal()) {
      shift.duty?.invalidate();
      if (action == 'noShow') {
        shell.notice(c, 'تم إنهاء الرحلة دون رسوم وفق البلاغ المسجل');
        shell.restart(c, 1);
      } else {
        shell.go(c, 1, replace: true);
      }
      return;
    }
    final next = shift.tripScreen;
    // A definitive rejected code leaves the user on the original code
    // field, ready for another explicitly confirmed attempt.
    if (next == null || action == 'start' && next == 4 && d.error != null) {
      _codeRefused(c, d);
      return;
    }
    shell.go(c, next, replace: true);
  }

  /// One scheduled read of the running trip.
  Future<void> poll(BuildContext c, int screen, bool Function() current) async {
    final d = shift.dispatch;
    if (d == null ||
        d.trip == null && !d.assignmentReconciliationRequired ||
        d.busy ||
        d.unresolved ||
        d.recoveryRequired)
      return;
    if (current() && _follow(c, d, screen)) return;
    final refreshed = await d.refreshTrip();
    if (!current() || !c.mounted) return;
    if (!refreshed) {
      tracking?.clear();
      shell.redraw();
    } else if (d.trip == null) {
      tracking?.clear();
      shift.duty?.invalidate();
      shell.field('trip-start-input').clear();
      shell.notice(c, d.error ?? 'تم تحديث الرحلات المسندة');
      shell.restart(c, 1);
    } else if (!_follow(c, d, screen)) {
      await tracking?.load(c, screen);
    }
  }

  /// Opens the screen of the new state; true when the shown one was left.
  bool _follow(BuildContext c, CaptainDispatchController d, int shown) {
    final trip = d.trip;
    if (trip == null) return false;
    final settled = trip.status == 'completed' && trip.paymentStatus != 'pending';
    if (settled || trip.status == 'cancelled' || trip.status == 'noShow') {
      final rated = ratings.open(c, trip);
      if (!d.releaseTerminal()) return false;
      if (settled && trip.paymentMethod.kind != 'cash') {
        shell.notice(c, 'دفع العميل أجرة الرحلة إلكترونيًا. لا تستلم منه نقدًا');
      }
      shell.field('trip-start-input').clear();
      shift.duty?.invalidate();
      rated ? shell.restart(c, 28) : shell.go(c, 1, replace: true);
      return true;
    }
    final next = shift.tripScreen;
    if (next == null || next == shown || shown == 5 && next == 4) return false;
    shell.go(c, next, replace: true);
    return true;
  }
}
