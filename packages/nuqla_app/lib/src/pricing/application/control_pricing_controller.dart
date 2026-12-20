import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../authentication/application/auth_controller.dart';
import '../../shared/error_message.dart';

/// Explicit deployment configuration for the three original Control pricing
/// rows. Never infer category identity from labels, order or capacity.
final class ControlPricingScope {
  const ControlPricingScope({
    required this.zoneId,
    required this.economyCategoryId,
    required this.taxiCategoryId,
    required this.familyCategoryId,
  });

  final String zoneId, economyCategoryId, taxiCategoryId, familyCategoryId;
  List<String> get categoryIds => [
    economyCategoryId.toLowerCase(),
    taxiCategoryId.toLowerCase(),
    familyCategoryId.toLowerCase(),
  ];

  static bool _id(String value) =>
      value != '00000000-0000-0000-0000-000000000000' &&
      RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$')
          .hasMatch(value);
  bool get valid => _id(zoneId) &&
      categoryIds.every(_id) && categoryIds.toSet().length == 3;

  static ControlPricingScope? fromEnvironment() {
    const scope = ControlPricingScope(
      zoneId: String.fromEnvironment('NUQLA_CONTROL_PRICING_ZONE_ID'),
      economyCategoryId: String.fromEnvironment('NUQLA_ECONOMY_CATEGORY_ID'),
      taxiCategoryId: String.fromEnvironment('NUQLA_TAXI_CATEGORY_ID'),
      familyCategoryId: String.fromEnvironment('NUQLA_FAMILY_CATEGORY_ID'),
    );
    return scope.valid ? scope : null;
  }
}

/// Read-only, bounded, session-fenced pricing projection. No mutations.
final class ControlPricingController extends ChangeNotifier {
  ControlPricingController(this.api, this.auth, this.scope, {DateTime Function()? now})
      : _now = now ?? appClock.now {
    _session = auth.session;
    auth.addListener(_authChanged);
  }

  final NuqlaClient api;
  final AuthController auth;
  final ControlPricingScope? scope;
  final DateTime Function() _now;
  Session? _session;
  int _generation = 0;
  bool _disposed = false;
  bool busy = false;
  bool loaded = false;
  String? error;
  List<PricingRule?> _rows = const [null, null, null];
  List<PricingRule?> _latest = const [null, null, null];
  int? _selected;
  String? _zone;

  /// Another zone than the configured one, opened from its own screen. Null returns to it.
  String? get shownZone => _zone;
  void showZone(String? zoneId) {
    if (_zone == zoneId) return;
    _zone = zoneId;
    reset();
  }

  bool get canRead => !_disposed && scope?.valid == true &&
      !auth.busy && !auth.restoring && _session != null &&
      identical(auth.session, _session) && _session!.role == 'control' &&
      _session!.permissions.contains('prc-01.listPricing');

  bool _current(int generation) => canRead && generation == _generation;

  PricingRule? ruleAt(int index) =>
      canRead && !busy && error == null && index >= 0 && index < 3
          ? _rows[index] : null;

  /// The newest approved revision, which may start later. Use it for editing
  /// and always show its start; [ruleAt] is the one in force.
  PricingRule? latestAt(int index) =>
      canRead && !busy && error == null && index >= 0 && index < 3
          ? _latest[index] : null;

  int? get selectedIndex => _selected != null && ruleAt(_selected!) != null
      ? _selected : null;
  PricingRule? get selected =>
      selectedIndex == null ? null : ruleAt(selectedIndex!);

  bool select(int index) {
    if (ruleAt(index) == null) return false;
    final generation = _generation;
    _selected = index;
    notifyListeners();
    return _current(generation) && selectedIndex == index;
  }

  void _authChanged() {
    if (_disposed) return;
    final next = auth.session;
    if (!identical(next, _session) || auth.busy || auth.restoring || !canRead) {
      _session = next;
      _zone = null;
      reset();
    }
  }

  void _clear() {
    _rows = const [null, null, null];
    _latest = const [null, null, null];
    _selected = null;
    loaded = false;
  }

  void reset() {
    if (_disposed) return;
    ++_generation;
    _clear();
    busy = false;
    error = null;
    notifyListeners();
  }

  Future<void> load() async {
    if (_disposed) return;
    if (!canRead) { reset(); return; }
    final generation = ++_generation;
    _clear();
    busy = true;
    error = null;
    notifyListeners();
    if (!_current(generation)) return;
    try {
      final config = scope!;
      final categories = config.categoryIds, zone = (_zone ?? config.zoneId).toLowerCase();
      final matches = List.generate(3, (_) => <PricingRule>[]);
      final ids = <String>{};
      final cursors = <String>{};
      String? cursor;
      // The API is unfiltered and paginated. Publish only after inspecting
      // the complete bounded result, including ambiguity on later pages.
      for (var pageNumber = 0; ; pageNumber++) {
        if (pageNumber >= 20) throw const FormatException('Pricing page bound exceeded');
        final page = await api.listPricing(cursor: cursor, limit: 100);
        if (!_current(generation)) return;
        if (page.items.length > 100) throw const FormatException('Oversized pricing page');
        for (final item in page.items) {
          if (!ids.add(item.id.toLowerCase()) || item.version < 1) {
            throw const FormatException('Duplicate or invalid pricing revision');
          }
          if (item.zoneId.toLowerCase() != zone) continue;
          final index = categories.indexOf(item.categoryId.toLowerCase());
          if (index < 0) continue;
          if ([item.baseFare, item.perKm, item.perMinute, item.minimumFare,
              item.waitingPerMinute].any((m) => m.currency != 'YER' || m.minorUnits < 0) ||
              item.peakMultiplierBasisPoints < 1 ||
              item.commissionBasisPoints < 0 || item.commissionBasisPoints > 10000) {
            throw const FormatException('Invalid pricing amounts');
          }
          matches[index].add(item);
        }
        final next = page.nextCursor;
        if (next == null) break;
        if (next.isEmpty || page.items.isEmpty || !cursors.add(next)) {
          throw const FormatException('Invalid pricing pagination');
        }
        cursor = next;
      }
      if (!_current(generation)) return;
      final now = _now();
      _latest = List.unmodifiable(matches.map((rows) => rows.length == 1 ? rows.single : null));
      _rows = List.unmodifiable(matches.map((rows) {
        if (rows.length != 1) return null;
        final rule = rows.single;
        // Latest administrative revision is not necessarily the effective
        // tariff. Never present disabled or future revisions as live fares.
        return rule.enabled && !rule.effectiveFrom.isAfter(now) ? rule : null;
      }));
      loaded = true;
    } catch (e) {
      if (_current(generation)) {
        _clear();
        error = errorMessage(e);
      }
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
    _clear();
    super.dispose();
  }
}
