import 'dart:async';
import 'dart:math';
import 'dart:typed_data';

import 'package:flutter/foundation.dart' show ChangeNotifier, setEquals;
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';

/// A bounded in-memory attachment. The runtime must recheck the session
/// before any save/share action. No automatic persistence or browser launch.
final class ReportDownloadPayload {
  ReportDownloadPayload._(this.fileName, this.contentType, Uint8List bytes)
      : bytes = bytes.asUnmodifiableView();
  final String fileName;
  final String contentType;
  final Uint8List bytes;
}

/// Opt-in native HTTP gateway transport. The deployment must explicitly
/// approve the HTTPS origin and a transport honoring no-redirect/abort
/// semantics; do not supply a web transport that follows redirects.
final class ReportArtifactTransport {
  ReportArtifactTransport({required this.origin, required this.transport}) {
    if (origin.scheme != 'https' || origin.host.isEmpty ||
        origin.userInfo.isNotEmpty || origin.hasQuery || origin.hasFragment ||
        (origin.path.isNotEmpty && origin.path != '/')) {
      throw ArgumentError('An explicit HTTPS gateway origin is required');
    }
  }

  final Uri origin;
  final http.Client transport;
  static const int maxBytes = 8 * 1024 * 1024;
  static final _jobId = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

  Uri _locator(ExportJob job) {
    if (!_jobId.hasMatch(job.id) || job.id.replaceAll('-', '') == '00000000000000000000000000000000') {
      throw const FormatException('Invalid report id');
    }
    final expected = origin.resolve('/private/report-exports/${job.id.toLowerCase()}');
    // Use only our configured origin and canonical route, never the response
    // URL as a destination for a bearer token.
    if (job.downloadUrl != expected.toString()) {
      throw const FormatException('Untrusted report locator');
    }
    return expected;
  }

  Future<ReportDownloadPayload> _read(ExportJob job, String format,
      String token, Future<void> abort, bool Function() current) async {
    final uri = _locator(job);
    if (format != 'csv' && format != 'pdf') throw const FormatException('Invalid format');
    if (!current()) throw StateError('Report session changed');
    final mime = format == 'csv' ? 'text/csv' : 'application/pdf';
    final request = http.AbortableRequest('GET', uri, abortTrigger: abort)
      ..followRedirects = false
      ..headers.addAll({'Authorization': 'Bearer $token', 'Accept': mime});
    final response = await transport.send(request);
    final contentType = response.headers['content-type']?.split(';').first.trim().toLowerCase();
    final disposition = response.headers['content-disposition']?.split(';').first.trim().toLowerCase();
    final cache = (response.headers['cache-control'] ?? '').toLowerCase().split(',').map((v) => v.trim()).toSet();
    final length = response.contentLength;
    if (!current() || response.statusCode != 200 || response.isRedirect ||
        contentType != mime || disposition != 'attachment' ||
        !cache.containsAll({'private', 'no-store'}) ||
        response.headers['x-content-type-options']?.toLowerCase() != 'nosniff' ||
        (length != null && (length <= 0 || length > maxBytes))) {
      await response.stream.listen((_) {}).cancel();
      if (response.statusCode != 200) throw ApiException(response.statusCode, null);
      throw const FormatException('Invalid report attachment');
    }
    final bytes = BytesBuilder(copy: true);
    await for (final chunk in response.stream) {
      if (!current() || chunk.length > maxBytes - bytes.length) {
        throw const FormatException('Report attachment exceeded limits or session changed');
      }
      bytes.add(chunk);
    }
    if (!current() || bytes.length == 0 || (length != null && bytes.length != length)) {
      throw const FormatException('Incomplete report attachment');
    }
    return ReportDownloadPayload._(
      'report-${job.id.toLowerCase().replaceAll('-', '')}.$format', mime, bytes.takeBytes());
  }
}

/// Independent controller for original control-22/36/45/46/52/71/72/73.
/// Runtime must bind it to the authoritative session stream and reset when
/// leaving the journey. No automatic export, download, or screen replacement.
final class ReportingController extends ChangeNotifier {
  ReportingController(this.api, {
    required Stream<Session?> sessionChanges,
    Session? initialSession,
    String Function()? newKey,
    DateTime Function()? now,
    this.artifactTransport,
  }) : _newKey = newKey ?? _secureKey, _now = now ?? DateTime.now,
       _sessionChanges = sessionChanges {
    _acceptSession(initialSession);
    _listenSession();
  }

