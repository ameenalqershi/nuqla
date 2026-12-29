import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../pricing/application/control_pricing_controller.dart';
import '../../shell/session_gate.dart';
import 'vehicle_category_controller.dart';

/// The three categories that the original rows stand for. They are found by
/// their configured IDs, so the order of the list never decides a row.
final class ScopedCategories {
  ScopedCategories(this._categories, this.gate, this.scope, {required this.redraw}) {
    _categories.suspendSession();
    gate.follow((session) {
      _forget();
      _names = const [];
      // Cancel the old subscription before the completed session is admitted.
      _categories.suspendSession();
      if (session != null) _categories.resumeSession(session);
    });
  }

  final VehicleCategoryController _categories;
  final SessionGate gate;
  final ControlPricingScope? scope;
  final void Function() redraw;
  int _generation = 0;
  bool _complete = false;
  bool loading = false;
  List<String?> _names = const [];

  /// What a category is called now; the drawn name while that is not known.
  String nameAt(int index) => _names.elementAtOrNull(index) ?? const ['اقتصادي', 'تاكسي', 'عائلي'][index];

  void _forget() {
    ++_generation;
    _complete = false;
    loading = false;
  }

  void reset() {
    _forget();
    _categories.reset();
  }

  bool select(String id) => _categories.select(id);

  /// Every category that was read, for checks such as a repeated name.
  List<VehicleCategory> get all => gate.open ? _categories.items : const [];

  Future<void> load() async {
    reset();
    if (!gate.open || !_categories.canList) return;
    final generation = _generation;
    bool current() => gate.open && generation == _generation;
    loading = true;
    redraw();
    try {
      await _categories.load();
      // Inspect every page before publishing; fail closed on a bounded result.
      for (var pages = 1; _categories.hasMore && pages < 20; pages++) {
        if (!current()) return;
        await _categories.load(more: true);
      }
      if (!current()) return;
      _complete = _categories.loaded && _categories.error == null && !_categories.hasMore;
    } finally {
      if (generation == _generation) {
        loading = false;
        if (_complete) _names = [for (var i = 0; i < 3; i++) at(i)?.name];
        redraw();
      }
    }
  }

  VehicleCategory? at(int index) {
    final scope = this.scope;
    if (!gate.open ||
        !_complete ||
        loading ||
        scope == null ||
        !scope.valid ||
        !_categories.canList ||
        _categories.busy ||
        _categories.error != null ||
        index < 0 ||
        index > 2)
      return null;
    final id = scope.categoryIds[index];
    return _categories.items.where((c) => c.id.toLowerCase() == id).firstOrNull;
  }
}
