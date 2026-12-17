import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';
import '../trips/trip_recovery.dart';

/// One original offer card, one exact pending command, and one server-owned
/// trip. No client-side simulation of assignment, arrival or cash collection.
final class CaptainDispatchController extends ChangeNotifier {
  CaptainDispatchController(this.api, this.auth,{this.scopedApi,this.cashJournal,this.commandJournal}) : _session = auth.session {
    auth.addListener(_authChanged);
  }
  final NuqlaClient api;
  final AuthController auth;
  final NuqlaClient Function(Session)? scopedApi;
  final CashConfirmationJournal? cashJournal;
  final CaptainCommandJournal? commandJournal;
  bool recovered=false;
  bool get recoveryRequired=>scopedApi!=null&&!recovered;
  Session? _session;
  int _generation = 0;
  bool _disposed = false;
  bool busy = false;
  String? error;
  TripOffer? _offer;
  Trip? _trip;
  Timer? _expiry;
  bool _expired = false;
  _Command? _pending;
  bool _uncertain = false;
  bool cashConfirmed = false;
  bool _assignmentUnconfirmed=false;
  bool get assignmentReconciliationRequired=>live&&_assignmentUnconfirmed;
  bool get live => !_disposed && !auth.busy && !auth.restoring &&
      _session?.role == 'captain' && identical(_session, auth.session) &&
      _session!.expiresAt.isAfter(DateTime.now().toUtc());
  TripOffer? get offer => live ? _offer : null;
  Trip? get trip => live&&!_assignmentUnconfirmed ? _trip : null;
  bool get expired => offer != null && (_expired || !offer!.expiresAt.isAfter(DateTime.now().toUtc()));
  bool get unresolved => live && _pending != null;
  String? get pendingKind => live ? _pending?.kind : null;
  bool get needsOriginalStartCode=>live&&_pending?.kind=='start'&&_pending?.code==null;
  bool _current(int generation) => live && generation == _generation;
  void _authChanged() {
    if (_disposed) return;
    final next = auth.busy || auth.restoring ? null : auth.session;
    if (!identical(next, _session)) {
      _session = next; ++_generation;
      _clearOffer(); _trip = null; _pending = null;
      _uncertain = false; _assignmentUnconfirmed=false; cashConfirmed = false; busy = false; error = null; recovered=false;
      notifyListeners();
    }
  }

  Future<bool> recover() {
    if(!recoveryRequired)return Future.value(true);
    if(!live||busy)return Future.value(false);
    final session=_session!,generation=_generation;
    return _run(() async {
      final client=scopedApi!(session);
      bool current()=>_current(generation);
      final pending=await cashJournal?.read(session.actorId);
      if(!current())throw StateError('Session changed');
      final command=await commandJournal?.read(session.actorId);
      if(!current())throw StateError('Session changed');
      if(pending!=null&&command!=null)throw const FormatException('Conflicting pending captain commands');
      if(command!=null) {
        if(command.kind=='start') {
          final result=await _readCommandTrip(client,command,current);
          if(result.version==command.version) {
            if(result.status!='arrived')throw const FormatException('Invalid pending start state');
            // No stored OTP. Require the operator to explicitly re-enter
            // the original digits using the same persisted key.
            return () {
              _trip=result;
              _pending=_Command('start',command.id,command.version,command.key);
              _uncertain=true;recovered=true;
              error='أعد إدخال رمز البدء الأصلي للتحقق من الطلب السابق';
            };
          }
          await commandJournal!.clear(session.actorId);
          if(_needsJourney(result))return (){_trip=result;recovered=true;};
        } else {
          final outcome=await _reconcileCommand(client,session,command,null,current);
          final result=outcome.trip;
          if(result!=null&&_needsJourney(result))return (){
            _trip=result;recovered=true;error=outcome.message;
          };
        }
      }
      if(pending!=null) {
        final result=await _reconcileCash(client,session,pending,current);
        if(result.paymentStatus=='pending') {
          return (){_trip=result;recovered=true;};
        }
      }
      final result=await findRecoverableTrip(client,session,_validate,current:current);
      return () {
        recovered=true;
        if(result!=null && (activeTripStates.contains(result.status) ||
            (result.status=='completed'&&result.paymentStatus=='pending'))) _trip=result;
      };
    });
  }