  final NuqlaClient api;
  final ReportArtifactTransport? artifactTransport;
  String? _boundToken;
  Completer<void>? _downloadAbort;
  bool downloadBusy = false;
  final String Function() _newKey;
  final DateTime Function() _now;
  final Stream<Session?> _sessionChanges;
  StreamSubscription<Session?>? _subscription;
  int _subscriptionGeneration = 0;
  bool _suspended = false;
  Set<String> _permissions = const {};
  bool _control = false;
  bool _disposed = false;
  int _generation = 0;
  ReportRequest? _selection;
  List<ReportRow> _rows = const [];
  String? _cursor;
  final Set<String> _seenCursors = {};
  ReportRequest? _exportRequest;
  String? _exportKey;
  ExportJob? _job;
  bool _jobVerified = false;
  ReportSummary? _summary;
  Object? _detail;
  bool summaryBusy = false;
  bool detailBusy = false;
  String? summaryError;
  String? detailError;
  OperationsDashboard? _dashboard;
  AnalyticsSummary? _analytics;
  DemandForecast? _forecast;
  List<LiveEvent> _events = const [];
  String? _eventCursor;
  final Set<String> _eventCursors = {};
  bool eventsLoaded = false;
  bool eventsBusy = false;
  String? eventsError;
  final Map<String, int> _overviewRequests = {};
  final Set<String> _overviewBusy = {};
  final Map<String, String> _overviewErrors = {};
  bool queryBusy = false;
  bool exportBusy = false;
  bool loaded = false;
  String? queryError;
  String? exportError;

  /// The clock of a phone may be a little behind the server's.
  DateTime get _latest => _now().add(const Duration(minutes: 5));

  List<ReportRow> get rows => _rows;
  OperationsDashboard? get dashboard => _dashboard;
  AnalyticsSummary? get analytics => _analytics;
  DemandForecast? get forecast => _forecast;
  List<LiveEvent> get events => _events;
  bool get eventsHasMore => _eventCursor != null;
  bool overviewBusy(String operation) => _overviewBusy.contains(operation);
  String? overviewError(String operation) => _overviewErrors[operation];
  ReportSummary? get summary => _summary;
  TripReportSummary? get tripSummary => _detail is TripReportSummary ? _detail as TripReportSummary : null;
  RevenueReportSummary? get revenueSummary => _detail is RevenueReportSummary ? _detail as RevenueReportSummary : null;
  CaptainReportSummary? get captainSummary => _detail is CaptainReportSummary ? _detail as CaptainReportSummary : null;
  RiderReportSummary? get riderSummary => _detail is RiderReportSummary ? _detail as RiderReportSummary : null;
  PaymentReportSummary? get paymentSummary => _detail is PaymentReportSummary ? _detail as PaymentReportSummary : null;
  bool get hasMore => _cursor != null;
  bool get empty => loaded && !queryBusy && queryError == null && _rows.isEmpty;
  String? get exportStatus => _job?.status;
  String? get exportId => _job?.id;
  bool get exportReady => _allows('getExport') && !exportBusy && !downloadBusy && _jobVerified && _job?.status == 'ready' &&
      (_job?.expiresAt?.isAfter(_now()) ?? false) &&
      (_job?.downloadUrl?.isNotEmpty ?? false);
  // The private locator is intentionally not exposed or launched. An approved
  // authenticated download client must separately qualify origin and transport.
  bool get canRetryExport => _exportRequest != null && _job == null &&
      !exportBusy && exportError != null && _allows('createExport');

  static String _secureKey() {
    final random = Random.secure();
    return List.generate(24, (_) => random.nextInt(256).toRadixString(16).padLeft(2, '0')).join();
  }

  bool _allows(String op) => !_disposed && !_suspended && _control && _permissions.contains('adm-01.$op');
  bool _current(int generation) => !_disposed && generation == _generation;

  void _acceptSession(Session? session) {
    _control = session?.role == 'control';
    _boundToken = _control ? session!.accessToken : null;
    _permissions = _control ? Set.unmodifiable(session!.permissions) : const {};
  }

