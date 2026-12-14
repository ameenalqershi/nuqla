import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';

import '../../authentication/application/auth_controller.dart';
import '../../shared/error_message.dart';

/// Pickup evidence for the original rider flow and PRC's confirmedPickup
/// callback. Resolving a pin is not confirmation. The host must display the
/// returned canonical address AND its point (which may differ from the pin)
/// before the user explicitly confirms that exact candidate.
/// No default point, persistence, automatic GPS or production registration.
/// Server fare authorization still independently validates the address.
final class ConfirmedPickupController extends ChangeNotifier {
  ConfirmedPickupController(this.api, this.auth) {
    _session = auth.session;
    auth.addListener(_sessionChanged);
  }

  final NuqlaClient api;
  final AuthController auth;
  Session? _session;
  GeoPoint? _selectedPoint;
  Address? _candidate;
  Address? _confirmed;
  String? _error;
  bool _busy = false;
  bool _disposed = false;
  int _generation = 0;

  GeoPoint? get selectedPoint => _selectedPoint;
  Address? get candidate => _allowed ? _candidate : null;
  String? get error => _error;
  bool get busy => _busy;

  bool get _allowed => !_disposed && !auth.busy && _session != null &&
      _session!.role == 'rider' && identical(_session, auth.session);

  bool _current(int generation) => _allowed && generation == _generation;

  void _sessionChanged() {
    if (_disposed) return;
    if (!identical(_session, auth.session) || auth.busy || !_allowed) {
      _session = auth.session;
      clear();
    }
  }

  static bool _valid(GeoPoint p) => p.latitude.isFinite &&
      p.longitude.isFinite && p.latitude >= -90 && p.latitude <= 90 &&
      p.longitude >= -180 && p.longitude <= 180;

  static bool _same(GeoPoint? a, GeoPoint b) => a != null &&
      a.latitude == b.latitude && a.longitude == b.longitude;

  /// A moved pin immediately invalidates a previous confirmation or lookup.
  void select(GeoPoint point) {
    if (_disposed) return;
    if (!_allowed || !_valid(point)) {
      clear();
      return;
    }
    if (_same(_selectedPoint, point)) return;
    _reset(point);
  }

  Future<void> resolveSelected() async {
    if (_disposed) return;
    final point = _selectedPoint;
    if (!_allowed || point == null) {
      clear();
      return;
    }
    final generation = ++_generation;
    _candidate = null;
    _confirmed = null;
    _error = null;
    _busy = true;
    notifyListeners();
    if (!_current(generation)) return;
    try {
      final result = await api.reverseGeocode(body: point);
      if (!_current(generation)) return;
      if (!_valid(result.point) ||
          result.id == '00000000-0000-0000-0000-000000000000' ||
          result.label.trim().isEmpty || result.formattedAddress.trim().isEmpty) {
        _error = 'تعذّر التحقق من عنوان الانطلاق.';
        return;
      }
      _candidate = result;
    } catch (e) {
      if (_current(generation)) _error = errorMessage(e);
    } finally {
      if (_current(generation)) {
        _busy = false;
        notifyListeners();
      }
    }
  }

  /// Only the candidate actually displayed from the current response is valid.
  /// Do not reconstruct it from a label, previous selection or raw coordinates.
  bool confirm(Address displayed) {
    if (!_allowed || _busy || !identical(displayed, _candidate)) return false;
    _confirmed = displayed;
    notifyListeners();
    return _allowed && identical(_confirmed, displayed);
  }

  /// Signature used by RiderFareQualification.confirmedPickup. The session
  /// object must be the same live one used to confirm the pickup.
  Future<Address?> confirmedPickup(Session session) async =>
      _allowed && identical(session, _session) ? _confirmed : null;

  /// Host clears when abandoning the pickup/booking draft or changing account.
  /// Preserve the confirmed value only within the same active booking flow.
  void clear() {
    if (!_disposed) _reset(null);
  }

  void _reset(GeoPoint? point) {
    _generation++;
    _selectedPoint = point;
    _candidate = null;
    _confirmed = null;
    _error = null;
    _busy = false;
    notifyListeners();
  }

  @override
  void dispose() {
    auth.removeListener(_sessionChanged);
    _disposed = true;
    _generation++;
    _session = null;
    _selectedPoint = null;
    _candidate = null;
    _confirmed = null;
    _error = null;
    _busy = false;
    super.dispose();
  }
}