  Future<bool> loadOffer() {
    if (unresolved || trip != null || recoveryRequired || assignmentReconciliationRequired) return Future.value(false);
    return _run(() async {
      final client=scopedApi?.call(_session!)??api;
      final page = await client.listOffers(limit:100);
      final ids = <String>{};
      if (page.nextCursor != null) throw const FormatException('Too many offers for one original card');
      for (final item in page.items) {
        if (!ids.add(item.id) || item.version < 1 ||
            item.estimatedEarnings.currency != 'YER' || item.estimatedEarnings.minorUnits < 0 ||
            item.pickupDistanceMeters < 0 || item.pickupEtaSeconds < 0) {
          throw const FormatException('Invalid offer list');
        }
      }
      final visible = page.items.where((item) =>
        item.expiresAt.isAfter(DateTime.now().toUtc())).toList()
        ..sort((a,b) {
          final order = a.expiresAt.compareTo(b.expiresAt);
          return order == 0 ? a.id.compareTo(b.id) : order;
        });
      return () {
        _expiry?.cancel();
        _offer = visible.firstOrNull; _expired = false;
        final selected = _offer;
        if (selected != null) {
          _expiry = Timer(selected.expiresAt.difference(DateTime.now().toUtc()), () {
            if (!_disposed) { _expired = true; notifyListeners(); }
          });
        }
      };
    }, clearOfferOnError:true);
  }

  Future<bool> accept() => _offerCommand('accept');
  Future<bool> reject(String reason) => _offerCommand('reject',reason);
  Future<bool> _offerCommand(String kind,[String? reason]) {
    if (!live || busy || trip != null) return Future.value(false);
    if (_pending != null) {
      if (_pending!.kind != kind || _pending!.reason != reason) return Future.value(false);
      return retry();
    }
    final selected = offer;
    if (selected == null || expired) return Future.value(false);
    if (kind == 'reject' && !['distance_too_far','unavailable','other'].contains(reason)) {
      return Future.value(false);
    }
    _pending = _Command(kind,selected.id,selected.version,newRequestKey(),reason:reason,
        tripId:selected.tripId);
    return retry();
  }

  Future<bool> transition(String action,{String? code}) {
    if (!live || busy) return Future.value(false);
    if (_pending != null) {
      if (_pending!.kind != action) return Future.value(false);
      if(needsOriginalStartCode) {
        if(!RegExp(r'^[0-9]{6}$').hasMatch(code??''))return Future.value(false);
        final p=_pending!;
        _pending=_Command(p.kind,p.id,p.version,p.key,code:code);
      } else if (_pending!.code != code) return Future.value(false);
      return retry();
    }
    final current = trip;
    if (current == null) return Future.value(false);
    final allowed = switch (action) {
      'arrive' => ['assigned','arriving'].contains(current.status),
      'start' => current.status == 'arrived' && RegExp(r'^[0-9]{6}$').hasMatch(code ?? ''),
      'complete' => current.status == 'inProgress',
      'noShow' => current.status == 'arrived' && commandJournal!=null,
      'cash' => current.status == 'completed' && current.paymentStatus == 'pending' &&
          current.finalFare != null && current.finalFare!.minorUnits > 0,
      _ => false,
    };
    if (!allowed) return Future.value(false);
    _pending = _Command(action,current.id,current.version,newRequestKey(),code:code);
    return retry();
  }

  Future<Trip> _reconcileCash(NuqlaClient client,Session session,
      PendingCashConfirmation pending,bool Function() current) async {
    if(!current())throw StateError('Session changed');
    TripCashConfirmation? receipt;
    try {
      receipt=await client.confirmCashReceipt(id:pending.tripId,idempotencyKey:pending.key,
          ifMatch:'"${pending.version}"');
      if(receipt.tripId!=pending.tripId||receipt.amount.currency!='YER'||
          receipt.amount.minorUnits!=pending.minorUnits)throw const FormatException('Invalid cash replay');
    } on ApiException catch(e) {
      if(e.statusCode!=412 && !(e.statusCode==409&&e.problem?.code=='state_conflict'))rethrow;
    }
    if(!current())throw StateError('Session changed');
    final result=await client.getTrip(id:pending.tripId);
    _validate(result);
    if(!current()||result.id!=pending.tripId||result.quote.id!=pending.fareQuoteId||
        result.status!='completed'||result.finalFare==null||tripDue(result).minorUnits!=pending.minorUnits||
        // The rider paid another way first: the server refused the cash and the trip itself did not change.
        result.version<=pending.version&&result.paymentMethod.kind=='cash'||!['pending','succeeded'].contains(result.paymentStatus)||
        (receipt!=null&&(result.paymentStatus!='succeeded'||
          (result.completedAt!=null&&receipt.confirmedAt.isBefore(result.completedAt!))))) {
      throw const FormatException('Cash confirmation outcome unresolved');
    }
    if(!current())throw StateError('Session changed');
    await cashJournal!.clear(session.actorId);
    return result;
  }

