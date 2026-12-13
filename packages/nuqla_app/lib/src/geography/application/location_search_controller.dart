import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/error_message.dart';

final class LocationSearchController extends ChangeNotifier {
  LocationSearchController(this.api);
  final NuqlaClient api;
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
    // A pagination gesture belongs to the displayed query, not a new search.
    if (more && (text != _query || nextCursor == null || busy)) return;
    if (text.length < 2) {
      // Invalidate a pending request even when the replacement query is empty.
      _generation++;
      _query = text;
      items = [];
      nextCursor = null;
      error = null;
      busy = false;
      searched = false;
      _consumedCursors.clear();
      notifyListeners();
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
    try {
      final result = await api.searchLocations(
        body: PlaceQuery(query: text), cursor: cursor, limit: 20,
      );
      if (_disposed || generation != _generation) return;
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
      if (!_disposed && generation == _generation) error = errorMessage(e);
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
    _generation++;
    super.dispose();
  }
}
