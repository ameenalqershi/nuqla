import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

/// Staff complete a stuck in-progress trip at the booked estimate. The server
/// alone decides whether the trip is stuck (meter invalidated or the captain
/// silent too long) and refuses otherwise; that refusal is shown as sent. A
/// command whose reply was lost is retried with the same key for the same trip
/// revision, so it can never complete twice.
final class StaffCompletionController extends ChangeNotifier {
  StaffCompletionController(this.auth, this.client) : _session = auth.session {
    auth.addListener(_sessionChanged);
  }

  static const reason = 'meter_unavailable';
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  bool _disposed = false, busy = false;
  int _generation = 0;
  String? error, _key, _keyFor;

  bool get permitted =>
      !_disposed &&
      !auth.busy &&
      !auth.restoring &&
      _session != null &&
      identical(_session, auth.session) &&
      _session!.role == 'control' &&
      _session!.permissions.contains('trp-01.transitionTrip');
  bool eligible(Trip? t) => permitted && t != null && t.paymentMethod.kind == 'cash' && t.status == 'inProgress';
  bool canComplete(Trip? t) => eligible(t) && !busy;

  /// True only after the server completed this exact trip revision.
  Future<bool> complete(Trip t) async {
    if (!canComplete(t)) return false;
    final generation = ++_generation, session = _session!, revision = '${t.id}:${t.version}';
    if (_keyFor != revision) {
      _key = newRequestKey();
      _keyFor = revision;
    }
    final key = _key!;
    busy = true;
    error = null;
    notifyListeners();
    bool current() => permitted && generation == _generation;
    try {
      final result = await client(session).transitionTrip(
        id: t.id,
        body: const TripAction(action: 'complete', reasonCode: reason),
        idempotencyKey: key,
        ifMatch: '"${t.version}"',
      );
      if (!current()) return false;
      if (result.id != t.id ||
          result.status != 'completed' ||
          result.version != t.version + 1 ||
          result.finalFare == null) {
        throw const FormatException('Invalid completion result');
      }
      _key = _keyFor = null;
      return true;
    } catch (e) {
      if (current()) {
        error = errorMessage(e);
        // A definite answer ends this attempt; a lost reply keeps the key.
        if (e is ApiException) _key = _keyFor = null;
      }
      return false;
    } finally {
      if (current()) busy = false;
      if (!_disposed) notifyListeners();
    }
  }

  void _sessionChanged() {
    final next = auth.busy || auth.restoring ? null : auth.session;
    if (_disposed || identical(next, _session)) return;
    _session = next;
    ++_generation;
    busy = false;
    error = null;
    _key = _keyFor = null;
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