  void _listenSession() {
    final generation = ++_subscriptionGeneration;
    void accept(Session? session) {
      if (_disposed || _suspended || generation != _subscriptionGeneration) return;
      bindSession(session);
    }
    _subscription = _sessionChanges.listen(accept,
      onError: (Object _) => accept(null), onDone: () => accept(null));
  }

  void bindSession(Session? session) {
    if (_disposed || _suspended) return;
    _acceptSession(session);
    reset();
  }

  /// Call synchronously BEFORE awaiting logout, account switch, or another
  /// auth transition. Cancel the old subscription and invalidate its queued
  /// callbacks as well as every pending report, export and download.
  void suspendSession() {
    if (_disposed || _suspended) return;
    _suspended = true;
    ++_subscriptionGeneration;
    final old = _subscription;
    _subscription = null;
    if (old != null) unawaited(old.cancel());
    _acceptSession(null);
    reset();
  }

  /// Only the host's authoritative, completed session may reopen the fence.
  /// A failed/null authentication or queued stream event must not resume it.
  /// The application's session stream is broadcast; otherwise fail closed.
  void resumeSession(Session session) {
    if (_disposed || !_suspended || !_sessionChanges.isBroadcast) return;
    _acceptSession(session);
    _suspended = false;
    _listenSession();
    reset();
  }

  void reset() {
    if (_disposed) return;
    _resetState();
    notifyListeners();
  }

  void _resetState() {
    ++_generation;
    _selection = null;
    _clearQuery();
    _clearSummaries();
    _clearOverview();
    _clearExport();
  }

  void _clearSummaries() {
    _summary = null;
    _detail = null;
    summaryBusy = false;
    detailBusy = false;
    summaryError = null;
    detailError = null;
  }

  void _clearOverview() {
    _dashboard = null;
    _analytics = null;
    _forecast = null;
    _events = const [];
    _eventCursor = null;
    _eventCursors.clear();
    eventsLoaded = false;
    eventsBusy = false;
    eventsError = null;
    _overviewRequests.clear();
    _overviewBusy.clear();
    _overviewErrors.clear();
  }

  /// Each overview operation has independent permission and request identity.
  /// The runtime must reset on navigation/session changes.
  Future<void> _overview<T>(String op, void Function() clear,
      Future<T> Function() read, void Function(T) accept) async {
    if (_disposed) return;
    clear();
    final generation = _generation;
    final serial = (_overviewRequests[op] ?? 0) + 1;
    _overviewRequests[op] = serial;
    bool current() => _current(generation) && _overviewRequests[op] == serial;
    _overviewErrors.remove(op);
    if (!_allows(op)) {
      _overviewBusy.remove(op);
      _overviewErrors[op] = 'لا توجد صلاحية لقراءة هذه البيانات.';
      notifyListeners();
      return;
    }
    _overviewBusy.add(op);
    notifyListeners();
    if (!current()) return;
    try {
      final result = await read();
      if (current()) accept(result);
    } catch (e) {
      if (!current()) return;
      if (_denied(e)) _resetState();
      _overviewErrors[op] = _message(e);
    } finally {
      if (current()) _overviewBusy.remove(op);
      if (!_disposed) notifyListeners();
    }
  }

  Future<void> loadDashboard() => _overview<OperationsDashboard>(
    'getDashboard', () => _dashboard = null, api.getDashboard, (value) {
      if (value.generatedAt.isAfter(_latest)) throw const FormatException('Future dashboard');
      _dashboard = OperationsDashboard(cityId: value.cityId, cityName: value.cityName,
        generatedAt: value.generatedAt, todayTrips: value.todayTrips,
        tripChangeBasisPoints: value.tripChangeBasisPoints, todayRevenue: value.todayRevenue,
        revenueChangeBasisPoints: value.revenueChangeBasisPoints,
        availableCaptains: value.availableCaptains, pendingTrips: value.pendingTrips,
        openAlerts: value.openAlerts, pendingCaptainReviews: value.pendingCaptainReviews,
        daily: List.unmodifiable(value.daily));
    });

