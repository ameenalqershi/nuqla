import 'dart:async';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../data/report_artifact_transport.dart';
import 'report_answers.dart';
import 'report_scope.dart';

/// One report made into a file: asked for once, followed until it is ready,
/// and read only through the approved transport.
final class ReportFile {
  ReportFile(this.api, this.scope, this.files, {required String Function() newKey, required DateTime Function() now})
    : _newKey = newKey,
      _now = now;

  final NuqlaClient api;
  final ReportScope scope;
  final ReportArtifactTransport? files;
  final String Function() _newKey;
  final DateTime Function() _now;
  ReportRequest? _exportRequest;
  String? _exportKey;
  ExportJob? _job;
  bool _jobVerified = false;
  Completer<void>? _downloadAbort;
  bool busy = false;
  bool downloading = false;
  String? error;

  String? get status => _job?.status;
  String? get id => _job?.id;

  // The private locator is intentionally not exposed or launched.
  bool get ready =>
      scope.allows('getExport') &&
      !busy &&
      !downloading &&
      _jobVerified &&
      _job?.status == 'ready' &&
      (_job?.expiresAt?.isAfter(_now()) ?? false) &&
      (_job?.downloadUrl?.isNotEmpty ?? false);

  bool get canRetry => _exportRequest != null && _job == null && !busy && error != null && scope.allows('createExport');

  void clear() {
    final abort = _downloadAbort;
    if (abort != null && !abort.isCompleted) abort.complete();
    _downloadAbort = null;
    downloading = false;
    _exportRequest = null;
    _exportKey = null;
    _job = null;
    _jobVerified = false;
    busy = false;
    error = null;
  }

  /// A new explicit export intent gets a new key. An ambiguous failed create
  /// must be retried with its original request and key, not a fresh key.
  Future<void> create(ReportRequest selection, String format) async {
    if (!scope.allows('createExport') || busy || downloading || (format != 'csv' && format != 'pdf')) return;
    if (_exportRequest != null && _job?.status != 'failed') return;
    clear();
    _exportRequest = reportRequest(selection, format);
    _exportKey = _newKey();
    await _submit();
  }

  Future<void> retry() async {
    if (canRetry) await _submit();
  }

  Future<void> _submit() async {
    if (!scope.allows('createExport') || _exportRequest == null || _exportKey == null || busy) return;
    final generation = scope.generation;
    final request = _exportRequest!;
    final key = _exportKey!;
    busy = true;
    error = null;
    scope.changed();
    if (!scope.current(generation)) return;
    try {
      final job = await api.createExport(body: request, idempotencyKey: key);
      if (!scope.current(generation)) return;
      _acceptJob(job);
    } catch (e) {
      if (!scope.current(generation)) return;
      _fail(e);
    } finally {
      if (scope.current(generation)) busy = false;
      if (!scope.disposed) scope.changed();
    }
  }

  /// Explicit polling; no timer or automatic download in the controller.
  Future<void> refresh() async {
    final job = _job;
    if (job == null || !scope.allows('getExport') || busy || downloading) return;
    final generation = scope.generation;
    busy = true;
    error = null;
    scope.changed();
    if (!scope.current(generation)) return;
    try {
      final result = await api.getExport(id: job.id);
      if (!scope.current(generation)) return;
      if (result.id != job.id) throw const FormatException('Wrong export');
      _acceptJob(result);
    } catch (e) {
      if (!scope.current(generation)) return;
      _fail(e);
    } finally {
      if (scope.current(generation)) busy = false;
      if (!scope.disposed) scope.changed();
    }
  }

  /// Explicit user action only. No transport is configured by default.
  Future<ReportDownloadPayload?> download() async {
    final transport = files;
    final job = _job;
    final format = _exportRequest?.exportFormat;
    if (!ready || transport == null || job == null || format == null) return null;
    final generation = scope.generation;
    final abort = Completer<void>();
    _downloadAbort = abort;
    downloading = true;
    error = null;
    bool current() =>
        scope.current(generation) &&
        identical(_downloadAbort, abort) &&
        !abort.isCompleted &&
        identical(_job, job) &&
        scope.allows('getExport') &&
        (job.expiresAt?.isAfter(_now()) ?? false);
    final timeout = Timer(const Duration(seconds: 30), () {
      if (!abort.isCompleted) abort.complete();
    });
    ReportDownloadPayload? payload;
    scope.changed();
    try {
      if (!current()) return null;
      // Reject the locator before obtaining or sending any credentials.
      transport.locator(job);
      final token = await Future.any<String?>([
        Future<String?>.sync(() async => await api.accessToken?.call()),
        abort.future.then<String?>((_) => null),
      ]);
      if (!current()) return null;
      if (token == null || token.isEmpty || token != scope.boundToken) {
        throw const ApiException(401, null);
      }
      final result = await transport.read(job, format, token, abort.future, current);
      if (current()) payload = result;
    } catch (e) {
      if (scope.current(generation)) _fail(e);
      return null;
    } finally {
      timeout.cancel();
      if (!abort.isCompleted) abort.complete();
      if (identical(_downloadAbort, abort)) {
        _downloadAbort = null;
        downloading = false;
      }
      if (!scope.disposed) scope.changed();
    }
    // A listener may synchronously reset the controller during completion.
    return scope.current(generation) && identical(_job, job) && ready ? payload : null;
  }

  void _acceptJob(ExportJob job) {
    if (!const {'queued', 'running', 'ready', 'failed'}.contains(job.status) ||
        (job.status != 'ready' && job.downloadUrl != null)) {
      throw const FormatException('Invalid export state');
    }
    _job = job;
    _jobVerified = true;
  }

  void _fail(Object cause) {
    if (ReportScope.denied(cause)) {
      scope.revoke();
    } else if (_job != null) {
      // A failed poll cannot leave an old ready link usable.
      _jobVerified = false;
    }
    error = ReportScope.message(cause);
  }
}
