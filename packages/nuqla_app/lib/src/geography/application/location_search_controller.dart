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
  Future<void> search(String query, {bool more = false}) async {
    final text = query.trim();
    if (_disposed || text.length < 2 || (more && (nextCursor == null || busy))) return;
    final generation = ++_generation;
    final cursor = more && _query == text ? nextCursor : null;
    _query = text; busy = true; error = null;
    if (!more) { items = []; nextCursor = null; }
    notifyListeners();
    try {
      final result = await api.searchLocations(body: PlaceQuery(query: text), cursor: cursor, limit: 20);
      if (_disposed || generation != _generation) return;
      items = cursor == null ? result.items : [...items, ...result.items];
      nextCursor = result.nextCursor; searched = true;
    } catch (e) {
      if (!_disposed && generation == _generation) error = errorMessage(e);
    } finally {
      if (!_disposed && generation == _generation) { busy = false; notifyListeners(); }
    }
  }
  @override
  void dispose() { _disposed = true; _generation++; super.dispose(); }
}
