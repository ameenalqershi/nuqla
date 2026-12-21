import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:async';
import 'dart:math';
import 'package:flutter/foundation.dart' show ChangeNotifier;
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../data/report_artifact_transport.dart';
import 'report_answers.dart';
import 'report_events.dart';
import 'report_file.dart';
import 'report_overview.dart';
import 'report_scope.dart';
export '../data/report_artifact_transport.dart';

/// The chosen report of the original control 22, 36, 45, 46, 52 and 71 to 73:
/// its rows, its summaries, and one entry to the parts beside it. The runtime
/// binds it to the session; nothing is exported or downloaded by itself.
final class ReportingController extends ChangeNotifier {
  ReportingController(
    this.api, {
    required Stream<Session?> sessionChanges,
    Session? initialSession,
    String Function()? newKey,
    DateTime Function()? now,
    this.artifactTransport,
  }) : _newKey = newKey ?? _secureKey,
       _now = now ?? appClock.now {
    _scope = ReportScope(
      sessionChanges: sessionChanges,
      initial: initialSession,
      changed: notifyListeners,
      reset: _resetState,
      revoke: _revoke,
    );
  }

  final NuqlaClient api;
  final ReportArtifactTransport? artifactTransport;
  final String Function() _newKey;
  final DateTime Function() _now;
  late final ReportScope _scope;
  late final _overview = ReportOverview(api, _scope, _latest);
  late final _events = ReportEvents(api, _scope, _latest);
  late final _file = ReportFile(api, _scope, artifactTransport, newKey: _newKey, now: _now);
  ReportRequest? _selection;
  List<ReportRow> _rows = const [];
  String? _cursor;
  final Set<String> _seenCursors = {};
  ReportSummary? _summary;
  Object? _detail;
  bool queryBusy = false;
  bool loaded = false;
  String? queryError;
  bool summaryBusy = false;
  String? summaryError;
  bool detailBusy = false;
  String? detailError;

  /// The clock of a phone may be a little behind the server's.
  DateTime _latest() => _now().add(const Duration(minutes: 5));

  static String _secureKey() {
    final random = Random.secure();
    return List.generate(24, (_) => random.nextInt(256).toRadixString(16).padLeft(2, '0')).join();
  }

  OperationsDashboard? get dashboard => _overview.dashboard;
  AnalyticsSummary? get analytics => _overview.analytics;
  DemandForecast? get forecast => _overview.forecast;
  bool overviewBusy(String operation) => _overview.busy(operation);
  String? overviewError(String operation) => _overview.error(operation);
  Future<void> loadDashboard() => _overview.loadDashboard();
  Future<void> loadAnalytics({String? cityId, DateTime? from, DateTime? to}) =>
      _overview.loadAnalytics(cityId: cityId, from: from, to: to);
  Future<void> loadForecast({String? cityId}) => _overview.loadForecast(cityId: cityId);

  List<LiveEvent> get events => _events.items;
  bool get eventsHasMore => _events.hasMore;
  bool get eventsLoaded => _events.loaded;
  bool get eventsBusy => _events.busy;
  String? get eventsError => _events.error;
  Future<void> loadEvents() => _events.load();
  Future<void> nextEventsPage() => _events.next();

  String? get exportStatus => _file.status;
  String? get exportId => _file.id;
  bool get exportReady => _file.ready;
  bool get exportBusy => _file.busy;
  bool get downloadBusy => _file.downloading;
  String? get exportError => _file.error;
  bool get canRetryExport => _file.canRetry;
  Future<void> createExport(String format) async {
    if (_selection case final selection?) await _file.create(selection, format);
  }

  Future<void> retryExport() => _file.retry();
  Future<void> refreshExport() => _file.refresh();
  Future<ReportDownloadPayload?> downloadExport() => _file.download();

  List<ReportRow> get rows => _rows;
  bool get hasMore => _cursor != null;
  bool get empty => loaded && !queryBusy && queryError == null && _rows.isEmpty;
  ReportSummary? get summary => _summary;
  TripReportSummary? get tripSummary => _detailOf();
  RevenueReportSummary? get revenueSummary => _detailOf();
  CaptainReportSummary? get captainSummary => _detailOf();
  RiderReportSummary? get riderSummary => _detailOf();
  PaymentReportSummary? get paymentSummary => _detailOf();
  T? _detailOf<T>() => switch (_detail) {
    final T found => found,
    _ => null,
  };

  void bindSession(Session? session) => _scope.bind(session);

  /// Call synchronously BEFORE awaiting logout, account switch, or another
  /// auth transition. It ends every pending report, export and download.
  void suspendSession() => _scope.suspend();

  /// Only the authoritative, completed session may reopen the fence. A failed
  /// authentication or a queued stream event must not resume it. The session
  /// stream of the application is broadcast; otherwise this fails closed.
  void resumeSession(Session session) => _scope.resume(session);

  void reset() {
    if (_scope.disposed) return;
    _resetState();
    notifyListeners();
  }

  void _resetState() {
    _selection = null;
    _revoke();
  }

  /// Private data that was already shown is not kept after a refusal.
  void _revoke() {
    ++_scope.generation;
    _clearQuery();
    _clearSummaries();
    _overview.clear();
    _events.clear();
    _file.clear();
  }

  void _clearQuery() {
    _rows = const [];
    _cursor = null;
    _seenCursors.clear();
    queryBusy = false;
    loaded = false;
    queryError = null;
  }

  void _clearSummaries() {
    _summary = null;
    _detail = null;
    summaryBusy = false;
    detailBusy = false;
    summaryError = null;
    detailError = null;
  }

