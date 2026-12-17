import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';
import 'trip_recovery.dart';

/// A session-bound cash booking. Freeze the exact request and key before
/// sending; an ambiguous result is retried with the same request and key,
/// never another booking. No local status advancement.
final class RiderCashBookingController extends ChangeNotifier {
  RiderCashBookingController(this.api, this.auth,{this.journal,this.cancellationJournal,this.scopedApi}) : _session = auth.session {
    auth.addListener(_authChanged);
  }
  final NuqlaClient api;
  final AuthController auth;
  final BookingJournal? journal;
  final CancellationJournal? cancellationJournal;
  final NuqlaClient Function(Session)? scopedApi;
  bool recovered=false;
  bool get recoveryRequired=>journal!=null&&!recovered;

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
  CancellationQuote? _cancellation;
  TripReceipt? _receipt;
  String? _cancelKey;
  bool _cancelUncertain = false;
  bool get cancellationUnresolved => live && _cancelKey != null;
  bool get canRequestCancellation => live &&
      ['searching','assigned','arriving','arrived'].contains(_trip?.status);
  CancellationQuote? get cancellation => live && _cancellation?.tripId == _trip?.id
      ? _cancellation : null;
  bool get canConfirmCancellation => cancellation != null &&
      cancellation!.canCancel && cancellation!.tripVersion == _trip?.version &&
      cancellation!.expiresAt.isAfter(DateTime.now().toUtc());
  TripReceipt? get receipt => live && _receipt?.tripId == _trip?.id ? _receipt : null;
  void _clearCancellation() {
    _cancellation = null; _cancelKey = null; _cancelUncertain = false;
  }
  void resetCancellation() {
    if (_disposed || cancellationUnresolved || busy) return;
    _clearCancellation(); notifyListeners();
  }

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
      _clearCancellation(); _receipt = null;
      busy = false; error = null; recovered=false;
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

  /// The server refused the discount the rider was shown, so nothing was booked.
  bool couponRefused = false;
  static bool _refused(Object e, List<String> codes) => e is ApiException && e.statusCode == 409 && codes.contains(e.problem?.code);