  bool _needsJourney(Trip result)=>activeTripStates.contains(result.status)||
      (result.status=='completed'&&result.paymentStatus=='pending');

  Future<Trip> _readCommandTrip(NuqlaClient client,PendingCaptainCommand command,
      bool Function() current) async {
    if(!current())throw StateError('Session changed');
    final result=await client.getTrip(id:command.tripId);
    _validate(result);
    if(!current()||result.id!=command.tripId||
        (command.fareQuoteId!=null&&(result.quote.id!=command.fareQuoteId||
          result.version<command.version)))throw const FormatException('Invalid command trip revision');
    return result;
  }

  Future<_CommandOutcome> _reconcileCommand(NuqlaClient client,Session session,
      PendingCaptainCommand command,String? code,bool Function() current) async {
    final offer=['accept','reject'].contains(command.kind);
    final version='"${command.version}"';
    Trip? receipt;
    ApiException? refusal;
    if(!current())throw StateError('Session changed');
    try {
      if(command.kind=='reject') {
        await client.rejectOffer(id:command.id,body:Reason(reasonCode:command.reason!),
            idempotencyKey:command.key,ifMatch:version);
      } else {
        receipt=command.kind=='accept'
            ?await client.acceptOffer(id:command.id,idempotencyKey:command.key,ifMatch:version)
            :await client.transitionTrip(id:command.id,body:TripAction(action:command.kind,startCode:code),
                idempotencyKey:command.key,ifMatch:version);
        _validate(receipt);
        final expected=switch(command.kind){
          'accept'=>'assigned','arrive'=>'arrived','start'=>'inProgress','complete'=>'completed','noShow'=>'noShow',_=>'',
        };
        if(receipt.id!=command.tripId||receipt.status!=expected||
            (!offer&&(receipt.version!=command.version+1||receipt.quote.id!=command.fareQuoteId)))
          throw const FormatException('Invalid captain command receipt');
      }
    } on ApiException catch(e) {
      // Exact replay was checked server-side before these refusals. Do not
      // discard on access, network, unknown or key mismatch errors.
      final known=offer?['offer_expired','offer_already_taken','captain_unavailable','state_conflict']:
          ['state_conflict',if(command.kind=='start')...['start_code_invalid','start_code_expired']];
      if(command.kind=='arrive'&&_missingTrip(e)){
        final actual=await _reconcileReleased(client,session,command.tripId,current);
        if(!current())throw StateError('Session changed');
        await commandJournal!.clear(session.actorId);
        return _CommandOutcome(actual,'تغير إسناد الرحلة؛ تم تحديث الرحلات المسندة');
      }
      if(e.statusCode!=412&&!(e.statusCode==409&&known.contains(e.problem?.code)))rethrow;
      refusal=e;
    }
    if(!current())throw StateError('Session changed');
    Trip? result;
    if(offer&&receipt==null) {
      // Rejected offers are not owned trips. A refusal can also mean the
      // accepted trip advanced past its replay revision. Scan owned state.
      result=await findRecoverableTrip(client,session,_validate,current:current);
    } else {
      try{result=await _readCommandTrip(client,command,current);}
      on ApiException catch(e){
        if(!['accept','arrive'].contains(command.kind)||!_missingTrip(e))rethrow;
        final actual=await _reconcileReleased(client,session,command.tripId,current);
        if(!current())throw StateError('Session changed');
        await commandJournal!.clear(session.actorId);
        return _CommandOutcome(actual,'تغير إسناد الرحلة؛ تم تحديث الرحلات المسندة');
      }
      if(receipt!=null&&(result.version<receipt.version||result.quote.id!=receipt.quote.id||
          (result.version==receipt.version&&result.status!=receipt.status)))
        throw const FormatException('Command receipt and trip disagree');
      if(!offer&&refusal?.statusCode==412&&result.version<=command.version)
        throw const FormatException('Unresolved stale command');
      if(!offer&&refusal!=null&&result.version==command.version) {
        final valid=switch(command.kind){
          'arrive'=>['assigned','arriving'].contains(result.status),
          'start'||'noShow'=>result.status=='arrived','complete'=>result.status=='inProgress',_=>false,
        };
        if(!valid)throw const FormatException('Command state changed without revision');
      }
    }
    if(!current())throw StateError('Session changed');
    await commandJournal!.clear(session.actorId);
    return _CommandOutcome(result,refusal==null?null:errorMessage(refusal));
  }

