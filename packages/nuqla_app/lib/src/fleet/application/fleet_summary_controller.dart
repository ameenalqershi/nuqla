import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../authentication/application/auth_controller.dart';

/// Live counts beside the captain and vehicle menus. A missing permission or a
/// failed read leaves the count absent; nothing is estimated.
final class FleetSummaryController extends ChangeNotifier {
  FleetSummaryController(this.auth, this.client) {
    auth.addListener(_sessionChanged);
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _owner;
  FleetManagementSummary? _captains;
  VehicleFleetSummary? _vehicles;
  bool _disposed = false;
  int _generation = 0;

  bool get _live => !_disposed && !auth.busy && !auth.restoring && _owner != null && identical(_owner, auth.session);
  FleetManagementSummary? get captains => _live ? _captains : null;
  VehicleFleetSummary? get vehicles => _live ? _vehicles : null;

  Future<void> loadCaptains() => _load('cap-01.getFleetManagementSummary', () => _captains = null, (api) async {
    final value = await api.getFleetManagementSummary();
    return () => _captains = value;
  });
  Future<void> loadVehicles() => _load('cap-01.getVehicleFleetSummary', () => _vehicles = null, (api) async {
    final value = await api.getVehicleFleetSummary();
    return () => _vehicles = value;
  });

  Future<void> _load(String permission, VoidCallback clear, Future<VoidCallback> Function(NuqlaClient) read) async {
    final session = auth.session;
    if (_disposed ||
        auth.busy ||
        auth.restoring ||
        session == null ||
        session.role != 'control' ||
        !session.permissions.contains(permission))
      return;
    final generation = ++_generation;
    _owner = session;
    clear();
    try {
      final publish = await read(client(session));
      if (_live && generation == _generation) {
        publish();
        notifyListeners();
      }
    } catch (_) {
      // The menu keeps its own error handling; a count is never required.
    }
  }

  void _sessionChanged() {
    if (_disposed || identical(_owner, auth.session)) return;
    ++_generation;
    _owner = null;
    _captains = null;
    _vehicles = null;
  }

  @override
  void dispose() {
    _disposed = true;
    ++_generation;
    auth.removeListener(_sessionChanged);
    super.dispose();
  }
}
