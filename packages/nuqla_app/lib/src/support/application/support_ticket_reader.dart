import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/error_message.dart';

/// Read-only state for the original support list/detail journeys.
/// Runtime owns session binding, synchronous logout invalidation and route reset.
final class SupportTicketReader extends ChangeNotifier {
  SupportTicketReader(this.api, {
    required Stream<Session?> sessionChanges,
    Session? initialSession,
  }) {
    _acceptSession(initialSession);
    _subscription = sessionChanges.listen(bindSession,
      onError: (Object _) => bindSession(null), onDone: () => bindSession(null));
  }

  final NuqlaClient api;
  late final StreamSubscription<Session?> _subscription;
  String? _role;
  Set<String> _permissions = const {};
  int _generation = 0;
  bool _disposed = false;
  List<Ticket> _items = const [];
  Ticket? _selected;
  String? _cursor;
  String? _status, _requesterId;
  final Set<String> _seenCursors = {};
  bool busy = false;
  bool loaded = false;
  String? error;

  List<Ticket> get items => _items;
  Ticket? get selected => _selected;
  bool get hasMore => _cursor != null;
  bool get empty => loaded && !busy && error == null && _items.isEmpty;
  bool get canList => _allows('listTickets');
  bool get canGet => _allows('getTicket');

  bool _allows(String op) => !_disposed &&
      (_role == 'rider' || _role == 'captain' ||
       (_role == 'control' && _permissions.contains('eng-02.$op')));
  bool _current(int generation) => !_disposed && generation == _generation;

  void _acceptSession(Session? session) {
    _role = session == null || session.actorId.isEmpty ? null : session.role;
    _permissions = _role == 'control'
        ? Set.unmodifiable(session!.permissions) : const {};
  }

  void bindSession(Session? session) {
    if (_disposed) return;
    _acceptSession(session);
    reset();
  }

  Future<void> load({bool more = false, String? status, String? requesterId}) async {
    if (!more) { _status = status; _requesterId = requesterId; }
    if (!canList || (more && (busy || _cursor == null))) return;
    final cursor = more ? _cursor : null;
    final generation = ++_generation;
    if (!more) _clear();
    _selected = null;
    busy = true;
    error = null;
    notifyListeners();
    if (!_current(generation) || !canList) return;
    try {
      final page = await api.listTickets(cursor: cursor, limit: 25, status: _status, requesterId: _requesterId);
      if (!_current(generation)) return;
      final ids = _items.map((t) => t.id).toSet();
      final next = page.nextCursor;
      if (page.items.length > 25 ||
          (next != null && (next.isEmpty || page.items.isEmpty ||
            next == cursor || _seenCursors.contains(next)))) {
        throw const FormatException('Invalid support page');
      }
      for (final ticket in page.items) {
        if (!ids.add(ticket.id) || ticket.version < 1) {
          throw const FormatException('Invalid support ticket');
        }
      }
      if (cursor != null) _seenCursors.add(cursor);
      _items = List.unmodifiable([..._items, ...page.items]);
      _cursor = next;
      loaded = true;
    } catch (e) {
      if (_current(generation)) _fail(e);
    } finally {
      if (_current(generation)) {
        busy = false;
        notifyListeners();
      }
    }
  }

  /// Details may be entered directly through an approved route, but only the
  /// backend can authorize the requested resource. Never fabricate a ticket.
  Future<void> open(String id) async {
    if (!canGet || id.isEmpty) return;
    final generation = ++_generation;
    _selected = null;
    busy = true;
    error = null;
    notifyListeners();
    if (!_current(generation) || !canGet) return;
    try {
      final ticket = await api.getTicket(id: id);
      if (!_current(generation)) return;
      final previous = _items.where((t) => t.id == id).firstOrNull;
      if (ticket.id != id || ticket.version < 1 ||
          (previous != null && ticket.version < previous.version)) {
        throw const FormatException('Inconsistent support detail');
      }
      _selected = ticket;
      _items = List.unmodifiable(_items.map((t) => t.id == id ? ticket : t));
    } catch (e) {
      if (_current(generation)) _fail(e);
    } finally {
      if (_current(generation)) {
        busy = false;
        notifyListeners();
      }
    }
  }

  /// Nothing below the first page was read.
  bool get atTop => _seenCursors.isEmpty;

  /// Reads the open ticket again without taking it off the screen, whatever the network does.
  /// True when it changed.
  Future<bool> again() async {
    final shown = _selected;
    if (shown == null || busy || !canGet) return false;
    final generation = _generation;
    try {
      final ticket = await api.getTicket(id: shown.id);
      if (!_current(generation) || busy || !identical(shown, _selected) || ticket.id != shown.id ||
          ticket.version < shown.version ||
          ticket.version == shown.version && ticket.messages.length == shown.messages.length) return false;
      _selected = ticket;
      _items = List.unmodifiable(_items.map((t) => t.id == ticket.id ? ticket : t));
      notifyListeners();
      return true;
    } catch (_) {
      return false;
    }
  }

  void _clear() {
    _items = const [];
    _selected = null;
    _cursor = null;
    _seenCursors.clear();
    loaded = false;
  }

  void _fail(Object e) {
    _clear();
    if (e is ApiException && e.statusCode == 401) _acceptSession(null);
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