  Future<bool> retry() {
    final command = _pending;
    if (command == null || needsOriginalStartCode) return Future.value(false);
    final wasUncertain = _uncertain;
    final session=_session;
    final generation=_generation;
    return _run(() async {
      final client=session==null?api:(scopedApi?.call(session)??api);
      final version = '"${command.version}"';
      if(commandJournal!=null&&command.kind!='cash') {
        if(session==null)throw StateError('No session');
        final offer=['accept','reject'].contains(command.kind);
        final pending=PendingCaptainCommand(command.kind,command.id,command.tripId??command.id,
            command.version,command.key,fareQuoteId:offer?null:_trip?.quote.id,reason:command.reason);
        await commandJournal!.write(session.actorId,pending);
        if(!_current(generation))throw StateError('Session changed');
        final result=await _reconcileCommand(client,session,pending,command.code,()=>_current(generation));
        return () {
          _trip=result.trip;_clearCommand();_clearOffer();error=result.message;
        };
      }
      if (command.kind == 'reject') {
        await client.rejectOffer(id:command.id,body:Reason(reasonCode:command.reason!),
          idempotencyKey:command.key,ifMatch:version);
        return () { _clearCommand(); _clearOffer(); };
      }
      if (command.kind == 'cash') {
        if(cashJournal!=null) {
          final current=_trip;
          if(session==null||current==null||current.id!=command.id||current.finalFare==null)
            throw const FormatException('Missing cash confirmation source');
          final pending=PendingCashConfirmation(current.id,current.quote.id,command.version,
              tripDue(current).minorUnits,command.key);
          await cashJournal!.write(session.actorId,pending);
          if(!_current(generation))throw StateError('Session changed');
          final result=await _reconcileCash(client,session,pending,()=>_current(generation));
          return () {
            _trip=result; cashConfirmed=result.paymentStatus=='succeeded'; _clearCommand();
            if(cashConfirmed&&result.paymentMethod.kind!='cash')error='دفع العميل إلكترونيًا. لا تستلم منه نقدًا';
            if(!cashConfirmed)error='لم يتأكد التحصيل؛ تحقق من حالة الرحلة';
          };
        }
        final receipt = await client.confirmCashReceipt(id:command.id,
          idempotencyKey:command.key,ifMatch:version);
        final current = _trip;
        if (current == null || receipt.tripId != current.id ||
            receipt.amount.currency != 'YER' ||
            current.finalFare == null || receipt.amount.minorUnits != tripDue(current).minorUnits) {
          throw const FormatException('Invalid cash receipt');
        }
        return () { cashConfirmed = true; _clearCommand(); };
      }
      final result = command.kind == 'accept'
          ? await client.acceptOffer(id:command.id,idempotencyKey:command.key,ifMatch:version)
          : await client.transitionTrip(id:command.id,body:TripAction(action:command.kind,startCode:command.code),
              idempotencyKey:command.key,ifMatch:version);
      _validate(result);
      final expected = switch(command.kind) {
        'accept' => 'assigned', 'arrive' => 'arrived', 'start' => 'inProgress',
        'complete' => 'completed', 'noShow'=>'noShow', _ => '',
      };
      if (result.id != (command.tripId ?? command.id) || result.status != expected ||
          (command.kind != 'accept' && (result.version != command.version+1 ||
            result.quote.id != _trip?.quote.id))) {
        throw const FormatException('Invalid command result');
      }
      return () {
        _trip = result; _clearCommand(); _clearOffer();
      };
    }, onFailure:(e) {
      // A definitive first failure may be corrected. After a lost reply
      // retain the same command even on conflict; the server may have committed.
      final code = e is ApiException ? e.problem?.code : null;
      final definitive = e is ApiException && (e.statusCode == 400 || e.statusCode == 403 ||
          e.statusCode == 404 || e.statusCode == 412 ||
          (e.statusCode == 409 && ['offer_expired','offer_already_taken','captain_unavailable',
            'start_code_invalid','start_code_expired','state_conflict'].contains(code)));
      if(commandJournal!=null&&command.kind!='cash') {
        _uncertain=true;
        if(command.kind=='start'&&code=='idempotency_conflict') {
          // A different re-entered code must not create a second command.
          _pending=_Command(command.kind,command.id,command.version,command.key);
        }
      } else if (definitive && !wasUncertain && !(command.kind=='cash'&&cashJournal!=null)) {
        _clearCommand();
        if (['accept','reject'].contains(command.kind)) _clearOffer();
      } else {
        _uncertain = true;
      }
    });
  }

