import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/arabic_count.dart';
import '../../shared/yemen_time.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../../shell/report_chart_day.dart';
import 'report_selection.dart';

/// Where captains will be needed, on the original control 29.
final class ForecastScreens extends ScreenFeature {
  ForecastScreens(this.shell, this.selection);

  final ScreenShell shell;

  /// Null while reports are switched off.
  final ReportSelection? selection;

  bool get _allowed => selection?.may('getDemandForecast') == true;

  static const _forecastLevels = {'high': 'طلب مرتفع', 'balanced': 'طلب متوسط', 'low': 'طلب منخفض'};

  /// The three zones that need captains most, then the captains the peak needs.
  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('forecast-')) return null;
    final reporting = selection?.reporting;
    final f = _allowed ? reporting!.forecast : null, number = int.tryParse(key.split('-').last);
    if (key.startsWith('forecast-day-')) {
      return ReportChartDay(
        index: number!,
        label: original,
        days: [for (final d in f?.historicalDaily ?? const <DailyEarnings>[]) (DateTime.parse(d.day), d.trips)],
      );
    }
    final waiting = reporting?.overviewBusy('getDemandForecast') == true ? 'جارٍ التحميل' : 'غير متاح';
    final order = _forecastLevels.keys.toList();
    final zones = [...?f?.forecastZones]
      ..sort((a, b) {
        final level = order.indexOf(a.demand) - order.indexOf(b.demand);
        return level != 0
            ? level
            : a.peakAt != b.peakAt
            ? a.peakAt.compareTo(b.peakAt)
            : a.zoneName.compareTo(b.zoneName);
      });
    final zone = number != null && number < zones.length ? zones[number] : null;
    final board = reporting?.dashboard;
    return slotText(original, switch (key) {
      'forecast-scope' =>
        '${f != null && board?.cityId == f.cityId ? '${board!.cityName} • ' : ''}الساعات الـ12 القادمة',
      'forecast-title' => f == null ? 'رحلات آخر 7 أيام — غير متاح' : 'رحلات آخر 7 أيام',
      'forecast-captains' =>
        f == null
            ? waiting
            : f.recommendedCaptainCount == 0
            ? 'لا رحلات سابقة كافية للتوقع'
            : 'تحتاج الذروة إلى ${countedText(f.recommendedCaptainCount, 'كابتن')}',
      _ when f == null => key == 'forecast-name-0' ? waiting : '',
      _ when zone == null => '',
      _ when key.startsWith('forecast-name-') => zone.zoneName,
      _ =>
        f.recommendedCaptainCount == 0 ? 'لا توقع بعد' : '${_forecastLevels[zone.demand]} • ${yemenClock(zone.peakAt)}',
    });
  }

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 29) unawaited(_load(context));
  }

  @override
  bool? activate(BuildContext c, int screen, ScreenAction action) {
    if (selection == null || screen != 27 || action.target != 29) return null;
    _allowed ? shell.go(c, 29) : shell.notice(c, 'ليست لديك صلاحية عرض توقع الطلب');
    return true;
  }

  Future<void> _load(BuildContext c) async {
    if (!_allowed) return;
    final reporting = selection!.reporting;
    await reporting.loadForecast();
    final error = reporting.overviewError('getDemandForecast');
    if (error != null && shell.here(c)) shell.notice(c, error);
  }
}
