import 'dart:convert';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../network/request_key.dart';
import '../../shared/error_message.dart';
import '../domain/places_repository.dart';

final class PlacesController extends ChangeNotifier {
  PlacesController(this.repository);
  final PlacesRepository repository;
  List<SavedPlace> items = [];
  String? nextCursor;
  String? error;
  bool busy = false;
  bool _disposed = false;
  String? _pendingBody;
  String? _pendingKey;
  Future<bool> _run(Future<void> Function() action) async {
    if (busy || _disposed) return false;
    busy = true; error = null; notifyListeners();
    try { await action(); return true; }
    catch (e) { error = errorMessage(e); return false; }
    finally { busy = false; if (!_disposed) notifyListeners(); }
  }
  Future<void> load({bool more = false}) async {
    if (more && nextCursor == null) return;
    await _run(() async {
      final page = await repository.list(cursor: more ? nextCursor : null);
      items = more ? [...items, ...page.items] : page.items;
      nextCursor = page.nextCursor;
    });
  }
  Future<bool> save(SavePlace input, {SavedPlace? previous}) => _run(() async {
    if (previous == null) {
      final payload = jsonEncode(input.toJson());
      if (_pendingBody != payload) { _pendingBody = payload; _pendingKey = newRequestKey(); }
      final created = await repository.save(input, _pendingKey!);
      items = [...items.where((p) => p.id != created.id), created];
      _pendingBody = null; _pendingKey = null;
    } else {
      final updated = await repository.update(previous, input);
      items = items.map((p) => p.id == updated.id ? updated : p).toList();
    }
  });
  Future<bool> delete(SavedPlace place) => _run(() async {
    await repository.delete(place);
    items = items.where((p) => p.id != place.id).toList();
  });
  @override
  void dispose() { _disposed = true; super.dispose(); }
}
