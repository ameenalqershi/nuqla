import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';

import '../../authentication/application/auth_controller.dart';
import '../../shared/error_message.dart';

/// Explicit lookup of a selected point. No implicit GPS acquisition, default
/// city, fabricated street name, persistence or background requests.
/// The original screen host owns selection and navigation lifecycle.
final class MapContextController extends ChangeNotifier {
  MapContextController(this.api, this.auth) {
    _session = auth.session;
    auth.addListener(_sessionChanged);
  }

  final NuqlaClient api;
  final AuthController auth;
  Session? _session;
  GeoPoint? _point;
  MapContext? _context;
  String? _error;
  bool _busy = false;
  bool _disposed = false;
  int _generation = 0;

  GeoPoint? get point => _point;
  MapContext? get context => _context;
  String? get error => _error;
  bool get busy => _busy;

  bool get _allowed {
    final session = _session;
    if (session == null || !identical(auth.session, session) || auth.busy) {
      return false;
    }
    return session.role == 'rider' || session.role == 'captain' ||
        (session.role == 'control' &&
            session.permissions.contains('map-01.getMapContext'));
  }

  void _sessionChanged() {
    if (_disposed) return;
    final session = auth.session;
    if (!identical(session, _session) || auth.busy || !_allowed) {
      _session = session;
      clear();
    }
  }

  static bool _same(GeoPoint? a, GeoPoint? b) => a != null && b != null &&
      a.latitude == b.latitude && a.longitude == b.longitude;

  static bool _valid(GeoPoint point) =>
      point.latitude.isFinite && point.longitude.isFinite &&
      point.latitude >= -90 && point.latitude <= 90 &&
      point.longitude >= -180 && point.longitude <= 180;

  bool _current(int generation) =>
      !_disposed && generation == _generation && _allowed;

  /// Invalidate the old context when the original map's selected point changes.
  /// No HTTP call is sent until an explicit resolve.
  void select(GeoPoint? point) {
    if (_disposed) return;
    if (!_allowed || point == null || !_valid(point)) {
      clear();
      return;
    }
    if (_same(_point, point)) return;
    _reset(point);
  }

  Future<void> resolve(GeoPoint point) async {
    if (_disposed) return;
    if (!_allowed) {
      clear();
      return;
    }
    if (!_valid(point)) {
      _reset(null, error: 'إحداثيات الموقع غير صحيحة.');
      return;
    }
    final generation = ++_generation;
    _point = point;
    _context = null;
    _error = null;
    _busy = true;
    notifyListeners();
    if (!_current(generation)) return;
    try {
      final result = await api.getMapContext(body: point);
      if (!_current(generation)) return;
      if (!_same(result.point, point) ||
          result.cityId == '00000000-0000-0000-0000-000000000000' ||
          result.cityName.trim().isEmpty) {
        _error = 'تعذّر التحقق من سياق الموقع.';
        return;
      }
      _context = result;
    } catch (e) {
      if (_current(generation)) _error = errorMessage(e);
    } finally {
      if (_current(generation)) {
        _busy = false;
        notifyListeners();
      }
    }
  }

  Future<void> refresh() async {
    final point = _point;
    if (point != null && !_busy && !_disposed) await resolve(point);
  }

  void clear() {
    if (!_disposed) _reset(null);
  }

  void _reset(GeoPoint? point, {String? error}) {
    _generation++;
    _point = point;
    _context = null;
    _error = error;
    _busy = false;
    notifyListeners();
  }

  @override
  void dispose() {
    auth.removeListener(_sessionChanged);
    _disposed = true;
    _generation++;
    _session = null;
    _point = null;
    _context = null;
    _error = null;
    _busy = false;
    super.dispose();
  }
}