  Future<void> loadAnalytics({String? cityId, DateTime? from, DateTime? to}) =>
    _overview<AnalyticsSummary>('getAnalyticsSummary', () => _analytics = null, () async {
      if ((from == null) != (to == null) ||
          (from != null && !from.isBefore(to!))) {
        throw const FormatException('Invalid date range');
      }
      return api.getAnalyticsSummary(cityId: cityId, from: from, to: to);
    }, (value) {
      if ((value.peakFrom == null) != (value.peakTo == null) ||
          (value.peakFrom != null && !value.peakFrom!.isBefore(value.peakTo!))) {
        throw const FormatException('Invalid peak range');
      }
      _analytics = AnalyticsSummary(completionBasisPoints: value.completionBasisPoints,
        completionChangeBasisPoints: value.completionChangeBasisPoints,
        averageWaitSeconds: value.averageWaitSeconds, waitChangeSeconds: value.waitChangeSeconds,
        cancellationBasisPoints: value.cancellationBasisPoints,
        cancellationChangeBasisPoints: value.cancellationChangeBasisPoints,
        satisfactionRating: value.satisfactionRating, daily: List.unmodifiable(value.daily),
        peakFrom: value.peakFrom, peakTo: value.peakTo);
    });

  Future<void> loadForecast({String? cityId}) => _overview<DemandForecast>(
    'getDemandForecast', () => _forecast = null,
    () => api.getDemandForecast(cityId: cityId), (value) {
      if ((cityId != null && value.cityId.toLowerCase() != cityId.toLowerCase()) ||
          value.generatedAt.isAfter(_latest) ||
          (value.peakFrom == null) != (value.peakTo == null) ||
          (value.peakFrom != null && !value.peakFrom!.isBefore(value.peakTo!))) {
        throw const FormatException('Mismatched forecast');
      }
      final zones = value.zones.map((z) => z.zoneId.toLowerCase()).toSet();
      final forecasts = value.forecastZones.map((z) => z.zoneId.toLowerCase()).toSet();
      if (zones.length != value.zones.length ||
          forecasts.length != value.forecastZones.length ||
          !setEquals(zones, forecasts)) {
        throw const FormatException('Mismatched forecast zones');
      }
      _forecast = DemandForecast(cityId: value.cityId, zones: List.unmodifiable(value.zones),
        peakFrom: value.peakFrom, peakTo: value.peakTo,
        recommendedCaptainCount: value.recommendedCaptainCount, generatedAt: value.generatedAt,
        forecastZones: List.unmodifiable(value.forecastZones),
        historicalDaily: List.unmodifiable(value.historicalDaily));
    });

  Future<void> loadEvents() async {
    if (_disposed || eventsBusy) return;
    _events = const [];
    _eventCursor = null;
    _eventCursors.clear();
    eventsLoaded = false;
    await _eventPage(null);
  }

  Future<void> nextEventsPage() async {
    if (eventsBusy || _eventCursor == null) return;
    await _eventPage(_eventCursor);
  }

  Future<void> _eventPage(String? cursor) async {
    if (_disposed) return;
    if (!_allows('listEvents')) {
      eventsError = 'لا توجد صلاحية لقراءة الأحداث.';
      notifyListeners();
      return;
    }
    final generation = _generation;
    eventsBusy = true;
    eventsError = null;
    notifyListeners();
    if (!_current(generation)) return;
    try {
      final page = await api.listEvents(cursor: cursor, limit: 25);
      if (!_current(generation)) return;
      final ids = _events.map((e) => e.eventId.toLowerCase()).toSet();
      var last = _events.isEmpty ? 0 : _events.last.sequence;
      if (page.items.length > 25 ||
          (page.nextCursor != null && (page.nextCursor!.isEmpty ||
            page.items.isEmpty || _eventCursors.contains(page.nextCursor)))) {
        throw const FormatException('Invalid event page');
      }
      for (final event in page.items) {
        if (event.sequence <= last || !ids.add(event.eventId.toLowerCase()) ||
            event.version < 1 || event.occurredAt.isAfter(_latest)) {
          throw const FormatException('Invalid event sequence');
        }
        last = event.sequence;
      }
      _events = List.unmodifiable([..._events, ...page.items]);
      _eventCursor = page.nextCursor;
      if (_eventCursor != null) _eventCursors.add(_eventCursor!);
      eventsLoaded = true;
    } catch (e) {
      if (!_current(generation)) return;
      if (_denied(e)) _resetState();
      eventsError = _message(e);
    } finally {
      if (_current(generation)) eventsBusy = false;
      if (!_disposed) notifyListeners();
    }
  }