  /// A new filter invalidates every pending response, including export polls.
  /// The selection can be set even when the actor only has export permission.
  Future<void> load(ReportRequest selection) async {
    if (_scope.disposed) return;
    _resetState();
    _selection = reportRequest(selection);
    if (!_scope.allows('queryReport')) {
      queryError = 'لا توجد صلاحية لقراءة التقرير.';
      notifyListeners();
      return;
    }
    await _page(null);
  }

  /// Opens one detailed report without its row listing. The dashboard and the
  /// analytics stay, so returning to them does not show empty figures.
  Future<void> open(ReportRequest selection) async {
    if (_scope.disposed) return;
    ++_scope.generation;
    _overview.stopWaiting();
    _clearQuery();
    _clearSummaries();
    _file.clear();
    _selection = reportRequest(selection);
    await loadDetails();
  }

  /// Chooses what to export without touching an open report's figures.
  void selectForExport(ReportRequest selection) {
    if (_scope.disposed) return;
    ++_scope.generation;
    queryBusy = false;
    summaryBusy = false;
    detailBusy = false;
    _overview.stopWaiting();
    _file.clear();
    _selection = reportRequest(selection);
    notifyListeners();
  }

  Future<void> nextPage() async {
    if (!_scope.allows('queryReport') || queryBusy || _cursor == null) return;
    await _page(_cursor);
  }

  Future<void> retryQuery() async {
    if (!_scope.allows('queryReport') || queryBusy || _selection == null) return;
    await _page(loaded ? _cursor : null);
  }

  Future<void> _page(String? cursor) async {
    final selection = _selection;
    if (selection == null || !_scope.allows('queryReport') || (loaded && cursor == null)) return;
    final generation = _scope.generation;
    queryBusy = true;
    queryError = null;
    notifyListeners();
    if (!_scope.current(generation)) return;
    try {
      final page = await api.queryReport(body: selection, cursor: cursor, limit: reportPageSize);
      if (!_scope.current(generation)) return;
      _rows = checkedRows(_rows, page, _seenCursors);
      _cursor = page.nextCursor;
      if (_cursor != null) _seenCursors.add(_cursor!);
      loaded = true;
    } catch (e) {
      if (!_scope.current(generation)) return;
      if (ReportScope.denied(e)) _scope.revoke();
      queryError = ReportScope.message(e);
    } finally {
      if (_scope.current(generation)) queryBusy = false;
      if (!_scope.disposed) notifyListeners();
    }
  }

  /// General summary preserves every ReportRequest filter, including zone.
  Future<void> loadSummary() async {
    final selection = _selection;
    if (selection == null || !_scope.allows('getReportSummary') || summaryBusy) return;
    final generation = _scope.generation;
    _summary = null;
    summaryBusy = true;
    summaryError = null;
    notifyListeners();
    if (!_scope.current(generation)) return;
    try {
      final result = await api.getReportSummary(body: selection);
      if (!_scope.current(generation)) return;
      _summary = checkedSummary(result, selection);
    } catch (e) {
      if (!_scope.current(generation)) return;
      if (ReportScope.denied(e)) _resetState();
      summaryError = ReportScope.message(e);
    } finally {
      if (_scope.current(generation)) summaryBusy = false;
      if (!_scope.disposed) notifyListeners();
    }
  }

  /// Specific summaries use ReportFilter, which has no zoneId. Never broaden
  /// a zone-filtered request just to satisfy that narrower wire contract.
  Future<void> loadDetails() async {
    final selection = _selection;
    if (selection == null || detailBusy || _scope.disposed) return;
    final operation = switch (selection.kind) {
      'trips' => 'getTripReport',
      'revenue' => 'getRevenueReport',
      'captains' => 'getCaptainReport',
      'riders' => 'getRiderReport',
      'payments' => 'getPaymentReport',
      _ => null,
    };
    _detail = null;
    if (operation == null || !_scope.allows(operation)) {
      detailError = 'لا توجد صلاحية أو عملية مطابقة للتقرير التفصيلي.';
      notifyListeners();
      return;
    }
    if (selection.zoneId != null) {
      detailError = 'التقرير التفصيلي لا يدعم مرشح المنطقة حاليًا.';
      notifyListeners();
      return;
    }
    final filter = ReportFilter(
      from: selection.from,
      to: selection.to,
      cityId: selection.cityId,
      categoryId: selection.categoryId,
      paymentMethodId: selection.paymentMethodId,
      status: selection.status,
    );
    final generation = _scope.generation;
    detailBusy = true;
    detailError = null;
    notifyListeners();
    if (!_scope.current(generation)) return;
    try {
      final Object result = switch (operation) {
        'getTripReport' => await api.getTripReport(body: filter),
        'getRevenueReport' => await api.getRevenueReport(body: filter),
        'getCaptainReport' => await api.getCaptainReport(body: filter),
        'getRiderReport' => await api.getRiderReport(body: filter),
        'getPaymentReport' => await api.getPaymentReport(body: filter),
        _ => throw StateError('Unknown report operation'),
      };
      if (_scope.current(generation)) _detail = result;
    } catch (e) {
      if (!_scope.current(generation)) return;
      if (ReportScope.denied(e)) _resetState();
      detailError = ReportScope.message(e);
    } finally {
      if (_scope.current(generation)) detailBusy = false;
      if (!_scope.disposed) notifyListeners();
    }
  }

  @override
  void dispose() {
    _scope.dispose();
    _resetState();
    super.dispose();
  }
}
