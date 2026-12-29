import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/money_text.dart';
import '../../shared/yemen_time.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../../trips/trip_text.dart';
import 'captain_shift.dart';

/// Trip offers on the original captain 1 and 2, refusing one on 52 and an
/// offer that ran out on 38.
final class OfferScreens extends ScreenFeature {
  OfferScreens(this.shell, this.shift);

  final ScreenShell shell;
  final CaptainShift shift;
  String? _rejectReason;
  Future<void>? _watching;

  static const _reasons = {
    'captain-52-local-2-None-20-120': 'distance_too_far',
    'captain-52-local-3-None-20-196': 'unavailable',
    'captain-52-local-4-None-20-272': 'other',
  };

  @override
  Widget? value(String key, Text original) => key == 'offer-gone'
      ? fittedText(original, 'ربما سبقك كابتن آخر أو انتهت مهلة القبول. ابق متاحًا لتلقي الطلبات الجديدة.')
      : key.startsWith('offer-')
      ? slotText(original, _text(key))
      : null;

  String _text(String key) {
    final d = shift.dispatch, o = d?.offer;
    if (key == 'offer-map') return 'خريطة غير حية';
    if (key == 'offer-title')
      return o == null
          ? 'العرض غير متاح'
          : d!.expired
          ? 'انتهت مهلة العرض'
          : 'طلب جديد';
    if (key == 'offer-unavailable') return 'العرض غير متاح';
    if (o == null) return '—';
    return switch (key) {
      'offer-earnings' => moneyText(o.estimatedEarnings),
      'offer-description' =>
        '${o.categoryName} • ${kilometersText(o.pickupDistanceMeters)} • ${minutesText(wholeMinutes(o.pickupEtaSeconds))}',
      'offer-pickup' => o.pickup.label,
      'offer-destination' => o.destination.label,
      'offer-expiry' => d!.expired ? 'انتهت المهلة' : 'صالح حتى ${yemenTime(o.expiresAt).toString().substring(11, 19)}',
      _ => '—',
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    final d = shift.dispatch;
    if (d == null) return shown;
    return switch (screen.number) {
      1 => [
        for (final a in shown)
          a.target == 2 ? ScreenAction(a.id, 'التحقق من الطلبات', a.rect, a.target, visible: a.visible) : a,
      ],
      2 when d.offer == null && !d.unresolved => const [],
      2 when d.unresolved => [
        for (final a in shown)
          if (d.pendingKind == 'accept' && a.target == 3) a,
      ],
      52 when d.unresolved => [
        for (final a in shown)
          if (a.target == 1) a,
      ],
      _ => shown,
    };
  }

  @override
  Set<int>? get pressScreens => const {1, 2, 38, 52, 53};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final d = shift.dispatch, t = action.target;
    if (d == null) return null;
    switch ((screen, t)) {
      case (53, 1):
        shell.go(c, 1, replace: true);
      case (1, 2):
        await _open(c);
      case (2, 3):
        await _respond(c, accept: true);
      case (2, 52):
        if (d.expired && !d.unresolved) {
          shell.go(c, 38, replace: true);
        } else if (d.offer != null && !d.unresolved) {
          _rejectReason = null;
          shell.go(c, 52);
        }
      case (52, 1):
        await _respond(c, accept: false);
      case (52, _):
        final reason = _reasons[action.id];
        if (d.unresolved || reason == null && t != null) return true;
        if (reason != null) _rejectReason = reason;
        return false;
      case (38, _):
        shell.restart(c, 1);
      case (2, _):
        shell.notice(c, 'اقبل الطلب أو ارفضه أولًا');
      default:
        return null;
    }
    return true;
  }

  bool get _waitsForOffers {
    final d = shift.dispatch, duty = shift.duty, gps = shift.gps;
    return d != null &&
        !d.busy &&
        !d.unresolved &&
        !d.recoveryRequired &&
        d.offer == null &&
        shift.tripScreen == null &&
        duty?.data?.availability == 'online' &&
        !duty!.busy &&
        !shift.changing &&
        !shift.loadingOffer &&
        (gps == null || gps.fresh);
  }

  /// Looks for an offer without being asked and opens it. An offer lives for
  /// seconds, so a captain who is online must not have to press for it, and one
  /// that is over must not hide the next.
  Future<void> watch(BuildContext c, int screen, bool Function() current) =>
      _watching ??= (screen == 2 ? _stillThere(c, current) : _watch(c, screen, current)).whenComplete(() => _watching = null);

  /// The rider may cancel, or the time run out, while the captain looks at the offer.
  Future<void> _stillThere(BuildContext c, bool Function() current) async {
    final d = shift.dispatch, shown = d?.offer;
    if (d == null || shown == null || d.busy || d.unresolved || !d.expired && await d.offerStands()) return;
    if (!c.mounted || !current() || d.busy || d.unresolved || d.offer?.id != shown.id) return;
    d.forgetOffer();
    shift.releaseOffer();
    shell.go(c, 38, replace: true);
  }

