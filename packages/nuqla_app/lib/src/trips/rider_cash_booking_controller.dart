import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

/// A session-bound cash booking. Freeze the exact request and key before
/// sending; an ambiguous result is retried with the same request and key,
/// never another booking. No local status advancement.
final class RiderCashBookingController extends ChangeNotifier {
  RiderCashBookingController(this.api, this.auth) : _session = auth.session {
    auth.addListener(_authChanged);
  }
  final NuqlaClient api;
  final AuthController auth;
  Session? _session;
  int _epoch = 0;
  bool _disposed = false;
  bool busy = false;
  String? error;
  PaymentMethod? _cash;
  bool _cashConfirmed = false;
  Timer? _codeExpiry;
  Trip? _trip;
  TripStartCode? _code;
  BookingRequest? _pending;
  String? _key;
  bool get live => !_disposed && !auth.restoring && !auth.busy &&
      _session?.role == 'rider' && identical(auth.session, _session) &&
      _session!.expiresAt.isAfter(DateTime.now().toUtc());
  PaymentMethod? get cash => live ? _cash : null;
  bool get cashConfirmed => cash != null && _cashConfirmed;
  bool confirmCash() {
    if (!live || busy || cash == null) return false;
    _cashConfirmed = true; notifyListeners(); return true;
  }
  void clearCode() {
    _codeExpiry?.cancel();
    _code = null;
  }
  Trip? get trip => live ? _trip : null;
  TripStartCode? get code => live && _trip?.status == 'arrived' &&
      _code?.expiresAt.isAfter(DateTime.now().toUtc()) == true ? _code : null;
  bool get unresolved => live && _pending != null;
  bool _current(int generation) => live && generation == _epoch;
  void _authChanged() {
    if (_disposed) return;
    final session = auth.busy || auth.restoring ? null : auth.session;
    if (!identical(session, _session)) {
      _session = session;
      ++_epoch;
      _cash = null; _cashConfirmed = false; _trip = null; clearCode(); _pending = null; _key = null;
      busy = false; error = null;
      notifyListeners();
    }
  }

  Future<bool> loadCash() => _run(() async {
    _cash = null; _cashConfirmed = false;
    final page = await api.listPaymentMethods();
    final options = page.items.where((m) => m.kind == 'cash' && m.enabled &&
        m.providerId == null).toList();
    if (page.nextCursor != null || options.length != 1) {
      throw const FormatException('Cash catalog not uniquely available');
    }
    return () { _cash = options.single; };
  });

  Future<bool> book(FareQuote quote, Address pickup, Address destination) async {
    if (!live || busy) return false;
    if (_trip != null && !['completed', 'cancelled'].contains(_trip!.status)) {
      error = 'توجد رحلة جارية'; notifyListeners(); return false;
    }
    if (_pending == null) {
      final method = cash;
      if (!cashConfirmed || method == null || !quote.available ||
          !quote.expiresAt.isAfter(DateTime.now().toUtc()) ||
          pickup.id == destination.id || quote.amount.currency != 'YER' ||
          quote.amount.minorUnits < 0) {
        error = 'اختر عرضاً صالحاً وطريقة الدفع النقدي'; notifyListeners(); return false;
      }
      _pending = BookingRequest(quoteId: quote.id, paymentMethodId: method.id,
          pickup: pickup, destination: destination);
      _key = newRequestKey();
    }
    final request = _pending!;
    if (request.quoteId != quote.id || request.pickup.id != pickup.id ||
        request.destination.id != destination.id) {
      error = 'يوجد طلب حجز لم تتأكد نتيجته؛ أعد المحاولة بنفس الاختيار';
      notifyListeners(); return false;
    }
    return retryBooking();
  }

  Future<bool> retryBooking() {
    final request = _pending;
    final key = _key;
    if (request == null || key == null) return Future.value(false);
    return _run(() async {
      final result = await api.bookTrip(body: request, idempotencyKey: key);
      _validate(result);
      if (result.quote.id != request.quoteId ||
          result.paymentMethod.id != request.paymentMethodId ||
          result.pickup.id != request.pickup.id ||
          result.destination.id != request.destination.id) {
        throw const FormatException('Unexpected booking response');
      }
      return () {
        _trip = result; _pending = null; _key = null; clearCode();
      };
    });
  }

  Future<bool> refresh() {
    final old = trip;
    if (old == null) return Future.value(false);
    return _run(() async {
      final result = await api.getTrip(id: old.id);
      _validate(result);
      if (result.id != old.id || result.version < old.version ||
          result.quote.id != old.quote.id ||
          result.paymentMethod.id != old.paymentMethod.id) {
        throw const FormatException('Unexpected trip revision');
      }
      return () { _trip = result; if (result.status != 'arrived') clearCode(); };
    });
  }

  Future<bool> loadCode() {
    final current = trip;
    if (current?.status != 'arrived' || current?.vehicle == null) {
      error = 'تحقق من بيانات المركبة قبل طلب الرمز'; notifyListeners(); return Future.value(false);
    }
    return _run(() async {
      clearCode();
      final result = await api.getTripStartCode(id: current!.id);
      if (!RegExp(r'^[0-9]{6}$').hasMatch(result.code) ||
          !result.expiresAt.isAfter(DateTime.now().toUtc())) {
        throw const FormatException('Invalid start code');
      }
      return () {
        _code = result;
        _codeExpiry = Timer(result.expiresAt.difference(DateTime.now().toUtc()), () {
          if (_disposed) return;
          clearCode(); notifyListeners();
        });
      };
    });
  }

  void _validate(Trip result) {
    if (result.riderId != _session?.actorId || result.rider.id != result.riderId ||
        result.version < 1 || result.paymentMethod.kind != 'cash' ||
        !['searching','assigned','arriving','arrived','inProgress','completed','cancelled'].contains(result.status) ||
        result.quote.amount.currency != 'YER' || result.quote.amount.minorUnits < 0 ||
        (result.finalFare != null && (result.finalFare!.currency != 'YER' ||
          result.finalFare!.minorUnits < 0)) ||
        (['assigned','arriving','arrived','inProgress','completed'].contains(result.status) &&
          (result.captainId == null || result.captain?.id != result.captainId))) {
      throw const FormatException('Inconsistent owned cash trip');
    }
  }

  Future<bool> _run(Future<VoidCallback> Function() work) async {
    if (!live || busy) return false;
    final generation = _epoch;
    busy = true; error = null; notifyListeners();
    try {
      if (!_current(generation)) return false;
      final apply = await work();
      if (!_current(generation)) return false;
      apply(); return true;
    } catch (e) {
      if (_current(generation)) error = errorMessage(e);
      return false;
    } finally {
      if (_current(generation)) { busy = false; notifyListeners(); }
    }
  }

  @override
  void dispose() {
    _disposed = true; ++_epoch;
    auth.removeListener(_authChanged);
    _cash = null; _cashConfirmed = false; _trip = null; clearCode(); _pending = null; _key = null;
    super.dispose();
  }
}
