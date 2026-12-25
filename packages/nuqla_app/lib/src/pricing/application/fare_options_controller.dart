import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/error_message.dart';
import '../../authentication/application/auth_controller.dart';

/// State for the original rider price-selection screens. No booking is
/// performed here: a quote is a time-limited estimate, not a reservation.
/// Bind the same AuthController as the API session; reset on route changes.
/// An unbound controller requires explicit host session lifecycle clearing.
final class FareOptionsController extends ChangeNotifier {
  FareOptionsController(this.api, {DateTime Function()? now, AuthController? auth})
    : _now = now ?? appClock.now, _auth = auth {
    _session = _auth?.session;
    _auth?.addListener(_sessionChanged);
  }
  final NuqlaClient api;
  final DateTime Function() _now;
  // A backwards wall-clock adjustment must not extend a displayed quote's
  // validity or revive an already expired quote. The server remains the
  // authoritative booking-time validator.
  final Stopwatch _elapsed = Stopwatch()..start();
  DateTime? _observedTime;
  Duration _observedElapsed = Duration.zero;

  DateTime _effectiveNow() {
    final elapsed = _elapsed.elapsed;
    final wall = _now();
    final previous = _observedTime;
    final floor = previous?.add(elapsed - _observedElapsed);
    final effective = floor != null && floor.isAfter(wall) ? floor : wall;
    _observedTime = effective;
    _observedElapsed = elapsed;
    return effective;
  }

  final AuthController? _auth;
  Session? _session;
  bool get _sessionUsable => !_disposed && (_auth == null ||
      (_session != null && _session!.role == 'rider' &&
       identical(_auth.session, _session) && !_auth.busy));
  bool _current(int generation) => generation == _generation && _sessionUsable;

  void _sessionChanged() {
    if (_disposed) return;
    final session = _auth?.session;
    if (!identical(session, _session) || _auth!.busy) {
      _session = session;
      reset();
    }
  }
  List<FareQuote> _quotes = const [];
  String? _selectedId;
  String? error;
  bool busy = false;
  bool loaded = false;
  bool _disposed = false;
  int _generation = 0;
  Timer? _expiry;
  FareRequest? _request;

  List<FareQuote> get quotes {
    if (!_sessionUsable) return const [];
    final now = _effectiveNow();
    return List.unmodifiable(
      _quotes.where((q) => q.available && q.expiresAt.isAfter(now)),
    );
  }
  /// Whether the last answer priced this category at all, even if the price has ended since.
  bool priced(String categoryId) => _sessionUsable && _quotes.any((q) => q.available && q.categoryId.toLowerCase() == categoryId);
  FareQuote? get selected {
    for (final quote in quotes) {
      if (quote.id == _selectedId) return quote;
    }
    return null;
  }

  bool get empty => loaded && !busy && error == null && quotes.isEmpty;
  bool get successfulEmptyResponse => loaded && !busy && error == null && _quotes.isEmpty;

  Future<void> load(FareRequest request) async {
    if (_disposed) return;
    if (!_sessionUsable) { reset(); return; }
    final generation = ++_generation;
    _expiry?.cancel();
    _request = request;
    _quotes = const [];
    _selectedId = null;
    error = null;
    loaded = false;
    busy = true;
    notifyListeners();
    if (!_current(generation)) return;
    try {
      final result = await api.quoteFareOptions(body: request);
      if (!_current(generation)) return;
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
      if (_current(generation)) {
        _quotes = const [];
        error = errorMessage(e);
      }
    } finally {
      if (_current(generation)) {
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
    final generation = _generation;
    _selectedId = id;
    notifyListeners();
    // A host listener may synchronously change the route or revoke the session.
    return _current(generation) && selected?.id == id;
  }

  void _scheduleExpiry() {
    _expiry?.cancel();
    final active = quotes;
    if (active.isEmpty) return;
    final earliest = active.map((q) => q.expiresAt).reduce(
      (a, b) => a.isBefore(b) ? a : b,
    );
    final generation = _generation;
    final remaining = earliest.difference(_effectiveNow());
    _expiry = Timer(remaining.isNegative ? Duration.zero : remaining, () {
      if (!_current(generation)) return;
      if (selected == null) _selectedId = null;
      notifyListeners();
      if (_current(generation)) _scheduleExpiry();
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
    _auth?.removeListener(_sessionChanged);
    _elapsed.stop();
    _session = null;
    _disposed = true;
    ++_generation;
    _expiry?.cancel();
    _request = null;
    _quotes = const [];
    _selectedId = null;
    error = null;
    busy = false;
    loaded = false;
    super.dispose();
  }
}