  void _clearQuery() {
    _rows = const [];
    _cursor = null;
    _seenCursors.clear();
    queryBusy = false;
    loaded = false;
    queryError = null;
  }

  void _clearExport() {
    final abort = _downloadAbort;
    if (abort != null && !abort.isCompleted) abort.complete();
    _downloadAbort = null;
    downloadBusy = false;
    _exportRequest = null;
    _exportKey = null;
    _job = null;
    _jobVerified = false;
    exportBusy = false;
    exportError = null;
  }

  static ReportRequest _request(ReportRequest r, [String? format]) => ReportRequest(
    kind: r.kind, from: r.from, to: r.to, cityId: r.cityId, zoneId: r.zoneId,
    categoryId: r.categoryId, paymentMethodId: r.paymentMethodId,
    status: r.status, exportFormat: format,
  );

  /// A new filter invalidates every pending response, including export polls.
  /// The selection can be set even when the actor only has export permission.
  Future<void> load(ReportRequest selection) async {
    if (_disposed) return;
    _resetState();
    _selection = _request(selection);
    if (!_allows('queryReport')) {
      queryError = 'لا توجد صلاحية لقراءة التقرير.';
      notifyListeners();
      return;
    }
    await _page(null);
  }

  /// Opens one detailed report without its row listing. The dashboard and the
  /// analytics stay, so returning to them does not show empty figures.
  Future<void> open(ReportRequest selection) async {
    if (_disposed) return;
    ++_generation;
    _overviewBusy.clear();
    _clearQuery();
    _clearSummaries();
    _clearExport();
    _selection = _request(selection);
    await loadDetails();
  }

  /// Chooses what to export without touching an open report's figures.
  void selectForExport(ReportRequest selection) {
    if (_disposed) return;
    ++_generation;
    queryBusy = false;
    summaryBusy = false;
    detailBusy = false;
    _overviewBusy.clear();
    _clearExport();
    _selection = _request(selection);
    notifyListeners();
  }

  Future<void> nextPage() async {
    if (!_allows('queryReport') || queryBusy || _cursor == null) return;
    await _page(_cursor);
  }

  Future<void> retryQuery() async {
    if (!_allows('queryReport') || queryBusy || _selection == null) return;
    await _page(loaded ? _cursor : null);
  }

  Future<void> _page(String? cursor) async {
    final selection = _selection;
    if (selection == null || !_allows('queryReport') || (loaded && cursor == null)) return;
    final generation = _generation;
    queryBusy = true;
    queryError = null;
    notifyListeners();
    if (!_current(generation)) return;
    try {
      final page = await api.queryReport(body: selection, cursor: cursor, limit: 25);
      if (!_current(generation)) return;
      final ids = _rows.map((r) => r.id.toLowerCase()).toSet();
      if (page.items.length > 25 ||
          page.items.any((r) => !ids.add(r.id.toLowerCase())) ||
          (page.nextCursor != null &&
            (page.nextCursor!.isEmpty || page.items.isEmpty || _seenCursors.contains(page.nextCursor)))) {
        throw const FormatException('Invalid report page');
      }
      _rows = List.unmodifiable([..._rows, ...page.items.map((r) => ReportRow(
        id: r.id, label: r.label, metrics: List.unmodifiable(r.metrics),
      ))]);
      _cursor = page.nextCursor;
      if (_cursor != null) _seenCursors.add(_cursor!);
      loaded = true;
    } catch (e) {
      if (!_current(generation)) return;
      if (_denied(e)) {
        // Do not retain previously disclosed private data after denial.
        _clearQuery();
        _clearSummaries();
        _clearOverview();
        _clearExport();
        ++_generation;
      }
      queryError = _message(e);
    } finally {
      if (_current(generation)) queryBusy = false;
      if (!_disposed) notifyListeners();
    }
  }

