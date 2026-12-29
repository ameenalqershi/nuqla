import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/money_text.dart';
import '../../shell/screen_shell.dart';
import '../operator_cancellation_controller.dart';
import '../trip_history_controller.dart';

/// Staff cancel a trip in two steps on the original control 40: the reason
/// brings the fee, and the same button then confirms it.
final class OperatorCancellation {
  OperatorCancellation(this.shell, this.trips, this.controller);

  final ScreenShell shell;
  final TripHistoryController trips;
  final OperatorCancellationController controller;

  /// A fee was quoted, or is being asked for, and waits for its answer.
  bool get open => controller.busy || controller.quoteFor(trips.selected) != null;

  String stateText(Trip? t) {
    final x = controller, quote = x.quoteFor(t);
    if (!x.eligible(t)) return 'الإجراء غير متاح';
    if (quote == null) return x.busy ? 'جارٍ التحقق' : 'يتطلب سبباً';
    return '${x.reasons[quote.reasonCode]} • ${quote.fee.minorUnits == 0 ? 'دون رسوم' : 'الرسوم ${moneyText(quote.fee)}'}';
  }

  String proceedText(Trip? t) {
    final x = controller;
    if (x.quoteFor(t) == null) return 'متابعة الإجراء';
    return x.busy
        ? 'جارٍ التحقق'
        : x.unresolvedFor(t)
        ? 'إعادة المحاولة'
        : 'تأكيد الإلغاء';
  }

  Future<void> choose(BuildContext c, Trip t) async {
    final x = controller;
    if (!x.canQuote(t) || !shell.here(c)) return;
    final size = MediaQuery.sizeOf(c);
    final reason = await showMenu<String>(
      context: c,
      position: RelativeRect.fromLTRB(size.width * .1, size.height * .35, size.width * .1, 0),
      items: [for (final e in x.reasons.entries) PopupMenuItem<String>(value: e.key, child: Text(e.value))],
    );
    if (reason == null || !shell.here(c) || trips.selected?.version != t.version) return;
    if (!await x.quote(t, reason) && shell.here(c)) {
      shell.notice(c, x.error ?? 'تعذر حساب الإلغاء');
      await trips.refreshSelected();
    }
  }

  Future<void> confirm(BuildContext c, Trip t) async {
    final x = controller;
    if (!x.canConfirm(t) || !shell.here(c)) return;
    final done = await x.confirm(t);
    if (!shell.here(c)) return;
    if (done) {
      shell.notice(c, 'أُلغيت الرحلة');
      Navigator.of(c).popUntil((route) => route.settings.name == '/screen/3' || route.isFirst);
      return;
    }
    shell.notice(c, x.error ?? 'تعذر إلغاء الرحلة');
    if (!x.unresolvedFor(t)) await trips.refreshSelected();
  }
}
