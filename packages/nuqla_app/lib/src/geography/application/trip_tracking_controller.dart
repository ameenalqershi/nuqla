import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';

import '../../shared/error_message.dart';

/// Explicit REST refreshes only. The host must clear this controller on
/// logout, session rotation, reassignment, or leaving the authorized trip.
/// No background polling, persistent GPS cache or synthetic route.
/// The two REST responses are not an atomic server snapshot.
final class TripTrackingController extends ChangeNotifier {
  TripTrackingController(this.api);

  final NuqlaClient api;
  String? _tripId;
  LocationUpdate? _location;
  TripRoute? _route;
  String? _error;
  bool _busy = false;
  bool _disposed = false;
  int _generation = 0;

  String? get tripId => _tripId;
  LocationUpdate? get location => _location;
  TripRoute? get route => _route;
  String? get error => _error;
  bool get busy => _busy;

  Future<void> load(String tripId) async {
    if (_disposed) return;
    final id = tripId.trim();
    if (id.isEmpty) {
      clear();
      return;
    }
    final generation = ++_generation;
    _tripId = id;
    _location = null;
    _route = null;
    _error = null;
    _busy = true;
    notifyListeners();
    // A listener may synchronously revoke the selection.
    if (!_current(generation)) return;
    try {
      // Both endpoints authorize independently. Publish neither if either
      // request fails. Route geometry is the server's remaining route,
      // not a polyline fabricated from the returned GPS fix.
      final values = await Future.wait<Object>([
        api.getTripLocation(id: id),
        api.getTripRoute(id: id),
      ], eagerError: true);
      if (!_current(generation)) return;
      final location = values[0] as LocationUpdate;
      final route = values[1] as TripRoute;
      if (route.tripId.toLowerCase() != id.toLowerCase()) {
        _error = 'تعذّر التحقق من مسار الرحلة.';
        return;
      }
      _location = location;
      _route = route;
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
    final id = _tripId;
    if (id != null && !_busy && !_disposed) await load(id);
  }

  void clear() {
    if (_disposed) return;
    _generation++;
    _tripId = null;
    _location = null;
    _route = null;
    _error = null;
    _busy = false;
    notifyListeners();
  }

  bool _current(int generation) => !_disposed && generation == _generation;

  @override
  void dispose() {
    _disposed = true;
    _generation++;
    _tripId = null;
    _location = null;
    _route = null;
    _error = null;
    _busy = false;
    super.dispose();
  }
}