  Future<bool> book(FareQuote quote, Address pickup, Address destination, {String? couponCode, Money? couponDiscount}) async {
    couponRefused = false;
    if (!live || busy || cancellationUnresolved || recoveryRequired) return false;
    if (_trip != null && !['completed', 'cancelled','noShow'].contains(_trip!.status)) {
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
          pickup: pickup, destination: destination, couponCode: couponCode, couponDiscount: couponDiscount);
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

  Future<bool> recover() {
    if(journal==null)return Future.value(true);
    if(recovered)return Future.value(true);
    if(!live||busy)return Future.value(false);
    final session=_session!;
    final generation=_epoch;
    bool current()=>_current(generation);
    final client=scopedApi?.call(session)??api;
    return _run(() async {
      final pending=await journal!.read(session.actorId);
      if(!current())throw StateError('Session changed');
      final cancellation=await cancellationJournal?.read(session.actorId);
      if(!current())throw StateError('Session changed');
      if(pending!=null && cancellation!=null)throw const FormatException('Conflicting pending trip commands');
      if(cancellation!=null) {
        final result=await _reconcileCancellation(client,session,cancellation,current);
        return () {
          _trip=result; _clearCancellation(); clearCode(); _receipt=null; recovered=true;
        };
      }
      if(pending!=null) {
        _pending=pending.request;_key=pending.key;
        // Recover the exact already authorized command, never generate a key.
        Trip replay;
        try {
          replay=await client.bookTrip(body:pending.request,idempotencyKey:pending.key);
        } on ApiException catch(e) {
          // Server checks the exact replay before quote expiration. An expired
          // uncommitted quote may be abandoned only after this definitive reply.
          if(!_refused(e,const ['quote_expired','coupon_unavailable']))rethrow;
          if(!current())throw StateError('Session changed');
          await journal!.clear(session.actorId);
          _pending=null;_key=null;
          final result=await findRecoverableTrip(client,session,_validate,current:current);
          return (){_trip=result;recovered=true;};
        }
        _validate(replay);
        if(_pending!=null && (replay.quote.id!=pending.request.quoteId ||
            replay.paymentMethod.id!=pending.request.paymentMethodId ||
            replay.pickup.id!=pending.request.pickup.id || replay.destination.id!=pending.request.destination.id))
          throw const FormatException('Unexpected replay');
        final result=await client.getTrip(id:replay.id);
        _validate(result);
        if(result.id!=replay.id||result.version<replay.version||result.quote.id!=replay.quote.id)
          throw const FormatException('Invalid replay revision');
        if(!current())throw StateError('Session changed');
        await journal!.clear(session.actorId);
        return (){_trip=result;_pending=null;_key=null;recovered=true;};
      }
      final result=await findRecoverableTrip(client,session,_validate,current:current);
      return (){_trip=result;recovered=true;};
    });
  }

  Future<bool> retryBooking() {
    final request = _pending;
    final key = _key;
    if (request == null || key == null) return Future.value(false);
    final session=_session;
    final generation=_epoch;
    return _run(() async {
      if(session==null)throw StateError('No session');
      if(journal!=null)await journal!.write(session.actorId,PendingBooking(request,key));
      if(!_current(generation))throw StateError('Session changed');
      final Trip result;
      try {
        result = await (scopedApi?.call(session)??api).bookTrip(body: request, idempotencyKey: key);
      } on ApiException catch (e) {
        // A definitive reply, given after the server looked for a replay: no trip exists.
        if (_refused(e, const ['coupon_unavailable']) && _current(generation)) {
          if(journal!=null)await journal!.clear(session.actorId);
          if(_current(generation)) { _pending = null; _key = null; couponRefused = true; }
        }
        rethrow;
      }
      _validate(result);
      if (result.quote.id != request.quoteId ||
          result.paymentMethod.id != request.paymentMethodId ||
          result.pickup.id != request.pickup.id ||
          result.destination.id != request.destination.id) {
        throw const FormatException('Unexpected booking response');
      }
      if(!_current(generation))throw StateError('Session changed');
      if(journal!=null)await journal!.clear(session.actorId);
      return () {
        _trip = result; _pending = null; _key = null; clearCode();
        _clearCancellation(); _receipt = null;
      };
    });
  }

  Future<bool> refresh() {
    final old = trip;
    if (old == null || cancellationUnresolved) return Future.value(false);
    return _run(() async {
      final client=scopedApi?.call(_session!)??api;
      final result = await client.getTrip(id: old.id);
      _validate(result);
      if (result.id != old.id || result.version < old.version ||
          result.quote.id != old.quote.id ||
          result.paymentMethod.id != old.paymentMethod.id) {
        throw const FormatException('Unexpected trip revision');
      }
      return () {
        _trip = result;
        if (result.status != 'arrived') clearCode();
        if (_cancellation?.tripVersion != result.version) _clearCancellation();
      };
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

  Future<bool> quoteCancellation(String reason) {
    final current = trip;
    if (current == null || !canRequestCancellation || cancellationUnresolved ||
        reason.isEmpty || reason.length > 128) return Future.value(false);
    return _run(() async {
      _clearCancellation();
      final result = await api.quoteCancellation(id:current.id,body:CancellationRequest(reasonCode:reason));
      if (result.tripId != current.id || result.reasonCode != reason ||
          result.tripVersion != current.version || result.fee.currency != 'YER' ||
          result.currency != 'YER' || result.fee.minorUnits != 0 ||
          !result.expiresAt.isAfter(DateTime.now().toUtc())) {
        throw const FormatException('Invalid pre-start cancellation quote');
      }
      return () { _cancellation = result; };
    });
  }

  // A replay must be attempted before interpreting the old quote's expiry.
  // Only a confirmed receipt or an authoritative no-longer-executable
  // outcome permits removing the persisted command.
  Future<Trip> _reconcileCancellation(NuqlaClient client,Session session,
      PendingCancellation pending,bool Function() current) async {
    final q=pending.quote;
    Trip? replay;
    ApiException? refusal;
    if(!current())throw StateError('Session changed');
    try {
      replay=await client.transitionTrip(id:q.tripId,
        body:TripAction(action:'cancel',reasonCode:q.reasonCode,cancellationQuoteId:q.id),
        idempotencyKey:pending.key,ifMatch:'"${q.tripVersion}"');
      _validate(replay);
      if(replay.id!=q.tripId||replay.status!='cancelled'||replay.version!=q.tripVersion+1||
          replay.cancellationReasonCode!=q.reasonCode||replay.quote.id!=pending.fareQuoteId)
        throw const FormatException('Invalid cancellation replay');
    } on ApiException catch(e) {
      // These replies are checked after server replay lookup. Never discard
      // on network errors, revoked access, key conflict or unknown response.
      if(e.statusCode!=412 && !(e.statusCode==409 &&
          ['cancellation_quote_expired','invalid_trip_transition'].contains(e.problem?.code)))rethrow;
      refusal=e;
    }
    if(!current())throw StateError('Session changed');
    final result=await client.getTrip(id:q.tripId);
    _validate(result);
    if(!current()||result.id!=q.tripId||result.quote.id!=pending.fareQuoteId||
        result.version<q.tripVersion)throw const FormatException('Invalid cancellation recovery');
    if(replay!=null) {
      if(result.version!=replay.version||result.status!='cancelled'||
          result.cancellationReasonCode!=q.reasonCode)throw const FormatException('Cancellation receipt changed');
    } else {
      final obsolete=result.version>q.tripVersion;
      final expired=refusal?.statusCode==409 && refusal?.problem?.code=='cancellation_quote_expired';
      if(!obsolete&&!expired)throw const FormatException('Cancellation outcome unresolved');
    }
    if(!current())throw StateError('Session changed');
    await cancellationJournal!.clear(session.actorId);
    return result;
  }

  Future<bool> cancel() {
    final q = cancellation;
    if (!live || busy || q == null) return Future.value(false);
    if (_cancelKey == null) {
      if (!canConfirmCancellation || !canRequestCancellation) return Future.value(false);
      _cancelKey = newRequestKey();
    }
    final key = _cancelKey!;
    final wasUncertain = _cancelUncertain;
    final session=_session!;
    final generation=_epoch;
    final fareId=_trip!.quote.id;
    return _run(() async {
      if(cancellationJournal!=null) {
        final pending=PendingCancellation(q,fareId,key);
        await cancellationJournal!.write(session.actorId,pending);
        if(!_current(generation))throw StateError('Session changed');
        final result=await _reconcileCancellation(scopedApi!(session),session,pending,()=>_current(generation));
        return () {
          _trip=result; _clearCancellation(); clearCode(); _receipt=null;
          if(result.status!='cancelled')error='لم يتم الإلغاء؛ تحقّق من حالة الرحلة الحالية';
        };
      }
      final result = await api.transitionTrip(id:q.tripId,
        body:TripAction(action:'cancel',reasonCode:q.reasonCode,cancellationQuoteId:q.id),
        idempotencyKey:key,ifMatch:'"${q.tripVersion}"');
      _validate(result);
      if (result.id != q.tripId || result.status != 'cancelled' ||
          result.version != q.tripVersion+1 || result.cancellationReasonCode != q.reasonCode ||
          result.quote.id != _trip?.quote.id) {
        throw const FormatException('Invalid cancellation result');
      }
      return () { _trip = result; _clearCancellation(); clearCode(); _receipt = null; };
    }, onFailure:(e) {
      final definitive = e is ApiException && (e.statusCode == 400 || e.statusCode == 403 ||
        e.statusCode == 404 || e.statusCode == 412 ||
        (e.statusCode == 409 && ['cancellation_quote_expired','state_conflict'].contains(e.problem?.code)));
      if (cancellationJournal==null && definitive && !wasUncertain) _clearCancellation();
      else _cancelUncertain = true;
    });
  }

  Future<bool> loadReceipt() {
    final current = trip;
    if (current?.status != 'completed' || current?.finalFare == null) return Future.value(false);
    return _run(() async {
      _receipt = null;
      final result = await api.getReceipt(id:current!.id);
      final money = [result.fare,result.waitingFee,result.tip,result.discount,result.paid];
      if (result.tripId != current.id || result.paymentMethod.id != current.paymentMethod.id ||
          result.paymentMethod.kind != 'cash' || money.any((m)=>m.currency != 'YER' || m.minorUnits < 0) ||
          !receiptMatches(result, current) ||
          (current.completedAt != null && result.issuedAt.isBefore(current.completedAt!))) {
        throw const FormatException('Invalid cash receipt');
      }
      return () { _receipt = result; };
    });
  }

  void _validate(Trip result) {
    if (result.riderId != _session?.actorId || result.rider.id != result.riderId ||
        result.version < 1 || result.paymentMethod.kind != 'cash' || !validDiscount(result) ||
        !['searching','assigned','arriving','arrived','inProgress','completed','cancelled','noShow'].contains(result.status) ||
        result.quote.amount.currency != 'YER' || result.quote.amount.minorUnits < 0 ||
        (result.finalFare != null && (result.finalFare!.currency != 'YER' ||
          result.finalFare!.minorUnits < 0)) ||
        (['assigned','arriving','arrived','inProgress','completed','noShow'].contains(result.status) &&
          (result.captainId == null || result.captain?.id != result.captainId))) {
      throw const FormatException('Inconsistent owned cash trip');
    }
  }

  Future<bool> _run(Future<VoidCallback> Function() work,{void Function(Object)? onFailure}) async {
    if (!live || busy) return false;
    final generation = _epoch;
    busy = true; error = null; notifyListeners();
    try {
      if (!_current(generation)) return false;
      final apply = await work();
      if (!_current(generation)) return false;
      apply(); return true;
    } catch (e) {
      if (_current(generation)) { onFailure?.call(e); error = errorMessage(e); }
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
    _clearCancellation(); _receipt = null;
    super.dispose();
  }
}
