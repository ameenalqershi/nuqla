import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:async';
import 'dart:convert';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

const incidentCategories = {'sos': 'بلاغ طوارئ', 'routeDeviation': 'انحراف عن المسار', 'accident': 'حادث', 'other': 'بلاغ سلامة'};
const incidentStates = {'open': 'جديد', 'investigating': 'قيد المتابعة', 'resolved': 'مغلق'};

/// What staff may decide: the server's decision and reason codes with their labels.
const incidentDecisions = <((String, String), String)>[
  (('investigate', 'under_review'), 'بدء المتابعة'),
  (('resolve', 'handled'), 'إغلاق: تمت المعالجة'),
  (('resolve', 'false_alarm'), 'إغلاق: بلاغ غير صحيح'),
  (('resolve', 'authorities'), 'إغلاق: أُحيل إلى الجهات المختصة'),
  (('escalate', 'escalated'), 'تصعيد إلى موظف آخر'),
];

/// Trip sharing and reporting for riders and captains, and the safety centre for staff.
/// A shared link lives in memory only: the server never shows it twice.
final class SafetyDesk extends ChangeNotifier {
  SafetyDesk(this.auth, this.client, {Duration? alertInterval}) : _session = auth.session {
    auth.addListener(_sessionChanged);
    if (alertInterval != null) _timer = Timer.periodic(alertInterval, (_) => unawaited(checkAlerts()));
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  /// Called once for each new report that nobody has taken yet.
  void Function(Incident)? onAlert;
  Timer? _timer;
  Session? _session;
  bool _disposed = false, busy = false, _checking = false;
  int _generation = 0;
  String? error;
  String? _sentBody, _sentKey;
  (String, ShareLink)? _link;
  SafetySummary? _summary;
  Incident? _incident;
  (String, String)? decision;
  (String, String)? decider;
  final _alerted = <String>{};

  bool get _live => !_disposed && !auth.busy && !auth.restoring && _session != null && identical(_session, auth.session);
  bool may(String operation) => _live && _session!.permissions.contains('saf-01.$operation');
  String? get actorId => _live ? _session!.actorId : null;
  SafetySummary? get summary => _live ? _summary : null;
  Incident? get incident => _live ? _incident : null;
  ShareLink? linkFor(Trip? trip) {
    final link = _link;
    return _live && trip != null && link != null && link.$1 == trip.id && link.$2.expiresAt.isAfter(appClock.now().toUtc()) ? link.$2 : null;
  }

  Future<ShareLink?> share(Trip trip) async {
    if (linkFor(trip) case final link?) return link;
    await _run((api, current) async {
      final link = await api.shareTrip(id: trip.id, idempotencyKey: newRequestKey());
      if (current()) _link = (trip.id, link);
    });
    return linkFor(trip);
  }

  /// The number to call during this trip. It is used at once and never kept.
  Future<String?> contact(Trip trip, String party) async {
    String? phone;
    await _run((api, current) async {
      final reply = await api.createTripContact(id: trip.id, idempotencyKey: newRequestKey(), body: ContactTarget(party: party));
      final uri = Uri.tryParse(reply.contactUri);
      if (uri?.scheme != 'tel' || !RegExp(r'^\+\d{8,15}$').hasMatch(uri!.path)) throw const FormatException('Invalid contact');
      if (current()) phone = uri.path;
    });
    return phone;
  }

  /// Also stops links made before the app was restarted.
  Future<bool> stopSharing(Trip trip) => _run((api, current) async {
    await api.revokeShare(id: trip.id);
    if (current()) _link = null;
  });

  Future<Incident?> report(String category, String description, String? tripId) async {
    Incident? created;
    final body = IncidentInput(category: category, description: description, tripId: tripId);
    await _run((api, current) async {
      final reply = await api.createIncident(body: body, idempotencyKey: _keyFor(body.toJson()));
      if (current()) { created = reply; _sentBody = null; }
    });
    return created;
  }

  Future<void> loadSummary() async {
    if (!may('getSafetySummary')) return;
    await _run((api, current) async {
      final value = await api.getSafetySummary();
      if (current()) _summary = value;
    });
  }

  Future<List<Incident>?> list({String? category, String? status}) async {
    List<Incident>? rows;
    await _run((api, current) async {
      final page = await api.listIncidents(category: category, status: status, limit: 50);
      if (current()) rows = page.items;
    });
    return rows;
  }

  Future<bool> open(String id) => _run((api, current) async {
    final value = await api.getIncident(id: id);
    if (current()) _take(value);
  });

  /// People who can follow the report. Without staff access, only oneself.
  Future<List<(String, String)>> colleagues() async {
    final rows = [(actorId!, 'أنا')];
    if (_live && _session!.permissions.contains('id-02.listStaff')) {
      await _run((api, current) async {
        final page = await api.listStaff(limit: 100);
        if (current()) {
          rows.addAll([for (final s in page.items)
            if (s.active && s.id != actorId && s.permissions.contains('saf-01.resolveIncident')) (s.id, s.name)]);
        }
      });
    }
    return rows;
  }

  Future<bool> assign(String staffId) => _change('assign', {'staffId': staffId}, (api, item, key) => api.assignIncident(
      id: item.id, ifMatch: '"${item.version}"', idempotencyKey: key, body: IncidentAssignment(staffId: staffId)));

  Future<bool> decide(String notes) {
    final (action, reason) = decision!;
    final body = IncidentDecision(decision: action, reasonCode: reason, assignedStaffId: decider?.$1, notes: notes.isEmpty ? null : notes);
    return _change('decide', body.toJson(), (api, item, key) =>
        api.resolveIncident(id: item.id, ifMatch: '"${item.version}"', idempotencyKey: key, body: body));
  }

  void choose({(String, String)? decision, (String, String)? staff}) {
    if (decision != null) this.decision = decision;
    if (staff != null) decider = staff;
    notifyListeners();
  }

  Future<void> checkAlerts() async {
    if (_checking || onAlert == null || !may('listIncidents')) return;
    _checking = true;
    final session = _session!;
    try {
      final page = await client(session).listIncidents(status: 'open', limit: 20);
      if (!_live || !identical(session, _session)) return;
      final fresh = [for (final row in page.items) if (_alerted.add(row.id)) row];
      // Emergencies first; one alert at a time is enough to bring someone to the list.
      final first = fresh.where((x) => x.category == 'sos').firstOrNull ?? fresh.firstOrNull;
      if (first != null) onAlert?.call(first);
    } catch (_) {
      // The next check tries again; the safety centre shows its own errors.
    } finally {
      _checking = false;
    }
  }

  Future<bool> _change(String kind, Object body, Future<Incident> Function(NuqlaClient, Incident, String) send) async {
    final item = incident;
    if (item == null) return false;
    final done = await _run((api, current) async {
      final value = await send(api, item, _keyFor([kind, item.id, item.version, body]));
      if (current()) { _sentBody = null; _take(value); }
    });
    if (done) return true;
    final reason = error;
    await open(item.id);
    error = reason;
    return false;
  }

  void _take(Incident value) {
    _incident = value;
    decision = null;
    decider = value.assignedStaffId == null ? null : (value.assignedStaffId!, value.assignedStaffId == actorId ? 'أنا' : value.assignedStaffName ?? 'موظف');
  }

  /// A lost reply is asked again with the same key, so nothing is sent twice.
  String _keyFor(Object body) {
    final text = jsonEncode(body);
    if (_sentBody != text || _sentKey == null) { _sentBody = text; _sentKey = newRequestKey(); }
    return _sentKey!;
  }

  Future<bool> _run(Future<void> Function(NuqlaClient, bool Function()) work) async {
    if (!_live || busy) return false;
    final generation = ++_generation, session = _session!;
    bool current() => _live && generation == _generation;
    busy = true; error = null; notifyListeners();
    var done = false;
    try { await work(client(session), current); done = current(); }
    catch (e) { if (current()) error = errorMessage(e); }
    finally { if (!_disposed && generation == _generation) { busy = false; notifyListeners(); } }
    return done;
  }

  void _sessionChanged() {
    final next = auth.busy || auth.restoring ? null : auth.session;
    if (_disposed || identical(next, _session)) return;
    if (next != null && next.actorId != _session?.actorId) _alerted.clear();
    _session = next; ++_generation; busy = false; error = null; _link = null; _summary = null; _incident = null;
    decision = null; decider = null; _sentBody = null; _sentKey = null;
    notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true; ++_generation; _timer?.cancel();
    auth.removeListener(_sessionChanged);
    super.dispose();
  }
}