  /// General summary preserves every ReportRequest filter, including zone.
  Future<void> loadSummary() async {
    final selection = _selection;
    if (selection == null || !_allows('getReportSummary') || summaryBusy) return;
    final generation = _generation;
    _summary = null;
    summaryBusy = true;
    summaryError = null;
    notifyListeners();
    if (!_current(generation)) return;
    try {
      final result = await api.getReportSummary(body: selection);
      if (!_current(generation)) return;
      if (result.kind != selection.kind ||
          !result.from.isAtSameMomentAs(selection.from) ||
          !result.to.isAtSameMomentAs(selection.to)) {
        throw const FormatException('Mismatched summary');
      }
      _summary = ReportSummary(kind: result.kind, from: result.from, to: result.to,
        metrics: List.unmodifiable(result.metrics), series: List.unmodifiable(result.series));
    } catch (e) {
      if (!_current(generation)) return;
      if (_denied(e)) _resetState();
      summaryError = _message(e);
    } finally {
      if (_current(generation)) summaryBusy = false;
      if (!_disposed) notifyListeners();
    }
  }

  /// Specific summaries use ReportFilter, which has no zoneId. Never broaden
  /// a zone-filtered request just to satisfy that narrower wire contract.
  Future<void> loadDetails() async {
    final selection = _selection;
    if (selection == null || detailBusy || _disposed) return;
    final operation = switch (selection.kind) {
      'trips' => 'getTripReport',
      'revenue' => 'getRevenueReport',
      'captains' => 'getCaptainReport',
      'riders' => 'getRiderReport',
      'payments' => 'getPaymentReport',
      _ => null,
    };
    _detail = null;
    if (operation == null || !_allows(operation)) {
      detailError = 'لا توجد صلاحية أو عملية مطابقة للتقرير التفصيلي.';
      notifyListeners();
      return;
    }
    if (selection.zoneId != null) {
      detailError = 'التقرير التفصيلي لا يدعم مرشح المنطقة حاليًا.';
      notifyListeners();
      return;
    }
    final filter = ReportFilter(from: selection.from, to: selection.to,
      cityId: selection.cityId, categoryId: selection.categoryId,
      paymentMethodId: selection.paymentMethodId, status: selection.status);
    final generation = _generation;
    detailBusy = true;
    detailError = null;
    notifyListeners();
    if (!_current(generation)) return;
    try {
      final Object result = switch (operation) {
        'getTripReport' => await api.getTripReport(body: filter),
        'getRevenueReport' => await api.getRevenueReport(body: filter),
        'getCaptainReport' => await api.getCaptainReport(body: filter),
        'getRiderReport' => await api.getRiderReport(body: filter),
        'getPaymentReport' => await api.getPaymentReport(body: filter),
        _ => throw StateError('Unknown report operation'),
      };
      if (_current(generation)) _detail = result;
    } catch (e) {
      if (!_current(generation)) return;
      if (_denied(e)) _resetState();
      detailError = _message(e);
    } finally {
      if (_current(generation)) detailBusy = false;
      if (!_disposed) notifyListeners();
    }
  }

  /// A new explicit export intent gets a new key. An ambiguous failed create
  /// must be retried with its original request and key, not a fresh key.
  Future<void> createExport(String format) async {
    final selection = _selection;
    if (selection == null || !_allows('createExport') || exportBusy || downloadBusy ||
        (format != 'csv' && format != 'pdf')) return;
    if (_exportRequest != null && _job?.status != 'failed') return;
    _clearExport();
    _exportRequest = _request(selection, format);
    _exportKey = _newKey();
    await _submitExport();
  }

  Future<void> retryExport() async {
    if (canRetryExport) await _submitExport();
  }

  Future<void> _submitExport() async {
    if (!_allows('createExport') || _exportRequest == null || _exportKey == null || exportBusy) return;
    final generation = _generation;
    final request = _exportRequest!;
    final key = _exportKey!;
    exportBusy = true;
    exportError = null;
    notifyListeners();
    if (!_current(generation)) return;
    try {
      final job = await api.createExport(body: request, idempotencyKey: key);
      if (!_current(generation)) return;
      _acceptJob(job);
    } catch (e) {
      if (!_current(generation)) return;
      _exportFailure(e);
    } finally {
      if (_current(generation)) exportBusy = false;
      if (!_disposed) notifyListeners();
    }
  }

