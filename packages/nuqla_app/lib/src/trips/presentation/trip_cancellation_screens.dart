import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/money_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../rider_cash_booking_controller.dart';
import '../viewed_trip.dart';
import 'rider_journey.dart';

/// Cancelling a trip on the original rider 38, and its result on 50.
final class TripCancellationScreens extends ScreenFeature {
  TripCancellationScreens(this.shell, this.journey, this.viewed, {Map<String, String> reasons = const {}})
    : reasons = _usable(reasons) ? reasons : const {};

  final ScreenShell shell;
  final RiderJourney journey;
  final ViewedTrip viewed;
  final Map<String, String> reasons;

  static bool _usable(Map<String, String> reasons) =>
      reasons.length <= 32 &&
      reasons.entries.every(
        (e) => e.key.isNotEmpty && e.key.length <= 128 && e.key.trim() == e.key && e.value.trim().isNotEmpty,
      );

  /// Whether the running trip may be cancelled from its own screens.
  bool get available => journey.booking?.canRequestCancellation == true && reasons.isNotEmpty;

  @override
  Widget? value(String key, Text original) {
    final status = viewed.trip?.status;
    return switch (key) {
      'trip-cancel-reason' => _reason(original),
      'trip-cancel-fee' => slotText(original, _fee()),
      'trip-cancel-title' => slotText(original, switch (status) {
        'noShow' => 'بلاغ عدم حضور',
        'cancelled' => 'ألغيت الرحلة',
        _ => 'الإلغاء غير مؤكد',
      }),
      'trip-cancel-info' => slotText(original, switch (status) {
        'noShow' => 'أُنهي الحجز بناءً على بلاغ؛ دون رسوم',
        'cancelled' => 'تم إلغاء الحجز',
        _ => 'تعذر التحقق من الإلغاء',
      }),
      _ => null,
    };
  }

  String _fee() {
    final booking = journey.booking;
    if (booking?.busy == true) return 'جارٍ التحقق من الرسوم';
    final quote = booking?.cancellation;
    if (quote == null) return booking?.error ?? 'اختر السبب للتحقق';
    if (booking?.cancellationUnresolved == true) return 'نتيجة الإلغاء قيد التحقق';
    if (!quote.canCancel) return 'الإلغاء غير مسموح';
    if (booking?.canConfirmCancellation != true) return 'انتهت صلاحية العرض';
    return moneyText(quote.fee);
  }

  /// What still stands between the rider and the cancellation.
  String _missing(RiderCashBookingController booking) {
    final quote = booking.cancellation;
    if (booking.busy) return 'انتظر حتى تظهر رسوم الإلغاء';
    if (quote == null) return booking.error ?? 'اختر سبب الإلغاء أولًا';
    if (!quote.canCancel) return 'لا يمكن إلغاء الرحلة الآن';
    return 'انتهت صلاحية الرسوم. اختر السبب مرة أخرى';
  }

  Widget _reason(Text original) {
    final booking = journey.booking, quote = booking?.cancellation;
    final label = quote != null
        ? reasons[quote.reasonCode] ?? 'سبب غير متاح'
        : reasons.isEmpty
        ? 'الأسباب غير مهيأة'
        : 'اختر السبب';
    return PopupMenuButton<String>(
      key: const ValueKey('design-field-cancellation-reason'),
      tooltip: 'سبب الإلغاء',
      enabled: available && booking?.busy == false && booking?.cancellationUnresolved == false,
      padding: EdgeInsets.zero,
      onSelected: (reason) {
        if (!shell.disposed && reasons.containsKey(reason)) booking?.quoteCancellation(reason);
      },
      itemBuilder: (_) => [for (final e in reasons.entries) PopupMenuItem<String>(value: e.key, child: Text(e.value))],
      child: slotText(original, label),
    );
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) =>
      screen.number != 38 || journey.booking?.cancellationUnresolved != true
      ? shown
      : [
          for (final a in shown)
            if (a.target == 50) a,
        ];

  @override
  Set<int>? get pressScreens => const {38};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final booking = journey.booking, t = action.target;
    if (booking == null || screen != 38) return null;
    if (t == null && !booking.cancellationUnresolved) {
      booking.resetCancellation();
      return false;
    }
    if (t != 50) return true;
    if (!booking.cancellationUnresolved && !booking.canConfirmCancellation) {
      shell.notice(c, _missing(booking));
      return true;
    }
    final answered = await booking.cancel();
    if (!shell.here(c)) return true;
    if (answered && booking.trip?.status == 'cancelled') {
      shell.go(c, 50, replace: true);
    } else if (answered && !booking.cancellationUnresolved && !booking.canRequestCancellation) {
      if (journey.screen case final next?) shell.go(c, next, replace: true);
    } else {
      shell.notice(c, booking.error ?? 'تعذر تأكيد الإلغاء');
    }
    return true;
  }
}