  bool _missingTrip(ApiException e)=>e.statusCode==404&&e.problem?.code=='not_found';

  // A former captain must not retain passenger/trip information. A missing
  // owned pre-arrival trip alone is insufficient to infer a completed release:
  // reconcile the complete owned collection and the current fleet state.
  Future<Trip?> _reconcileReleased(NuqlaClient client,Session session,String oldId,
      bool Function() current)async{
    final actual=await findRecoverableTrip(client,session,_validate,current:current);
    if(!current())throw StateError('Session changed');
    if(actual?.id==oldId)throw const FormatException('Inconsistent released assignment');
    if(actual!=null)return actual;
    final duty=await client.getCaptain();
    if(!current()||duty.id!=session.actorId||!['online','offline','break'].contains(duty.availability))
      throw const FormatException('Assignment release not confirmed');
    return null;
  }

  Future<bool> refreshTrip() {
    final old = _trip;
    if (old == null || unresolved || !live) return Future.value(false);
    return _run(() async {
      final client=scopedApi?.call(_session!)??api;
      Trip result;
      try{result=await client.getTrip(id:old.id);}
      on ApiException catch(e){
        if(scopedApi==null||!_missingTrip(e)||!['assigned','arriving'].contains(old.status))rethrow;
        final session=_session!,generation=_generation;
        // Immediately remove former-trip data and disable actions, even if
        // the subsequent owned collection or duty request fails.
        _assignmentUnconfirmed=true;notifyListeners();
        final actual=await _reconcileReleased(client,session,old.id,()=>_current(generation));
        return (){_trip=actual;_assignmentUnconfirmed=false;_clearOffer();error='تغير إسناد الرحلة؛ تم تحديث الرحلات المسندة';};
      }
      _validate(result);
      if (result.id != old.id || result.version < old.version || result.quote.id != old.quote.id) {
        throw const FormatException('Invalid trip revision');
      }
      return () { _trip = result; _assignmentUnconfirmed=false; };
    });
  }

  // Only a server-projected terminal state can release the captain for a
  // subsequent journey; a cancelled trip must not leave availability stuck.
  bool releaseTerminal() {
    final current=trip;
    if(current==null||busy||unresolved||
        !(['cancelled','noShow'].contains(current.status)||(current.status=='completed'&&current.paymentStatus!='pending')))return false;
    _trip=null;cashConfirmed=false;notifyListeners();return true;
  }

  void finishConfirmed() {
    if (!live || !cashConfirmed || unresolved) return;
    _trip = null; cashConfirmed = false; notifyListeners();
  }
  void _clearOffer() { _expiry?.cancel(); _offer = null; _expired = false; }
  void _clearCommand() { _pending = null; _uncertain = false; }

  void _validate(Trip result) {
    if (result.captainId != _session?.actorId || result.captain?.id != result.captainId ||
        result.rider.id != result.riderId || result.version < 1 ||
        !validPayment(result) || result.quote.amount.currency != 'YER' ||
        result.quote.amount.minorUnits < 0 || result.vehicle == null ||
        !['assigned','arriving','arrived','inProgress','completed','cancelled','noShow'].contains(result.status) ||
        !validDiscount(result) ||
        (result.status == 'completed' && (result.finalFare == null ||
          result.finalFare!.currency != 'YER' || result.finalFare!.minorUnits < 0))) {
      throw const FormatException('Inconsistent owned trip');
    }
  }
  Future<bool> _run(Future<VoidCallback> Function() work,
      {bool clearOfferOnError=false,void Function(Object)? onFailure}) async {
    if (!live || busy) return false;
    final generation = _generation;
    busy = true; error = null; notifyListeners();
    try {
      if (!_current(generation)) return false;
      final apply = await work();
      if (!_current(generation)) return false;
      apply(); return true;
    } catch (e) {
      if (_current(generation)) {
        if (clearOfferOnError) _clearOffer();
        onFailure?.call(e);
        error = errorMessage(e);
      }
      return false;
    } finally {
      if (_current(generation)) { busy = false; notifyListeners(); }
    }
  }
  @override
  void dispose() {
    _disposed = true; ++_generation;
    auth.removeListener(_authChanged);
    _clearOffer(); _clearCommand(); _trip = null;
    super.dispose();
  }
}

final class _Command {
  const _Command(this.kind,this.id,this.version,this.key,{this.reason,this.tripId,this.code});
  final String kind,id,key;
  final int version;
  final String? reason,tripId,code;
}

final class _CommandOutcome {
  const _CommandOutcome(this.trip,this.message);
  final Trip? trip;
  final String? message;
}
