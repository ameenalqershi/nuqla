import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../geography/data/service_catalog.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/money_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../report_text.dart';
import '../../shell/report_chart_day.dart';
import 'report_export.dart';
import 'report_selection.dart';

/// The detailed reports on the original control 45, 46 and 71 to 73, the
/// analysis on 27, and the filter on 36.
final class ReportScreens extends ScreenFeature {
  ReportScreens(this.shell, this.catalog, {this.selection, this.export});

  final ScreenShell shell;
  final ServiceCatalog catalog;

  /// Both are null while reports are switched off.
  final ReportSelection? selection;
  final ReportExport? export;

  static const _everyCity = 'كل المدن المتاحة لك';

  @override
  Widget? value(String key, Text original) {
    final s = selection, reporting = s?.reporting;
    if (key.startsWith('chart-day-')) {
      return ReportChartDay(index: int.parse(key.split('-').last), days: _days, label: original);
    }
    if (key == 'chart-title') return slotText(original, _days.isEmpty ? 'الأداء — غير متاح' : 'رحلات آخر 7 أيام');
    if (key.startsWith('report-filter-')) {
      final shown = slotText(original, _filterText(key));
      // The original button text box is only as wide as its sample text.
      return key == 'report-filter-submit' ? FittedBox(fit: BoxFit.scaleDown, child: shown) : shown;
    }
    if (key == 'report-scope')
      return slotText(original, '${reportPeriods[s?.days ?? 30]!} • ${s?.city?.name ?? _everyCity}');
    final analytics = key.startsWith('analytics-');
    if (!analytics && !key.startsWith('report-') && !key.startsWith('chart-')) return null;
    if (reporting == null) return slotText(original, '—');
    final busy = analytics ? reporting.overviewBusy('getAnalyticsSummary') : reporting.detailBusy;
    return slotText(original, reportText(key, reporting, moneyText) ?? (busy ? '…' : '—'));
  }

  List<(DateTime, int)> get _days => [
    if (selection?.may('getAnalyticsSummary') == true)
      for (final m in selection!.reporting.analytics?.daily ?? const <Metric>[])
        (DateTime.parse(m.key), m.value.toInt()),
  ];

  String _filterText(String key) {
    final s = selection;
    return switch (key) {
      'report-filter-period' => reportPeriods[s?.days ?? 30]!,
      'report-filter-city' => s?.city?.name ?? _everyCity,
      'report-filter-category' => s?.exportKind == null || s!.exportKind == 'trips' ? 'كل الأنواع' : 'لا ينطبق على هذا التقرير',
      'report-filter-formats' => 'PDF • CSV',
      'report-filter-format' => s?.format?.toUpperCase() ?? 'عرض على الشاشة',
      _ when export?.running == true => 'جارٍ إنشاء الملف…',
      _ when s?.format != null => 'تصدير ${reportNames[s!.exportKind]?.split(' ').last ?? 'التقرير'}',
      _ => 'عرض التقرير',
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => screen.number != 36 || selection == null
      ? shown
      : [
          ...shown,
          const ScreenAction('control-36-report-period', 'اختيار الفترة', Rect.fromLTWH(20, 125, 350, 75), null),
          const ScreenAction('control-36-report-city', 'اختيار المدينة', Rect.fromLTWH(20, 216, 350, 75), null),
          const ScreenAction('control-36-report-format', 'اختيار الصيغة', Rect.fromLTWH(20, 398, 350, 75), null),
        ];

  @override
  void enter(BuildContext context, int screen) {
    if (selection == null) return;
    if (screen == 27) unawaited(_loadAnalytics(context));
    if (reportKinds.containsKey(screen)) unawaited(_load(context, screen));
  }

  Future<void> _loadAnalytics(BuildContext c) async {
    final reporting = selection!.reporting;
    await reporting.loadAnalytics();
    final error = reporting.overviewError('getAnalyticsSummary');
    if (error != null && shell.here(c)) shell.notice(c, error);
  }

  Future<void> _load(BuildContext c, int screen) async {
    final s = selection!;
    s.openReport = screen;
    await s.reporting.open(s.request(reportKinds[screen]!));
    if (shell.here(c) && s.reporting.detailError != null) shell.notice(c, s.reporting.detailError!);
  }

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final s = selection, t = action.target, kind = reportKinds[screen];
    if (s == null) return null;
    if (kind != null && t == 36) {
      s
        ..exportKind = kind
        ..format = null;
    }
    // Captain ratings are part of the captains report.
    if ((screen == 6 || screen == 7) && t == 27) {
      shell.go(c, 71);
      return true;
    }
    if (screen == 1 && (t == 22 || t == 27) || screen == 22 && reportKinds.containsKey(t) || kind != null && t == 36) {
      shell.go(c, t!);
      return true;
    }
    if (screen != 36 || t == null && !action.id.startsWith('control-36-report-')) return null;
    if (export!.running) {
      shell.notice(c, 'جارٍ إنشاء الملف. انتظر حتى يجهز ثم غيّر الاختيار.');
      return true;
    }
    switch (action.id) {
      case 'control-36-report-format':
        if (!await _chooseFormat(c, s)) return true;
      case 'control-36-report-period':
        final days = await chooseFrom(c, 'الفترة', [for (final e in reportPeriods.entries) (e.key, e.value)]);
        if (days != null) s.days = days;
      case 'control-36-report-city':
        if (!await _chooseCity(c, s)) return true;
      default:
        await _submit(c, s);
    }
    shell.changed();
    return true;
  }

  Future<void> _submit(BuildContext c, ReportSelection s) async {
    if (s.format != null) return export!.create(c);
    if (s.openReport == null) return;
    await _load(c, s.openReport!);
    if (shell.here(c) && s.reporting.detailError == null) Navigator.of(c).pop();
  }

  Future<bool> _chooseFormat(BuildContext c, ReportSelection s) async {
    if (!export!.allowed) {
      shell.notice(c, export!.refusal);
      return false;
    }
    final file = await chooseFrom(c, 'الصيغة', [
      if (s.openReport != null) ('', 'عرض على الشاشة'),
      ('pdf', 'ملف PDF للطباعة والمشاركة'),
      ('csv', 'ملف CSV يُفتح في Excel'),
    ]);
    if (file != null) s.format = file.isEmpty ? null : file;
    return true;
  }

  /// False when the screen or the session changed while the cities were read.
  Future<bool> _chooseCity(BuildContext c, ReportSelection s) async {
    final session = shell.auth.session;
    try {
      final cities = await catalog.cities();
      if (!shell.here(c) || !identical(session, shell.auth.session)) return false;
      final city = await chooseFrom<City?>(c, 'المدينة', [
        (const City(id: '', name: '', enabled: true), _everyCity),
        for (final v in cities) (v, v.name),
      ]);
      if (city != null) s.city = city.id.isEmpty ? null : city;
    } catch (_) {
      if (shell.here(c)) shell.notice(c, 'تعذر تحميل المدن. أعد المحاولة.');
    }
    return true;
  }
}
