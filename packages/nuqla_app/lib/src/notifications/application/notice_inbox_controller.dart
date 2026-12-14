import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/error_message.dart';

/// State only. Bind the authoritative session stream and initial session;
/// the original runtime must also invalidate synchronously at logout/account
/// transition start and reset when leaving the notification journey.
/// Read acknowledgments have no timestamp; refresh from the server rather than
/// inventing a local readAt or changing another user's cached data.
final class NoticeInboxController extends ChangeNotifier {
  NoticeInboxController(this.api, {
    required Stream<Session?> sessionChanges,
    Session? initialSession,
  }) {
    _acceptSession(initialSession);
    _subscription = sessionChanges.listen(bindSession, onError: (Object _) {
      bindSession(null);
    }, onDone: () => bindSession(null));
  }
  final NuqlaClient api;
  late final StreamSubscription<Session?> _subscription;
  String? _role;
  Set<String> _permissions = const {};
  List<Notice> _items = const [];
  String? _cursor;
  final Set<String> _usedCursors = {};
  String? error;
  bool busy = false;
  bool loaded = false;
  bool _disposed = false;
  int _generation = 0;

  List<Notice> get items => List.unmodifiable(_items);
  bool get hasMore => _cursor != null;
  bool get empty => loaded && !busy && error == null && _items.isEmpty;

  bool get canList => _allows('listNotifications');
  bool get canRead => _allows('readNotification');

  bool _allows(String operation) => !_disposed &&
      (_role == 'rider' || _role == 'captain' ||
        (_role == 'control' && _permissions.contains('eng-02.$operation')));

  void _acceptSession(Session? session) {
    _role = session == null || session.actorId.isEmpty ? null : session.role;
    _permissions = _role == 'control'
        ? Set.unmodifiable(session!.permissions) : const {};
  }

  /// Runtime may call bindSession(null) immediately when logout begins.
  void bindSession(Session? session) {
    if (_disposed) return;
    _acceptSession(session);
    reset();
  }

  bool _current(int generation) => !_disposed && generation == _generation;

  Future<void> load({bool more = false}) async {
    if (!canList || (more && (busy || _cursor == null))) return;
    final generation = ++_generation;
    final cursor = more ? _cursor : null;
    if (!more) _clear();
    busy = true;
    error = null;
    notifyListeners();
    if (!_current(generation) || !canList) return;
    try {
      final page = await api.listNotifications(cursor: cursor, limit: 25);
      if (!_current(generation)) return;
      _accept(page, cursor);
    } catch (e) {
      if (_current(generation)) _fail(e);
    } finally {
      if (_current(generation)) {
        busy = false;
        notifyListeners();
      }
    }
  }

  Future<bool> markRead(String id) async {
    if (!canRead || !canList || busy || !_items.any((n) => n.id == id)) return false;
    final generation = ++_generation;
    busy = true;
    error = null;
    notifyListeners();
    if (!_current(generation) || !canRead || !canList) return false;
    try {
      await api.readNotification(id: id);
      if (!_current(generation)) return false;
      // Do not issue a refresh for an old session after its write completes.
      final page = await api.listNotifications(limit: 25);
      if (!_current(generation)) return false;
      _clear();
      _accept(page, null);
      return true;
    } catch (e) {
      if (_current(generation)) _fail(e);
      return false;
    } finally {
      if (_current(generation)) {
        busy = false;
        notifyListeners();
      }
    }
  }

  void _accept(NoticePage page, String? requested) {
    final ids = _items.map((n) => n.id).toSet();
    final next = page.nextCursor;
    if (page.items.length > 25 ||
        (next != null && (next.isEmpty || page.items.isEmpty ||
          next == requested || _usedCursors.contains(next)))) {
      throw const FormatException('Invalid notice pagination');
    }
    for (final notice in page.items) {
      if (!ids.add(notice.id) ||
          (notice.readAt != null && notice.readAt!.isBefore(notice.createdAt)) ||
          ((notice.resourceId == null) != (notice.resourceKind == null))) {
        throw const FormatException('Invalid notice page');
      }
    }
    if (requested != null) _usedCursors.add(requested);
    _items = List.unmodifiable([..._items, ...page.items]);
    _cursor = next;
    loaded = true;
  }

  void _clear() {
    _items = const [];
    _cursor = null;
    _usedCursors.clear();
    loaded = false;
  }

  void _fail(Object e) {
    // Fail closed: do not display stale private data after auth, transport,
    // or response validation errors. Refresh starts from the first page.
    _clear();
    if (e is ApiException && e.statusCode == 401) {
      _acceptSession(null);
    }
    error = errorMessage(e);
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
    _subscription.cancel();
    _acceptSession(null);
    _clear();
    super.dispose();
  }
}
