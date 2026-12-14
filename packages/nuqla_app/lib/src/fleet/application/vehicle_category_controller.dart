import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/error_message.dart';

/// Read-only catalog state for original Captain/Control/Rider screens.
/// The runtime must suspend synchronously before auth transitions and resume
/// with the authoritative completed session. No category mapping is inferred
/// from names, ordering or capacity, and this controller performs no writes.
final class VehicleCategoryController extends ChangeNotifier {
  VehicleCategoryController(this.api, {
    required Stream<Session?> sessionChanges,
    Session? initialSession,
  }) : _changes = sessionChanges {
    _acceptSession(initialSession);
    _listen();
  }

  final NuqlaClient api;
  final Stream<Session?> _changes;
  StreamSubscription<Session?>? _subscription;
  int _subscriptionGeneration = 0;
  int _generation = 0;
  bool _disposed = false;
  bool _suspended = false;
  String? _role;
  Set<String> _permissions = const {};
  List<VehicleCategory> _items = const [];
  String? _cursor;
  final _usedCursors = <String>{};
  String? _selectedId;
  bool busy = false;
  bool loaded = false;
  String? error;

  bool get canList => !_disposed && !_suspended &&
      (_role == 'rider' || _role == 'captain' ||
        (_role == 'control' && _permissions.contains('cap-02.listCategories')));
  List<VehicleCategory> get items => canList ? _items : const [];
  bool get hasMore => canList && _cursor != null;
  bool get empty => canList && loaded && !busy && error == null && _items.isEmpty;
  VehicleCategory? get selected {
    if (!canList || busy || error != null) return null;
    for (final item in _items) {
      if (item.id == _selectedId) return item;
    }
    return null;
  }

  bool select(String id) {
    if (!canList || busy || error != null ||
        !_items.any((item) => item.id == id && (_role == 'control' || item.enabled))) {
      return false;
    }
    final generation = _generation;
    _selectedId = id;
    notifyListeners();
    return _current(generation) && selected?.id == id;
  }

  void _acceptSession(Session? session) {
    _role = session == null || session.actorId.isEmpty ? null : session.role;
    _permissions = _role == 'control'
        ? Set.unmodifiable(session!.permissions) : const {};
  }

  void _listen() {
    final generation = ++_subscriptionGeneration;
    bool current() => !_disposed && !_suspended && generation == _subscriptionGeneration;
    void accept(Session? session) {
      if (!current()) return;
      _acceptSession(session);
      reset();
    }
    _subscription = _changes.listen(accept,
        onError: (Object _) => accept(null), onDone: () => accept(null));
  }

  void suspendSession() {
    if (_disposed || _suspended) return;
    _suspended = true;
    ++_subscriptionGeneration;
    final old = _subscription;
    _subscription = null;
    if (old != null) unawaited(old.cancel());
    _acceptSession(null);
    reset();
  }

  void resumeSession(Session session) {
    if (_disposed || !_suspended || !_changes.isBroadcast) return;
    _acceptSession(session);
    _suspended = false;
    _listen();
    reset();
  }

  bool _current(int generation) => canList && generation == _generation;

  Future<void> load({bool more = false}) async {
    if (!canList || (more && (busy || !hasMore))) return;
    final generation = ++_generation;
    final cursor = more ? _cursor : null;
    if (!more) _clear();
    busy = true;
    error = null;
    notifyListeners();
    if (!_current(generation)) return;
    try {
      final page = await api.listCategories(cursor: cursor, limit: 25);
      if (!_current(generation)) return;
      final ids = _items.map((item) => item.id.toLowerCase()).toSet();
      final next = page.nextCursor;
      if (page.items.length > 25 ||
          (next != null && (next.isEmpty || page.items.isEmpty ||
            next == cursor || _usedCursors.contains(next)))) {
        throw const FormatException('Invalid category pagination');
      }
      for (final item in page.items) {
        if (!ids.add(item.id.toLowerCase()) || item.version < 1 ||
            item.seats < 1 || item.name.trim().isEmpty ||
            (_role != 'control' && !item.enabled)) {
          throw const FormatException('Invalid category page');
        }
      }
      if (cursor != null) _usedCursors.add(cursor);
      _items = List.unmodifiable([..._items, ...page.items]);
      _cursor = next;
      loaded = true;
    } catch (e) {
      if (_current(generation)) {
        _clear();
        error = errorMessage(e);
        if (e is ApiException && (e.statusCode == 401 || e.statusCode == 403)) {
          _acceptSession(null);
        }
      }
    } finally {
      if (!_disposed && generation == _generation) {
        busy = false;
        notifyListeners();
      }
    }
  }

  void _clear() {
    _items = const [];
    _cursor = null;
    _usedCursors.clear();
    _selectedId = null;
    loaded = false;
  }

  void reset() {
    if (_disposed) return;
    ++_generation;
    _clear();
    busy = false;
    error = null;
    notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    ++_generation;
    ++_subscriptionGeneration;
    final old = _subscription;
    if (old != null) unawaited(old.cancel());
    _acceptSession(null);
    _clear();
    super.dispose();
  }
}
