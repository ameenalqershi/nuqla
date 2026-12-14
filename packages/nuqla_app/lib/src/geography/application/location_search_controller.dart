import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/error_message.dart';
import '../../authentication/application/auth_controller.dart';

final class LocationSearchController extends ChangeNotifier {
  // The original-screen host should supply its own AuthController.
  // Unbound use requires explicit clear on every authentication transition.
  LocationSearchController(this.api, {AuthController? auth}) : _auth = auth {
    _session = _auth?.session;
    _auth?.addListener(_sessionChanged);
  }
  final NuqlaClient api;
  final AuthController? _auth;
  Session? _session;

  bool get _sessionUsable => _auth == null ||
      (_session != null && identical(_auth.session, _session) && !_auth.busy);

  void _sessionChanged() {
    if (_disposed) return;
    final session = _auth?.session;
    if (!identical(session, _session) || _auth!.busy) {
      _session = session;
      clear();
    }
  }

  /// Called by the original text field when its normalized value changes.
  /// Never starts a request; search remains an explicit user action.
  void queryChanged(String query) {
    if (_disposed || query.trim() == _query) return;
    _reset(query.trim());
  }

  void clear() {
    if (!_disposed) _reset('');
  }

  void _reset(String text) {
    _generation++;
    _query = text;
    items = [];
    nextCursor = null;
    error = null;
    busy = false;
    searched = false;
    _consumedCursors.clear();
    notifyListeners();
  }

  bool _current(int generation) =>
      !_disposed && generation == _generation && _sessionUsable;
  List<Address> items = [];
  String? nextCursor;
  String? error;
  bool busy = false;
  bool searched = false;
  bool _disposed = false;
  int _generation = 0;
  String _query = '';
  final Set<String> _consumedCursors = {};

  Future<void> search(String query, {bool more = false}) async {
    final text = query.trim();
    if (_disposed) return;
    if (!_sessionUsable) {
      clear();
      return;
    }
    // A pagination gesture belongs to the displayed query, not a new search.
    if (more && (text != _query || nextCursor == null || busy)) return;
    if (text.length < 2) {
      // Invalidate a pending request even when the replacement query is empty.
      _reset(text);
      return;
    }
    final generation = ++_generation;
    final cursor = more ? nextCursor : null;
    _query = text;
    busy = true;
    error = null;
    if (!more) {
      items = [];
      nextCursor = null;
      searched = false;
      _consumedCursors.clear();
    }
    notifyListeners();
    // A listener may clear the query or revoke the session synchronously.
    if (!_current(generation)) return;
    try {
      final result = await api.searchLocations(
        body: PlaceQuery(query: text), cursor: cursor, limit: 20,
      );
      if (!_current(generation)) return;
      final next = result.nextCursor;
      if (next != null &&
          (next.trim().isEmpty || next == cursor || _consumedCursors.contains(next))) {
        // Stop a broken cursor chain; retain the last successful page.
        nextCursor = null;
        error = 'تعذّر متابعة نتائج البحث. أعد البحث.';
        return;
      }
      if (cursor != null) _consumedCursors.add(cursor);
      final seen = <String>{};
      items = List.unmodifiable([
        if (cursor != null) ...items,
        ...result.items,
      ].where((address) => seen.add(address.id)));
      nextCursor = next;
      searched = true;
    } catch (e) {
      // A failed page remains retryable; do not replace successful results.
      if (_current(generation)) error = errorMessage(e);
    } finally {
      if (_current(generation)) {
        busy = false;
        notifyListeners();
      }
    }
  }

  @override
  void dispose() {
    _auth?.removeListener(_sessionChanged);
    _session = null;
    _disposed = true;
    _generation++;
    _query = '';
    items = [];
    nextCursor = null;
    error = null;
    busy = false;
    searched = false;
    _consumedCursors.clear();
    super.dispose();
  }
}
