import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../authentication/application/auth_controller.dart';
import '../../shared/error_message.dart';

/// Read and change only the authenticated captain's persisted availability.
/// Never use the mock screen's state or a guessed resource version.
final class CaptainDutyController extends ChangeNotifier {
  CaptainDutyController(this.api, this.auth) : _session = auth.session {
    auth.addListener(_authChanged);
  }
  final NuqlaClient api;
  final AuthController auth;
  Session? _session;
  Captain? _data;
  int _epoch = 0;
  bool _disposed = false;
  bool busy = false;
  String? error;
  bool get live => !_disposed && !auth.busy && !auth.restoring &&
      _session?.role == 'captain' && identical(auth.session, _session);
  Captain? get data => live ? _data : null;
  void _authChanged() {
    if (_disposed) return;
    final next = auth.busy || auth.restoring ? null : auth.session;
    if (!identical(next, _session)) {
      _session = next; ++_epoch; _data = null; busy = false; error = null;
      notifyListeners();
    }
  }
  void invalidate() {
    if (_disposed) return;
    ++_epoch; _data = null; busy = false; error = null;
    notifyListeners();
  }
  Future<bool> load() => _run(api.getCaptain);
  Future<bool> setOnline(bool online) async {
    final current = data;
    if (busy || current == null) return false;
    final target = online ? 'online' : 'offline';
    return _run(() async {
      final result = await api.setAvailability(body: Availability(state: target),
          ifMatch: '"${current.version}"');
      if (result.availability != target || result.version <= current.version) {
        throw const FormatException('Unexpected duty receipt');
      }
      return result;
    });
  }
  /// A break pauses new offers. The server only pauses a working captain, so one who has
  /// stopped is first put back to work; a refused break leaves the state the server holds.
  Future<bool> startBreak(Duration length, {required bool automatic}) async {
    final current = data;
    if (busy || current == null || !['offline', 'online'].contains(current.availability)) return false;
    if (current.availability == 'offline' && !await setOnline(true)) return false;
    return _run(() async {
      final result = await api.setAvailability(ifMatch: '"${_data!.version}"', body: Availability(state: 'break',
          breakUntil: appClock.now().toUtc().add(length), resumeMode: automatic ? 'automatic' : 'manual'));
      if (result.availability != 'break') throw const FormatException('Unexpected duty receipt');
      return result;
    });
  }
  /// Null ends the homeward mode.
  Future<bool> setHomeward(HomewardMode? mode) async {
    final current = data;
    if (busy || current == null || mode == null && current.homeward == null) return false;
    final body = mode ?? HomewardMode(destination: current.homeward!.destination, until: current.homeward!.until, enabled: false);
    return _run(() async {
      final result = await api.setHomewardMode(body: body, ifMatch: '"${current.version}"');
      if (result.enabled != body.enabled) throw const FormatException('Unexpected homeward receipt');
      return api.getCaptain();
    });
  }
  Future<bool> _run(Future<Captain> Function() work) async {
    if (!live || busy) return false;
    final generation = _epoch;
    busy = true; error = null; notifyListeners();
    try {
      if (!live || generation != _epoch) return false;
      final result = await work();
      if (!live || generation != _epoch) return false;
      if (result.id != _session!.actorId || result.version < 1 ||
          !['offline','online','break','busy'].contains(result.availability) ||
          (_data != null && result.version < _data!.version)) {
        throw const FormatException('Unexpected captain projection');
      }
      _data = result; return true;
    } catch (e) {
      if (live && generation == _epoch) {
        _data = null; error = errorMessage(e);
        // A refusal the server gave changed nothing there: show the state it holds, with the
        // reason, rather than an unknown state.
        if (e is ApiException && const {400, 403, 409, 412, 422}.contains(e.statusCode)) {
          try {
            final held = await api.getCaptain();
            if (live && generation == _epoch && held.id == _session!.actorId && held.version >= 1 &&
                ['offline','online','break','busy'].contains(held.availability)) { _data = held; }
          } catch (_) { /* the state stays unknown */ }
        }
      }
      return false;
    } finally {
      if (live && generation == _epoch) { busy = false; notifyListeners(); }
    }
  }
  @override
  void dispose() {
    _disposed = true; ++_epoch; _data = null;
    auth.removeListener(_authChanged);
    super.dispose();
  }
}
