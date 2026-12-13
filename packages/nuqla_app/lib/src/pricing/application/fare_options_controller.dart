import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/error_message.dart';

/// State for the original rider price-selection screens. No booking is
/// performed here: a quote is a time-limited estimate, not a reservation.
/// The runtime must reset on route changes, logout and account changes.
final class FareOptionsController extends ChangeNotifier {
  FareOptionsController(this.api, {DateTime Function()? now})
    : _now = now ?? DateTime.now;
  final NuqlaClient api;
  final DateTime Function() _now;
  List<FareQuote> _quotes = const [];
  String? _selectedId;
  String? error;
  bool busy = false;
  bool loaded = false;
  bool _disposed = false;
  int _generation = 0;
  Timer? _expiry;
  FareRequest? _request;

  List<FareQuote> get quotes => List.unmodifiable(
    _quotes.where((q) => q.available && q.expiresAt.isAfter(_now())),
  );
  FareQuote? get selected {
    for (final quote in quotes) {
      if (quote.id == _selectedId) return quote;
    }
    return null;
  }

  bool get empty => loaded && !busy && error == null && quotes.isEmpty;

  Future<void> load(FareRequest request) async {
    if (_disposed) return;
    final generation = ++_generation;
    _expiry?.cancel();
    _request = request;
    _quotes = const [];
    _selectedId = null;
    error = null;
    loaded = false;
    busy = true;
    notifyListeners();
    try {
      final result = await api.quoteFareOptions(body: request);
      if (_disposed || generation != _generation) return;
      final ids = <String>{};
      final categories = <String>{};
      for (final q in result.quotes) {
        if (!ids.add(q.id) ||
            !categories.add(q.categoryId) ||
            (request.categoryId != null && q.categoryId != request.categoryId) ||
            q.amount.currency != 'YER' ||
            q.amount.minorUnits < 0 ||
            q.seats < 1 ||
            q.tariffVersion < 1 ||
            q.distanceMeters < 1 ||
            q.durationSeconds < 1 ||
            q.pickupEtaMinSeconds < 1 ||
            q.pickupEtaMaxSeconds < q.pickupEtaMinSeconds) {
          throw const FormatException('Inconsistent fare options');
        }
      }
      _quotes = List.unmodifiable(result.quotes);
      loaded = true;
      _scheduleExpiry();
    } catch (e) {
      if (!_disposed && generation == _generation) {
        _quotes = const [];
        error = errorMessage(e);
      }
    } finally {
      if (!_disposed && generation == _generation) {
        busy = false;
        notifyListeners();
      }
    }
  }

  Future<void> retry() async {
    final request = _request;
    if (request != null && !busy && !_disposed) await load(request);
  }

  bool select(String id) {
    if (_disposed || busy || !quotes.any((q) => q.id == id)) return false;
    _selectedId = id;
    notifyListeners();
    return true;
  }

  void _scheduleExpiry() {
    _expiry?.cancel();
    final active = quotes;
    if (active.isEmpty) return;
    final earliest = active.map((q) => q.expiresAt).reduce(
      (a, b) => a.isBefore(b) ? a : b,
    );
    final generation = _generation;
    final remaining = earliest.difference(_now());
    _expiry = Timer(remaining.isNegative ? Duration.zero : remaining, () {
      if (_disposed || generation != _generation) return;
      if (selected == null) _selectedId = null;
      notifyListeners();
      _scheduleExpiry();
    });
  }

  void reset() {
    if (_disposed) return;
    ++_generation;
    _expiry?.cancel();
    _request = null;
    _quotes = const [];
    _selectedId = null;
    error = null;
    busy = false;
    loaded = false;
    notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    ++_generation;
    _expiry?.cancel();
    super.dispose();
  }
}
