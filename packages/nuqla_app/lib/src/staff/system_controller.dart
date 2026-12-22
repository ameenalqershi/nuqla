import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/arabic_count.dart';
import '../shared/error_message.dart';

/// State of the original control screens 47 (system status) and 66 (staff security).
final class SystemController extends ChangeNotifier {
  SystemController(this.auth, this.client) : _session = auth.session {
    auth.addListener(_sessionChanged);
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  SystemStatus? _status;
  SecurityPolicy? _policy;
  int _generation = 0;
  bool _disposed = false, busy = false, saved = false;
  String? error;
  int? sessionMinutes, attempts;
  (String, String)? _sent;

  bool _may(String permission) =>
      !_disposed &&
      !auth.busy &&
      _session != null &&
      identical(_session, auth.session) &&
      _session!.role == 'control' &&
      _session!.permissions.contains(permission);
  SystemStatus? get status => _may('adm-02.systemStatus') ? _status : null;
  SecurityPolicy? get policy => _may('id-02.getSecurityPolicy') ? _policy : null;
  bool get canEdit => policy != null && _may('id-02.updateSecurityPolicy');
  bool get changed =>
      policy != null && (sessionMinutes != policy!.sessionMinutes || attempts != policy!.maxLoginAttempts);

  Future<bool> loadStatus() {
    _status = null;
    return _run('adm-02.systemStatus', (api) async {
      final value = await api.systemStatus();
      return () => _status = value;
    });
  }

  Future<bool> loadPolicy() => _run('id-02.getSecurityPolicy', (api) async {
    final value = await api.getSecurityPolicy();
    return () => _show(value);
  });
  void _show(SecurityPolicy value) {
    _policy = value;
    sessionMinutes = value.sessionMinutes;
    attempts = value.maxLoginAttempts;
  }

  void choose({int? minutes, int? tries}) {
    if (busy || !canEdit) return;
    sessionMinutes = minutes ?? sessionMinutes;
    attempts = tries ?? attempts;
    notifyListeners();
  }

  Future<bool> save() async {
    final current = policy;
    if (current == null || !changed) return false;
    final input = SecurityPolicyInput(
      staffMfaRequired: true,
      sessionMinutes: sessionMinutes!,
      maxLoginAttempts: attempts!,
      financialApprovalRequired: true,
    );
    final command = '${current.version} $sessionMinutes $attempts';
    // A lost reply is asked for again with the same key.
    if (_sent?.$1 != command) _sent = (command, newRequestKey());
    saved = await _run('id-02.updateSecurityPolicy', (api) async {
      try {
        final value = await api.updateSecurityPolicy(
          idempotencyKey: _sent!.$2,
          ifMatch: '"${current.version}"',
          body: input,
        );
        if (value.version <= current.version) throw const FormatException('Unexpected security policy');
        _sent = null;
        return () => _show(value);
      } on ApiException catch (e) {
        if (e.statusCode < 500) _sent = null;
        if (e.statusCode == 412) {
          final stored = await api.getSecurityPolicy();
          _show(stored);
        }
        rethrow;
      }
    });
    return saved;
  }

  void seen() => saved = false;

  Future<bool> _run(String permission, Future<VoidCallback> Function(NuqlaClient) send) async {
    if (busy || !_may(permission)) return false;
    final generation = ++_generation;
    busy = true;
    error = null;
    notifyListeners();
    try {
      final apply = await send(client(_session!));
      if (_disposed || generation != _generation) return false;
      apply();
      return true;
    } catch (e) {
      if (!_disposed && generation == _generation) error = errorMessage(e);
      return false;
    } finally {
      if (!_disposed && generation == _generation) {
        busy = false;
        notifyListeners();
      }
    }
  }

  void _sessionChanged() {
    final next = auth.busy ? null : auth.session;
    if (_disposed || identical(next, _session)) return;
    _session = next;
    ++_generation;
    _status = null;
    _policy = null;
    _sent = null;
    busy = false;
    saved = false;
    error = null;
    notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    ++_generation;
    auth.removeListener(_sessionChanged);
    super.dispose();
  }
}

const _states = {'healthy': 'متاحة', 'degraded': 'متعثرة جزئيًا', 'unavailable': 'متوقفة'};

/// The level of one row of screen 47: healthy, degraded, unavailable, or null when unknown or not in use.
String? systemLevel(SystemStatus s, String row) {
  String? of(String name) => s.services.where((x) => x.serviceName == name).firstOrNull?.status;
  return switch (row) {
    'notices' => [of('sms'), of('push')].contains('degraded') || of('sms') != of('push') ? 'degraded' : of('sms'),
    'jobs' => s.pendingJobs > 100 ? 'degraded' : 'healthy',
    'incident' =>
      s.lastIncidentSummary == null || s.lastIncidentSummary!.endsWith('عادت للعمل') ? 'healthy' : 'degraded',
    'payments' => of('payments') == 'unavailable' ? null : of('payments'),
    _ => of(row),
  };
}

String systemText(SystemStatus s, String row) {
  String of(String name) => _states[s.services.where((x) => x.serviceName == name).firstOrNull?.status] ?? 'غير معروفة';
  return switch (row) {
    'notices' => of('sms') == of('push') ? of('sms') : 'رسائل التحقق ${of('sms')} • إشعارات الهاتف ${of('push')}',
    'jobs' => s.pendingJobs == 0 ? 'لا مهام منتظرة' : 'بانتظار التنفيذ: ${countedText(s.pendingJobs, 'مهمة')}',
    'incident' => s.lastIncidentSummary ?? 'لا أعطال منذ تشغيل الخادم',
    'payments' => switch (systemLevel(s, row)) {
      null => 'غير مفعّل بعد',
      'healthy' => 'متاح',
      _ => 'بعض المزودين متوقف',
    },
    _ => of(row),
  };
}
