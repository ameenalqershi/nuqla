import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/error_message.dart';

/// State only; the original Figma runtime owns the screen and must call reset
/// before every session/role/account change (including logout).
/// Read acknowledgments have no timestamp; refresh from the server rather than
/// inventing a local readAt or changing another user's cached data.
final class NoticeInboxController extends ChangeNotifier {
  NoticeInboxController(this.api);
  final NuqlaClient api;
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

  bool _current(int generation) => !_disposed && generation == _generation;

  Future<void> load({bool more = false}) async {
    if (_disposed || (more && (busy || _cursor == null))) return;
    final generation = ++_generation;
    final cursor = more ? _cursor : null;
    if (!more) _clear();
    busy = true;
    error = null;
    notifyListeners();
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
    if (_disposed || busy || !_items.any((n) => n.id == id)) return false;
    final generation = ++_generation;
    busy = true;
    error = null;
    notifyListeners();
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
    _clear();
    super.dispose();
  }
}
