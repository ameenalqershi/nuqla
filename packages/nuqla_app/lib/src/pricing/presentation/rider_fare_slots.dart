import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/money_text.dart';
import '../../trips/trip_text.dart';
import '../application/fare_options_controller.dart';

/// The three original Figma selection variants (R04/R05/R06).
/// The host must supply approved catalog IDs, not infer them from labels,
/// amounts, array order, or the fixture prices in the design.
final class RiderFareSlots {
  RiderFareSlots(this.controller, {required String economyCategoryId,
    required String taxiCategoryId, required String familyCategoryId})
      : _categories = Map.unmodifiable({
          4: economyCategoryId.toLowerCase(),
          5: taxiCategoryId.toLowerCase(),
          6: familyCategoryId.toLowerCase(),
        }) {
    if (_categories.values.toSet().length != 3 ||
        _categories.values.any((id) =>
          !RegExp(r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$').hasMatch(id) ||
          id == '00000000-0000-0000-0000-000000000000')) {
      throw ArgumentError('Three distinct approved catalog category IDs are required');
    }
  }

  final FareOptionsController controller;
  final Map<int, String> _categories;

  FareQuote? quoteForScreen(int screen) {
    final category = _categories[screen];
    if (category == null) return null;
    final matches = controller.quotes.where(
      (q) => q.categoryId.toLowerCase() == category,
    );
    // Ambiguous category data is not a valid selection.
    return matches.length == 1 ? matches.single : null;
  }

  /// The category has no offer for this trip; an offer that only ended is not that.
  bool notOffered(int screen) => !controller.priced(_categories[screen] ?? '');

  int? get firstAvailableScreen {
    for (final screen in _categories.keys) {
      if (quoteForScreen(screen) != null) return screen;
    }
    return null;
  }

  /// An unmapped catalog result is a configuration gap, not proof that
  /// no vehicles exist. R42 is valid only for a successful empty response.
  bool get hasUnmappedOptions => controller.quotes.any(
    (q) => !_categories.containsValue(q.categoryId.toLowerCase()),
  );

  bool get showNoVehicles => controller.successfulEmptyResponse;

  bool selectScreen(int screen) {
    final quote = quoteForScreen(screen);
    return quote != null && controller.select(quote.id);
  }

  String priceText(int screen, {Money? discount}) {
    final quote = quoteForScreen(screen);
    if (quote == null || quote.amount.currency != 'YER' ||
        quote.amount.minorUnits < 0) return '—';
    final minor = quote.amount.minorUnits - (discount?.minorUnits ?? 0);
    return moneyText(Money(minorUnits: minor, currency: 'YER'));
  }

  String etaText(int screen) {
    final quote = quoteForScreen(screen);
    if (quote == null) return '—';
    final min = (quote.pickupEtaMinSeconds + 59) ~/ 60;
    final max = (quote.pickupEtaMaxSeconds + 59) ~/ 60;
    final time = min == max ? minutesText(max) : '$min – ${minutesText(max)}';
    return '$time • ${quote.seats} ركاب';
  }
}
