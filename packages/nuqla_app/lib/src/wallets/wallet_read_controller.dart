import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../shared/error_message.dart';

/// No write operations. Each screen load has a generation fence, and auth
/// transitions synchronously invalidate all balance and history data.
final class WalletReadController extends ChangeNotifier {
  WalletReadController(this.api, this.auth, this.role) {
    _session = auth.session;
    auth.addListener(_authChanged);
  }
  final NuqlaClient api;
  final AuthController auth;
  final String role;
  Session? _session;
  int _generation = 0;
  bool _disposed = false;
  bool busy = false;
  String? error;
  Wallet? _wallet;
  List<LedgerEntry> _entries = const [];
  String? _next;
  String? _cursor;
  final List<String?> _back = [];

  bool get canRead => !_disposed && !auth.busy && !auth.restoring &&
      _session != null && identical(auth.session, _session) &&
      _session!.role == role && (role == 'rider' || role == 'captain') &&
      _session!.expiresAt.isAfter(DateTime.now().toUtc());
  Wallet? get wallet => canRead && !busy && error == null ? _wallet : null;
  List<LedgerEntry> get entries => canRead && !busy && error == null
      ? List.unmodifiable(_entries) : const [];
  bool get hasNext => canRead && !busy && error == null && _next != null;
  bool get hasPrevious => canRead && !busy && _back.isNotEmpty;

  void _authChanged() {
    if (_disposed) return;
    final next = auth.busy || auth.restoring ? null : auth.session;
    if (!identical(next, _session) || !canRead) {
      _session = next;
      reset();
    }
  }
  void reset() {
    if (_disposed) return;
    ++_generation;
    busy = false;
    error = null;
    _wallet = null;
    _entries = const [];
    _next = null;
    _cursor = null;
    _back.clear();
    notifyListeners();
  }
  bool _current(int generation) => canRead && generation == _generation;

  Future<void> loadWallet() async {
    reset();
    if (!canRead) return;
    final generation = ++_generation;
    busy = true;
    notifyListeners();
    try {
      final result = await api.getWallet();
      if (!_current(generation)) return;
      if (result.id.toLowerCase() != _session!.actorId.toLowerCase() ||
          result.version < 1 || result.available.currency != 'YER' ||
          result.held.currency != 'YER' || result.available.minorUnits < 0 ||
          result.held.minorUnits < 0) throw const FormatException('Invalid wallet projection');
      _wallet = result;
    } catch (e) {
      if (_current(generation)) error = errorMessage(e);
    } finally {
      if (!_disposed && generation == _generation) {
        busy = false;
        notifyListeners();
      }
    }
  }

  Future<void> loadHistory() async {
    reset();
    await _loadPage(null);
  }

  Future<void> nextPage() async {
    if (!hasNext) return;
    final next = _next;
    final previous = _cursor;
    final generation = _generation + 1;
    await _loadPage(next);
    if (_current(generation) && error == null) _back.add(previous);
  }

  Future<void> previousPage() async {
    if (!hasPrevious) return;
    final previous = _back.last;
    final generation = _generation + 1;
    await _loadPage(previous);
    if (_current(generation) && error == null) _back.removeLast();
  }

  Future<void> _loadPage(String? cursor) async {
    if (!canRead || busy) return;
    final generation = ++_generation;
    _entries = const [];
    _next = null;
    error = null;
    busy = true;
    notifyListeners();
    try {
      final page = await api.listLedgerEntries(cursor: cursor, limit: 4);
      if (!_current(generation)) return;
      final ids = <String>{};
      if (page.items.length > 4 || page.items.any((e) =>
          !ids.add(e.id.toLowerCase()) || e.amount.currency != 'YER' ||
          e.amount.minorUnits <= 0 || !['credit','debit'].contains(e.direction) ||
          !['funding','transfer','hold','release','payment','earning','payout','refund'].contains(e.kind)) ||
          (page.nextCursor != null &&
            (page.items.isEmpty || page.nextCursor == cursor ||
              _back.contains(page.nextCursor)))) {
        throw const FormatException('Invalid ledger page');
      }
      _entries = List.unmodifiable(page.items);
      _next = page.nextCursor;
      _cursor = cursor;
    } catch (e) {
      if (_current(generation)) error = errorMessage(e);
    } finally {
      if (!_disposed && generation == _generation) {
        busy = false;
        notifyListeners();
      }
    }
  }

  @override
  void dispose() {
    _disposed = true;
    ++_generation;
    auth.removeListener(_authChanged);
    super.dispose();
  }
}
