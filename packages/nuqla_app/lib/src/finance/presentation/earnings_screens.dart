import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/money_text.dart';
import '../../shared/yemen_time.dart';
import '../../shell/screen_feature.dart';
import '../../shell/slot_text.dart';
import '../cash_earnings_controller.dart';

/// What the captain earned in cash, on the original captain 8, which the
/// captain centre (53) opens too.
final class EarningsScreens extends ScreenFeature {
  const EarningsScreens(this._cashEarnings);

  /// Null while earnings are switched off.
  final CashEarningsController? _cashEarnings;

  @override
  Widget? value(String key, Text original) => key.startsWith('earnings-') ? slotText(original, _text(key)) : null;

  String _text(String key) {
    final controller = _cashEarnings;
    final data = controller?.data;
    if (key == 'earnings-period') {
      if (controller?.busy == true) return 'جارٍ تحميل الأرباح';
      if (data == null) return 'الأرباح غير متاحة';
      return '${yemenDay(data.from)} — ${yemenDay(data.to.subtract(const Duration(microseconds: 1)))}';
    }
    if (data == null) return key == 'earnings-net' ? 'غير متاح' : '';
    if (key.startsWith('earnings-day-')) {
      final index = int.tryParse(key.split('-').last);
      final days = controller!.chartDays;
      return index != null && index >= 0 && index < days.length ? days[index].day.substring(8) : '';
    }
    return switch (key) {
      'earnings-net' => moneyText(data.net),
      'earnings-net-change' =>
        data.netChangeBasisPoints == null ? 'صافي بعد العمولة' : changeText(data.netChangeBasisPoints!),
      'earnings-trips' => data.trips.toString(),
      'earnings-trips-change' =>
        data.tripsChangeBasisPoints == null ? 'رحلات محصلة' : changeText(data.tripsChangeBasisPoints!),
      'earnings-hours' => '${data.onlineMinutes ~/ 60}:${(data.onlineMinutes % 60).toString().padLeft(2, '0')}',
      'earnings-hours-period' => 'الوقت المرصود',
      'earnings-chart-title' => 'صافي آخر 7 أيام',
      _ => '',
    };
  }

  @override
  double? metric(String key) {
    final index = key.startsWith('earnings-bar-') ? int.tryParse(key.split('-').last) : null;
    return index == null ? null : _cashEarnings?.chartRatio(index);
  }

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 8 ? _cashEarnings?.load() : null;

  @override
  void enter(BuildContext context, int screen) => screen == 8 ? _cashEarnings?.load() : _cashEarnings?.reset();

  @override
  void resume(BuildContext context, int screen) {
    if (screen == 8) _cashEarnings?.load();
  }

  @override
  Set<int>? get pressScreens => const {53};

  @override
  bool? activate(BuildContext c, int screen, ScreenAction action) =>
      screen == 53 && action.target == 8 && _cashEarnings != null ? false : null;
}
