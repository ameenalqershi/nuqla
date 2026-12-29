import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/money_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../../shell/report_chart_day.dart';
import 'report_selection.dart';

/// Today's figures on the original control 1.
final class DashboardScreens extends ScreenFeature {
  DashboardScreens(this.shell, this.selection, {this.opensAlerts = false});

  final ScreenShell shell;

  /// Null while reports are switched off.
  final ReportSelection? selection;

  /// The alerts counted here are urgent support tickets; those open in support.
  final bool opensAlerts;

  /// Both chart screens use the same slots, so the one in front decides.
  bool _front = false;

  bool get _allowed => selection?.may('getDashboard') == true;

  List<(DateTime, int)> get _days => [
    if (_allowed)
      for (final d in selection!.reporting.dashboard?.daily ?? const <DailyEarnings>[])
        (DateTime.parse(d.day), d.trips),
  ];

  @override
  Widget? value(String key, Text original) {
    if (key == 'unavailable') {
      final text = _text(original.data) ?? '—';
      // Fewer trips or less revenue is no good news.
      return slotText(text.startsWith('↓') ? _warning(original) : original, text);
    }
    if (key == 'dashboard-chart-label')
      return slotText(original, _days.isEmpty ? 'الأداء — غير متاح' : 'رحلات آخر 7 أيام');
    if (!_front || !key.startsWith('chart-day-')) return null;
    return ReportChartDay(index: int.parse(key.split('-').last), days: _days, label: original);
  }

  static Text _warning(Text original) => Text(
    '',
    style: original.style?.copyWith(color: const Color(0xFFB8463E)),
    textDirection: original.textDirection,
    textAlign: original.textAlign,
    textHeightBehavior: original.textHeightBehavior,
  );

  // These exact existing text slots belong to control-01. Preserve original
  // geometry/typography and do not infer a count or render static samples.
  String? _text(String? slot) {
    final reporting = selection?.reporting;
    if (reporting == null || !_allowed) return null;
    final d = reporting.dashboard;
    if (slot == 'صنعاء • التحديث الآن') {
      if (reporting.overviewBusy('getDashboard')) return 'جارٍ تحميل البيانات';
      if (d == null) return 'اضغط للتحديث';
      final local = d.generatedAt.toLocal();
      return '${d.cityName} • ${local.hour.toString().padLeft(2, '0')}:${local.minute.toString().padLeft(2, '0')}';
    }
    if (d == null) return null;
    String trend(int? value) => value == null ? 'لا مقارنة بعد' : changeText(value);
    return switch (slot) {
      '1,284' => d.todayTrips.toString(),
      '↑ 14%' => trend(d.tripChangeBasisPoints),
      '1.8M' => moneyText(d.todayRevenue),
      '↑ 9%' => trend(d.revenueChangeBasisPoints),
      '386' => d.availableCaptains.toString(),
      'متصل الآن' => 'متاح الآن',
      '24' => d.pendingTrips.toString(),
      'تحتاج متابعة' => 'رحلات معلقة',
      '3 تنبيهات تحتاج إجراء' => switch (d.openAlerts) {
        0 => 'لا تنبيهات تحتاج إجراء',
        1 => 'تنبيه واحد يحتاج إجراء',
        2 => 'تنبيهان يحتاجان إجراء',
        final n when n % 100 >= 3 && n % 100 <= 10 => '$n تنبيهات تحتاج إجراء',
        final n => '$n تنبيهًا تحتاج إجراء',
      },
      '12 قيد المراجعة' => '${d.pendingCaptainReviews} قيد المراجعة',
      _ => null,
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => screen.number != 1 || !_allowed
      ? shown
      : [
          ...shown,
          const ScreenAction('design-dashboard-refresh', 'تحديث لوحة العمليات', Rect.fromLTWH(20, 98, 350, 14), null),
        ];

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 1 && _allowed ? selection!.reporting.loadDashboard() : null;

  @override
  void enter(BuildContext context, int screen) {
    _front = screen == 1;
    if (_front) _load(context);
  }

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (selection != null && opensAlerts && screen == 1 && action.target == 20) {
      shell.go(c, 19);
      return true;
    }
    if (action.id != 'design-dashboard-refresh') return null;
    await _load(c);
    // A failure has already said so; the same figures again must not look like a dead button.
    if (c.mounted && shell.here(c) && selection!.reporting.overviewError('getDashboard') == null)
      shell.notice(c, 'حُدّثت لوحة العمليات');
    return true;
  }

  Future<void> _load(BuildContext c) async {
    if (!_allowed || !c.mounted || ModalRoute.of(c)?.settings.name != '/screen/1') return;
    _front = true;
    final reporting = selection!.reporting;
    await reporting.loadDashboard();
    if (!c.mounted || ModalRoute.of(c)?.isCurrent != true || !_allowed) return;
    final error = reporting.overviewError('getDashboard');
    if (error != null) shell.notice(c, error);
  }
}