  /// Explicit polling; no timer or automatic download in the controller.
  Future<void> refreshExport() async {
    final job = _job;
    if (job == null || !_allows('getExport') || exportBusy || downloadBusy) return;
    final generation = _generation;
    exportBusy = true;
    exportError = null;
    notifyListeners();
    if (!_current(generation)) return;
    try {
      final result = await api.getExport(id: job.id);
      if (!_current(generation)) return;
      if (result.id != job.id) throw const FormatException('Wrong export');
      _acceptJob(result);
    } catch (e) {
      if (!_current(generation)) return;
      _exportFailure(e);
    } finally {
      if (_current(generation)) exportBusy = false;
      if (!_disposed) notifyListeners();
    }
  }

  /// Explicit user action only. No transport is configured by default.
  Future<ReportDownloadPayload?> downloadExport() async {
    final transport = artifactTransport;
    final job = _job;
    final format = _exportRequest?.exportFormat;
    if (!exportReady || transport == null || job == null || format == null) return null;
    final generation = _generation;
    final abort = Completer<void>();
    _downloadAbort = abort;
    downloadBusy = true;
    exportError = null;
    bool current() => _current(generation) && identical(_downloadAbort, abort) &&
      !abort.isCompleted && identical(_job, job) && _allows('getExport') &&
      (job.expiresAt?.isAfter(_now()) ?? false);
    final timeout = Timer(const Duration(seconds: 30), () {
      if (!abort.isCompleted) abort.complete();
    });
    ReportDownloadPayload? payload;
    notifyListeners();
    try {
      if (!current()) return null;
      // Reject the locator before obtaining or sending any credentials.
      transport._locator(job);
      final token = await Future.any<String?>([
        Future<String?>.sync(() async => await api.accessToken?.call()),
        abort.future.then<String?>((_) => null),
      ]);
      if (!current()) return null;
      if (token == null || token.isEmpty || token != _boundToken) {
        throw const ApiException(401, null);
      }
      final result = await transport._read(job, format, token, abort.future, current);
      if (current()) payload = result;
    } catch (e) {
      if (_current(generation)) _exportFailure(e);
      return null;
    } finally {
      timeout.cancel();
      if (!abort.isCompleted) abort.complete();
      if (identical(_downloadAbort, abort)) {
        _downloadAbort = null;
        downloadBusy = false;
      }
      if (!_disposed) notifyListeners();
    }
    // A listener may synchronously reset the controller during completion.
    return _current(generation) && identical(_job, job) && exportReady ? payload : null;
  }

  void _acceptJob(ExportJob job) {
    if (!const {'queued', 'running', 'ready', 'failed'}.contains(job.status) ||
        (job.status != 'ready' && job.downloadUrl != null)) {
      throw const FormatException('Invalid export state');
    }
    _job = job;
    _jobVerified = true;
  }

  void _exportFailure(Object error) {
    if (_denied(error)) {
      _clearQuery();
      _clearSummaries();
      _clearOverview();
      _clearExport();
      ++_generation;
    } else if (_job != null) {
      // A failed poll cannot leave an old ready link usable.
      _jobVerified = false;
    }
    exportError = _message(error);
  }

  static bool _denied(Object error) =>
      error is ApiException && const {401, 403, 404}.contains(error.statusCode);

  static String _message(Object error) {
    if (error is ApiException) {
      if (error.statusCode == 401) return 'انتهت الجلسة. أعد تسجيل الدخول.';
      if (error.statusCode == 403) return 'لا توجد صلاحية لإكمال الطلب.';
      if (error.statusCode == 503) return 'الخدمة غير متاحة حاليًا. أعد المحاولة.';
      if (error.statusCode == 429) return 'طلبات كثيرة. أعد المحاولة لاحقًا.';
    }
    return 'تعذّر إكمال الطلب. أعد المحاولة.';
  }

  @override
  void dispose() {
    _disposed = true;
    ++_generation;
    ++_subscriptionGeneration;
    final old = _subscription;
    _subscription = null;
    if (old != null) unawaited(old.cancel());
    _clearQuery();
    _clearSummaries();
    _clearOverview();
    _clearExport();
    _permissions = const {};
    _boundToken = null;
    _selection = null;
    super.dispose();
  }
}
