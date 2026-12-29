import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../shared/error_message.dart';
import '../shared/list_filter.dart';

/// The customers this staff member may see, three at a time as drawn on screen 09.
final class RiderDirectory extends ChangeNotifier {
  RiderDirectory(this.auth, this.client) : _session = auth.session {
    auth.addListener(_sessionChanged);
  }
  static const pageSize = 3;
  static final _cursorShape = RegExp(r'^[0-9a-f]{32}$');
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  bool _disposed = false, busy = false;
  int _generation = 0;
  String? error, _cursor, _next;
  final _back = <String?>[];
  ListFilter filter = ListFilter();
  List<RiderAdminSummary> _rows = const [];
  RiderAdminSummary? _selected;
  Wallet? _wallet;

  bool get _live => !_disposed && !auth.busy && !auth.restoring && _session != null && identical(_session, auth.session) && _session!.role == 'control';
  bool may(String permission) => _live && _session!.permissions.contains(permission);
  bool get canList => may('cus-01.listRiders');
  List<RiderAdminSummary> get rows => canList ? _rows : const [];
  RiderAdminSummary? get selected => may('cus-01.getRider') ? _selected : null;

  bool get canReadWallet => may('pay-01.getRiderWallet');
  /// Null when it could not be read.
  Wallet? get wallet => canReadWallet && selected != null ? _wallet : null;

  Future<void> load([ListFilter? next]) async {
    filter = next ?? ListFilter();
    _back.clear(); _cursor = null; _next = null; _selected = null;
    ++_generation; busy = false;
    if (!canList) { _rows = const []; if (!_disposed) notifyListeners(); return; }
    await _read(null);
  }

  /// Nobody moved down the list, so reading it again keeps its place.
  bool get atTop => canList && !busy && _back.isEmpty;

  /// Reads the customer in front again.
  Future<void> again() async {
    if (selected case final shown? when !busy) await open(shown.profile.id);
  }

  bool get hasNext => !busy && _next != null;
  Future<void> next() async {
    final from = _cursor, to = _next;
    if (!busy && to != null && await _read(to)) _back.add(from);
  }

  Future<void> previous() async {
    if (!busy && _back.isNotEmpty && await _read(_back.last)) _back.removeLast();
  }

  Future<bool> _read(String? cursor) => _run((api) async {
    final page = await api.listRiders(cursor: cursor, limit: pageSize, cityId: filter.city?.id, status: filter.status, query: filter.query);
    final following = page.nextCursor;
    if (page.items.length > pageSize || page.items.map((r) => r.profile.id).toSet().length != page.items.length ||
        following != null && (!_cursorShape.hasMatch(following) || following == cursor || page.items.isEmpty)) {
      throw const FormatException('Invalid customer page');
    }
    return () { _rows = List.unmodifiable(page.items); _cursor = cursor; _next = following; };
  });

  /// Reads the customer again, so that the page and any decision start from current facts.
  Future<bool> open(String id) => _run((api) async {
    final rider = await api.getRider(id: id);
    if (rider.profile.id != id) throw const FormatException('Invalid customer');
    Wallet? balance;
    // The customer's page opens even when the balance cannot be read.
    if (canReadWallet) {
      try { balance = await api.getRiderWallet(id: id); } on ApiException catch (_) {}
      if (balance != null && balance.id != id) throw const FormatException('Invalid wallet');
    }
    return () { _selected = rider; _wallet = balance; };
  });

  Future<bool> _run(Future<VoidCallback> Function(NuqlaClient) read) async {
    if (!_live) return false;
    final generation = ++_generation;
    bool current() => _live && generation == _generation;
    busy = true; error = null; notifyListeners();
    try {
      final apply = await read(client(_session!));
      if (!current()) return false;
      apply();
      return true;
    } catch (e) {
      if (current()) {
        error = errorMessage(e);
        // Withdrawn access must not leave earlier personal data on screen.
        if (e is ApiException && const [401, 403].contains(e.statusCode)) { _rows = const []; _selected = null; }
      }
      return false;
    } finally {
      if (!_disposed && generation == _generation) { busy = false; notifyListeners(); }
    }
  }

  void _sessionChanged() {
    final next = auth.busy || auth.restoring ? null : auth.session;
    if (_disposed || identical(next, _session)) return;
    _session = next; ++_generation; busy = false; error = null;
    _rows = const []; _selected = null; _cursor = null; _next = null; _back.clear(); filter = ListFilter();
    notifyListeners();
  }

  @override
  void dispose() { _disposed = true; ++_generation; auth.removeListener(_sessionChanged); super.dispose(); }
}
