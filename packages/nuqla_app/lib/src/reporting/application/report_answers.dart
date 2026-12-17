import 'package:flutter/foundation.dart' show setEquals;
import 'package:nuqla_api_client/nuqla_api_client.dart';

// Every answer is checked against its question and copied before it is kept,
// so a wrong or changed list never reaches a screen.

ReportRequest reportRequest(ReportRequest r, [String? format]) => ReportRequest(
  kind: r.kind,
  from: r.from,
  to: r.to,
  cityId: r.cityId,
  zoneId: r.zoneId,
  categoryId: r.categoryId,
  paymentMethodId: r.paymentMethodId,
  status: r.status,
  exportFormat: format,
);

bool _invalidRange(DateTime? from, DateTime? to) =>
    (from == null) != (to == null) || from != null && !from.isBefore(to!);

void checkDateRange(DateTime? from, DateTime? to) {
  if (_invalidRange(from, to)) throw const FormatException('Invalid date range');
}

OperationsDashboard checkedDashboard(OperationsDashboard value, DateTime latest) {
  if (value.generatedAt.isAfter(latest)) throw const FormatException('Future dashboard');
  return OperationsDashboard(
    cityId: value.cityId,
    cityName: value.cityName,
    generatedAt: value.generatedAt,
    todayTrips: value.todayTrips,
    tripChangeBasisPoints: value.tripChangeBasisPoints,
    todayRevenue: value.todayRevenue,
    revenueChangeBasisPoints: value.revenueChangeBasisPoints,
    availableCaptains: value.availableCaptains,
    pendingTrips: value.pendingTrips,
    openAlerts: value.openAlerts,
    pendingCaptainReviews: value.pendingCaptainReviews,
    daily: List.unmodifiable(value.daily),
  );
}

AnalyticsSummary checkedAnalytics(AnalyticsSummary value) {
  if (_invalidRange(value.peakFrom, value.peakTo)) throw const FormatException('Invalid peak range');
  return AnalyticsSummary(
    completionBasisPoints: value.completionBasisPoints,
    completionChangeBasisPoints: value.completionChangeBasisPoints,
    averageWaitSeconds: value.averageWaitSeconds,
    waitChangeSeconds: value.waitChangeSeconds,
    cancellationBasisPoints: value.cancellationBasisPoints,
    cancellationChangeBasisPoints: value.cancellationChangeBasisPoints,
    satisfactionRating: value.satisfactionRating,
    daily: List.unmodifiable(value.daily),
    peakFrom: value.peakFrom,
    peakTo: value.peakTo,
  );
}

DemandForecast checkedForecast(DemandForecast value, {required String? cityId, required DateTime latest}) {
  if (cityId != null && value.cityId.toLowerCase() != cityId.toLowerCase() ||
      value.generatedAt.isAfter(latest) ||
      _invalidRange(value.peakFrom, value.peakTo)) {
    throw const FormatException('Mismatched forecast');
  }
  final zones = value.zones.map((z) => z.zoneId.toLowerCase()).toSet();
  final forecasts = value.forecastZones.map((z) => z.zoneId.toLowerCase()).toSet();
  if (zones.length != value.zones.length ||
      forecasts.length != value.forecastZones.length ||
      !setEquals(zones, forecasts)) {
    throw const FormatException('Mismatched forecast zones');
  }
  return DemandForecast(
    cityId: value.cityId,
    zones: List.unmodifiable(value.zones),
    peakFrom: value.peakFrom,
    peakTo: value.peakTo,
    recommendedCaptainCount: value.recommendedCaptainCount,
    generatedAt: value.generatedAt,
    forecastZones: List.unmodifiable(value.forecastZones),
    historicalDaily: List.unmodifiable(value.historicalDaily),
  );
}

/// The next page must continue [known] without a gap backwards, a repeated
/// event, or a cursor that was already used.
List<LiveEvent> checkedEvents(List<LiveEvent> known, LiveEventPage page, Set<String> usedCursors, DateTime latest) {
  final ids = known.map((e) => e.eventId.toLowerCase()).toSet();
  var last = known.isEmpty ? 0 : known.last.sequence;
  if (_invalidPage(page.items.length, page.nextCursor, usedCursors)) throw const FormatException('Invalid event page');
  for (final event in page.items) {
    if (event.sequence <= last ||
        !ids.add(event.eventId.toLowerCase()) ||
        event.version < 1 ||
        event.occurredAt.isAfter(latest)) {
      throw const FormatException('Invalid event sequence');
    }
    last = event.sequence;
  }
  return List.unmodifiable([...known, ...page.items]);
}

const reportPageSize = 25;
bool _invalidPage(int count, String? next, Set<String> usedCursors) =>
    count > reportPageSize || next != null && (next.isEmpty || count == 0 || usedCursors.contains(next));

List<ReportRow> checkedRows(List<ReportRow> known, ReportRowPage page, Set<String> usedCursors) {
  final ids = known.map((r) => r.id.toLowerCase()).toSet();
  if (_invalidPage(page.items.length, page.nextCursor, usedCursors) ||
      page.items.any((r) => !ids.add(r.id.toLowerCase()))) {
    throw const FormatException('Invalid report page');
  }
  return List.unmodifiable([
    ...known,
    for (final r in page.items) ReportRow(id: r.id, label: r.label, metrics: List.unmodifiable(r.metrics)),
  ]);
}

ReportSummary checkedSummary(ReportSummary result, ReportRequest asked) {
  if (result.kind != asked.kind || !result.from.isAtSameMomentAs(asked.from) || !result.to.isAtSameMomentAs(asked.to)) {
    throw const FormatException('Mismatched summary');
  }
  return ReportSummary(
    kind: result.kind,
    from: result.from,
    to: result.to,
    metrics: List.unmodifiable(result.metrics),
    series: List.unmodifiable(result.series),
  );
}
