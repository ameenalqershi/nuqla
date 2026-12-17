import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'application/reporting_controller.dart';

/// Original control screens that show one detailed report each.
const reportKinds = {45: 'trips', 46: 'revenue', 71: 'captains', 72: 'riders', 73: 'payments'};
const reportNames = {
  'trips': 'تقرير الرحلات',
  'revenue': 'تقرير الإيرادات',
  'captains': 'تقرير الكباتن',
  'riders': 'تقرير العملاء',
  'payments': 'تقرير المدفوعات',
};
const reportPeriods = {1: 'آخر 24 ساعة', 7: 'آخر 7 أيام', 30: 'آخر 30 يومًا', 90: 'آخر 90 يومًا'};

String _percent(int basisPoints) {
  final value = (basisPoints / 100).toStringAsFixed(1);
  return '${value.endsWith('.0') ? value.substring(0, value.length - 2) : value}%';
}

String _signed(int value, String Function(int) show) =>
    value == 0 ? 'دون تغيير' : '${value > 0 ? '↑' : '↓'} ${show(value.abs())}';
String _minutes(int seconds) => '${(seconds / 60).toStringAsFixed(1)} دقيقة';
String _hour(DateTime at) => '${at.toLocal().hour.toString().padLeft(2, '0')}:00';

/// The figure for one original text slot; null while its report is not loaded.
/// An average of nothing is a dash, not zero.
String? reportText(String key, ReportingController r, String Function(Money) money) {
  if (key.startsWith('analytics-')) {
    final a = r.analytics;
    if (key == 'analytics-period') return 'آخر 7 أيام';
    if (a == null) return null;
    return switch (key) {
      'analytics-completion' => _percent(a.completionBasisPoints),
      'analytics-completion-change' => _signed(a.completionChangeBasisPoints, _percent),
      'analytics-wait' => a.averageWaitSeconds == 0 ? '—' : _minutes(a.averageWaitSeconds),
      'analytics-wait-change' => _signed(a.waitChangeSeconds, _minutes),
      'analytics-cancellation' => _percent(a.cancellationBasisPoints),
      'analytics-cancellation-change' => _signed(a.cancellationChangeBasisPoints, _percent),
      'analytics-rating' => a.satisfactionRating == 0 ? '—' : a.satisfactionRating.toStringAsFixed(2),
      'analytics-rating-scale' => a.satisfactionRating == 0 ? 'لا تقييمات بعد' : 'من 5',
      'analytics-peak' =>
        a.peakFrom == null ? 'لا رحلات في الفترة' : 'الذروة ${_hour(a.peakFrom!)} – ${_hour(a.peakTo!)}',
      _ => null,
    };
  }
  if (key.startsWith('report-trips-')) {
    final t = r.tripSummary;
    if (t == null) return null;
    return switch (key) {
      'report-trips-total' => '${t.totalTrips}',
      'report-trips-completed' => '${t.completedTrips} • ${_percent(t.completedBasisPoints)}',
      'report-trips-cancelled' => '${t.cancelledTrips} • ${_percent(t.cancelledBasisPoints)}',
      'report-trips-pickup' => t.averagePickupSeconds == 0 ? '—' : _minutes(t.averagePickupSeconds),
      'report-trips-fare' => t.averageFare.minorUnits == 0 ? '—' : money(t.averageFare),
      'report-trips-city' => t.topCityName ?? '—',
      _ => null,
    };
  }
  if (key.startsWith('report-revenue-')) {
    final v = r.revenueSummary;
    if (v == null) return null;
    return switch (key) {
      'report-revenue-gross' => money(v.grossRevenue),
      'report-revenue-commission' => money(v.commission),
      'report-revenue-captains' => money(v.captainPayable),
      'report-revenue-electronic' => _percent(v.electronicBasisPoints),
      'report-revenue-cash' => _percent(v.cashBasisPoints),
      'report-revenue-refunds' => money(v.refunds),
      _ => null,
    };
  }
  if (key.startsWith('report-captains-')) {
    final c = r.captainSummary;
    if (c == null) return null;
    final none = c.activeCaptains == 0;
    return switch (key) {
      'report-captains-active' => '${c.activeCaptains}',
      'report-captains-acceptance' => none ? '—' : _percent(c.averageAcceptanceBasisPoints),
      'report-captains-cancellation' => none ? '—' : _percent(c.averageCancellationBasisPoints),
      'report-captains-rating' => c.averageRating == 0 ? '—' : c.averageRating.toStringAsFixed(2),
      'report-captains-hours' =>
        c.averageOnlineMinutes == 0 ? '—' : '${(c.averageOnlineMinutes / 60).toStringAsFixed(1)} ساعة خلال الفترة',
      _ => null,
    };
  }
  if (key.startsWith('report-riders-')) {
    final c = r.riderSummary;
    if (c == null) return null;
    return switch (key) {
      'report-riders-active' => '${c.activeRiders}',
      'report-riders-new' => '${c.newRiders}',
      'report-riders-retention' => _percent(c.retentionBasisPoints),
      'report-riders-trips' => c.averageTrips.toStringAsFixed(1),
      'report-riders-complaints' => '${c.complaints}',
      _ => null,
    };
  }
  final p = r.paymentSummary;
  if (p == null) return null;
  return switch (key) {
    'report-payments-success' => _percent(p.successBasisPoints),
    'report-payments-pending' => '${p.pendingCount}',
    'report-payments-failed' => '${p.failedCount}',
    'report-payments-refunds' => money(p.refunds),
    'report-payments-mismatch' => '${p.reconciliationMismatchCount}',
    _ => null,
  };
}
