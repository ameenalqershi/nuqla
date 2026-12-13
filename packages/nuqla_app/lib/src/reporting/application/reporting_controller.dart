import 'dart:async';
import 'dart:math';

import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';

/// Independent controller for original control-22/36/45/46/52/71/72/73.
/// Runtime must bind it to the authoritative session stream and reset when
/// leaving the journey. No automatic export, download, or screen replacement.
final class ReportingController extends ChangeNotifier {
  ReportingController(this.api, {
    required Stream<Session?> sessionChanges,
    Session? initialSession,
    String Function()? newKey,
    DateTime Function()? now,
  }) : _newKey = newKey ?? _secureKey, _now = now ?? DateTime.now {
    _acceptSession(initialSession);
    _subscription = sessionChanges.listen(bindSession, onError: (Object _) {
      bindSession(null);
    }, onDone: () => bindSession(null));
  }

  final NuqlaClient api;
  final String Function() _newKey;
  final DateTime Function() _now;
  late final StreamSubscription<Session?> _subscription;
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
  bool queryBusy = false;
  bool exportBusy = false;
  bool loaded = false;
  String? queryError;
  String? exportError;

  List<ReportRow> get rows => _rows;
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
  bool get exportReady => _allows('getExport') && !exportBusy && _jobVerified && _job?.status == 'ready' &&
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

  bool _allows(String op) => !_disposed && _control && _permissions.contains('adm-01.$op');
  bool _current(int generation) => !_disposed && generation == _generation;

  void _acceptSession(Session? session) {
    _control = session?.role == 'control';
    _permissions = _control ? Set.unmodifiable(session!.permissions) : const {};
  }

  void bindSession(Session? session) {
    if (_disposed) return;
    _acceptSession(session);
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

  void _clearQuery() {
    _rows = const [];
    _cursor = null;
    _seenCursors.clear();
    queryBusy = false;
    loaded = false;
    queryError = null;
  }

  void _clearExport() {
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
    if (selection == null || !_allows('createExport') || exportBusy ||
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
    if (job == null || !_allows('getExport') || exportBusy) return;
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
    _subscription.cancel();
    _clearQuery();
    _clearSummaries();
    _clearExport();
    _permissions = const {};
    _selection = null;
    super.dispose();
  }
}