  Future<void> _watch(BuildContext c, int screen, bool Function() current) async {
    if (!_waitsForOffers) return;
    final d = shift.dispatch!;
    shift.loadingOffer = true;
    try {
      // The server withdraws an offer when the captain's position changes.
      await shift.holdForOffer();
      if (current() && !shift.changing) await d.loadOffer();
    } finally {
      shift.loadingOffer = false;
    }
    if (!c.mounted || !current() || shift.changing || d.offer == null || d.expired) return shift.releaseOffer();
    _rejectReason = null;
    unawaited(HapticFeedback.vibrate());
    shell.go(c, 2, replace: screen == 38);
  }

  Future<void> _open(BuildContext c) async {
    await _watching;
    if (!c.mounted) return;
    final d = shift.dispatch!;
    if (d.busy || !shell.here(c) || !await shift.recovery.clear(c)) return;
    final running = shift.tripScreen;
    if (running != null) {
      running == 1 ? shell.notice(c, 'الرحلة ألغيت') : shell.go(c, running);
      return;
    }
    if (d.unresolved) {
      shell.go(c, d.pendingKind == 'reject' ? 52 : 2);
      return;
    }
    if (shift.duty?.data == null) await shift.duty?.load();
    if (!shell.here(c)) return;
    if (shift.duty?.data?.availability != 'online') {
      shell.notice(c, 'تحقق من توفر الكابتن أولاً');
      return;
    }
    if (shift.gps != null && !await _locate(c)) return;
    shift.loadingOffer = true;
    final loaded = await d.loadOffer();
    shift.loadingOffer = false;
    if (!shell.here(c)) {
      shift.releaseOffer();
      return;
    }
    if (loaded && d.offer != null && !d.expired) {
      _rejectReason = null;
      shell.go(c, 2);
    } else {
      shift.releaseOffer();
      shell.notice(c, d.error ?? 'لا توجد عروض متاحة الآن');
    }
  }

  /// Offers depend on where the captain is, so a recent position is needed
  /// first and is then held still until the offer is answered.
  Future<bool> _locate(BuildContext c) async {
    final gps = shift.gps!;
    if (shift.loadingOffer) return false;
    shift.loadingOffer = true;
    try {
      if (!await gps.authorize() || !shell.here(c)) {
        if (shell.here(c)) shell.notice(c, gps.error ?? 'اسمح بالموقع الدقيق');
        return false;
      }
      if (!gps.fresh) {
        final sent = await gps.ensureFresh();
        if (shell.here(c)) {
          shell.notice(c, sent ? 'تم تحديث الموقع؛ تحقق من العروض مجددًا' : gps.error ?? 'تعذر تحديث الموقع');
        }
        return false;
      }
      await shift.holdForOffer();
      if (shell.here(c)) return true;
      shift.releaseOffer();
      return false;
    } finally {
      shift.loadingOffer = false;
    }
  }

  Future<void> _respond(BuildContext c, {required bool accept}) async {
    final d = shift.dispatch!;
    if (d.busy) return;
    if (d.unresolved && d.pendingKind != (accept ? 'accept' : 'reject')) {
      shell.notice(c, 'تحقق من نتيجة العملية السابقة أولاً');
      return;
    }
    if (!accept && _rejectReason == null && !d.unresolved) {
      shell.notice(c, 'اختر سبب الرفض');
      return;
    }
    if (d.expired && !d.unresolved) {
      shift.releaseOffer();
      shell.go(c, 38, replace: true);
      return;
    }
    final ok = d.unresolved
        ? await d.retry()
        : accept
        ? await d.accept()
        : await d.reject(_rejectReason!);
    if (!shell.here(c)) return;
    if (ok) {
      shift.releaseOffer();
      _rejectReason = null;
      if (d.error != null) shell.notice(c, d.error!);
      final next = shift.tripScreen;
      if (next != null && next != 1 && d.releaseTerminal() == false) {
        shift.duty?.invalidate();
        shell.go(c, next, replace: true);
      } else {
        d.releaseTerminal();
        shift.duty?.invalidate();
        if (accept && next == null) {
          // Still at work: without this the phone stops saying where it is, and no other request comes.
          unawaited(shift.duty?.load());
          shell.go(c, 38, replace: true);
        } else {
          shell.restart(c, 1);
        }
      }
    } else if (d.offer == null && !d.unresolved) {
      shift.releaseOffer();
      // The screen says what became of the offer.
      shell.go(c, 38, replace: true);
    } else {
      shell.notice(c, d.error ?? 'تعذر تأكيد العملية؛ أعد المحاولة');
    }
  }
}
