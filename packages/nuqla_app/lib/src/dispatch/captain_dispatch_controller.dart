import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';
import '../trips/trip_recovery.dart';
import 'captain_command.dart';
import 'captain_command_reconciler.dart';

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
  late final _outcomes=CaptainCommandReconciler(cashJournal:cashJournal,commandJournal:commandJournal);
  bool recovered=false;
  bool get recoveryRequired=>scopedApi!=null&&!recovered;
  Session? _session;
  int _generation = 0;
  bool _disposed = false;
  bool busy = false;
  /// The last read of the running trip failed, so what is shown may be old.
  bool stale = false;
  String? error;
  TripOffer? _offer;
  Trip? _trip;
  Timer? _expiry;
  bool _expired = false;
  CaptainCommand? _pending;
  bool _uncertain = false;
  bool cashConfirmed = false;
  bool _assignmentUnconfirmed=false;
  bool get assignmentReconciliationRequired=>live&&_assignmentUnconfirmed;
  bool get live => !_disposed && !auth.busy && !auth.restoring &&
      _session?.role == 'captain' && identical(_session, auth.session);
  TripOffer? get offer => live ? _offer : null;
  Trip? get trip => live&&!_assignmentUnconfirmed ? _trip : null;
  bool get expired => offer != null && (_expired || !offer!.expiresAt.isAfter(appClock.now().toUtc()));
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
          final result=await _outcomes.readTrip(client,session,command,current);
          if(result.version==command.version) {
            if(result.status!='arrived')throw const FormatException('Invalid pending start state');
            // No stored OTP. Require the operator to explicitly re-enter
            // the original digits using the same persisted key.
            return () {
              _trip=result;
              _pending=CaptainCommand('start',command.id,command.version,command.key);
              _uncertain=true;recovered=true;
              error='أعد إدخال رمز البدء الأصلي للتحقق من الطلب السابق';
            };
          }
          await commandJournal!.clear(session.actorId);
          if(_outcomes.needsJourney(result))return (){_trip=result;recovered=true;};
        } else {
          final outcome=await _outcomes.command(client,session,command,null,current);
          final result=outcome.trip;
          if(result!=null&&_outcomes.needsJourney(result))return (){
            _trip=result;recovered=true;error=outcome.message;
          };
        }
      }
      if(pending!=null) {
        final result=await _outcomes.cash(client,session,pending,current);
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
        item.expiresAt.isAfter(appClock.now().toUtc())).toList()
        ..sort((a,b) {
          final order = a.expiresAt.compareTo(b.expiresAt);
          return order == 0 ? a.id.compareTo(b.id) : order;
        });
      return () {
        _expiry?.cancel();
        _offer = visible.firstOrNull; _expired = false;
        final selected = _offer;
        if (selected != null) {
          _expiry = Timer(selected.expiresAt.difference(appClock.now().toUtc()), () {
            if (!_disposed) { _expired = true; notifyListeners(); }
          });
        }
      };
    }, clearOfferOnError:true);
  }

  /// Whether the server still holds the offer shown. When it cannot be asked, the offer is kept.
  Future<bool> offerStands() async {
    final shown=offer,session=_session;
    if(shown==null||session==null)return false;
    try{
      final page=await (scopedApi?.call(session)??api).listOffers(limit:100);
      return page.nextCursor!=null||page.items.any((x)=>x.id==shown.id);
    }catch(_){return true;}
  }
  /// The offer shown is over; the next one may be read.
  void forgetOffer() { if(live&&!busy&&!unresolved){_clearOffer();notifyListeners();} }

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
    if (kind == 'reject' && !rejectionReasons.contains(reason)) {
      return Future.value(false);
    }
    _pending = CaptainCommand(kind,selected.id,selected.version,newRequestKey(),reason:reason,
        tripId:selected.tripId);
    return retry();
  }

  Future<bool> transition(String action,{String? code}) {
    if (!live || busy) return Future.value(false);
    if (_pending != null) {
      if (_pending!.kind != action) return Future.value(false);
      if(needsOriginalStartCode) {
        if(!validStartCode(code))return Future.value(false);
        final p=_pending!;
        _pending=CaptainCommand(p.kind,p.id,p.version,p.key,code:code);
      } else if (_pending!.code != code) return Future.value(false);
      return retry();
    }
    final current = trip;
    if (current == null) return Future.value(false);
    final allowed = switch (action) {
      'arrive' => ['assigned','arriving'].contains(current.status),
      'start' => current.status == 'arrived' && validStartCode(code),
      'complete' => current.status == 'inProgress',
      'noShow' => current.status == 'arrived' && commandJournal!=null,
      'cash' => current.status == 'completed' && current.paymentStatus == 'pending' &&
          current.finalFare != null && current.finalFare!.minorUnits > 0,
      _ => false,
    };
    if (!allowed) return Future.value(false);
    _pending = CaptainCommand(action,current.id,current.version,newRequestKey(),code:code);
    return retry();
  }

  Future<bool> retry() {
    final command = _pending;
    if (command == null || needsOriginalStartCode) return Future.value(false);
    final wasUncertain = _uncertain;
    final session=_session;
    final generation=_generation;
    return _run(() async {
      final client=session==null?api:(scopedApi?.call(session)??api);
      if(commandJournal!=null&&command.kind!='cash') {
        if(session==null)throw StateError('No session');
        final offer=command.aboutOffer;
        final pending=PendingCaptainCommand(command.kind,command.id,command.tripId??command.id,
            command.version,command.key,fareQuoteId:offer?null:_trip?.quote.id,reason:command.reason);
        await commandJournal!.write(session.actorId,pending);
        if(!_current(generation))throw StateError('Session changed');
        final result=await _outcomes.command(client,session,pending,command.code,()=>_current(generation));
        return () {
          _trip=result.trip;_clearCommand();_clearOffer();error=result.message;
        };
      }
      if (command.kind == 'reject') {
        await client.rejectOffer(id:command.id,body:Reason(reasonCode:command.reason!),
          idempotencyKey:command.key,ifMatch:command.revision);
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
          final result=await _outcomes.cash(client,session,pending,()=>_current(generation));
          return () {
            _trip=result; cashConfirmed=result.paymentStatus=='succeeded'; _clearCommand();
            if(cashConfirmed&&result.paymentMethod.kind!='cash')error='دفع العميل إلكترونيًا. لا تستلم منه نقدًا';
            if(!cashConfirmed)error='لم يتأكد التحصيل؛ تحقق من حالة الرحلة';
          };
        }
        final receipt = await client.confirmCashReceipt(id:command.id,
          idempotencyKey:command.key,ifMatch:command.revision);
        final current = _trip;
        if (current == null || receipt.tripId != current.id ||
            receipt.amount.currency != 'YER' ||
            current.finalFare == null || receipt.amount.minorUnits != tripDue(current).minorUnits) {
          throw const FormatException('Invalid cash receipt');
        }
        return () { cashConfirmed = true; _clearCommand(); };
      }
      final result = command.kind == 'accept'
          ? await client.acceptOffer(id:command.id,idempotencyKey:command.key,ifMatch:command.revision)
          : await client.transitionTrip(id:command.id,body:TripAction(action:command.kind,startCode:command.code),
              idempotencyKey:command.key,ifMatch:command.revision);
      _validate(result);
      if (result.id != (command.tripId ?? command.id) || result.status != stateAfter(command.kind) ||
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
      if(command.kind=='cash'&&code=='payment_pending') {
        _clearCommand();
      } else if(commandJournal!=null&&command.kind!='cash') {
        _uncertain=true;
        if(command.kind=='start'&&code=='idempotency_conflict') {
          // A different re-entered code must not create a second command.
          _pending=CaptainCommand(command.kind,command.id,command.version,command.key);
        }
      } else if (isDefinitiveRefusal(e) && !wasUncertain && !(command.kind=='cash'&&cashJournal!=null)) {
        _clearCommand();
        if (command.aboutOffer) _clearOffer();
      } else {
        _uncertain = true;
      }
    });
  }

  Future<bool> refreshTrip() {
    final old = _trip;
    if (old == null || unresolved || !live) return Future.value(false);
    return _run(() async {
      final client=scopedApi?.call(_session!)??api;
      Trip result;
      try{result=await client.getTrip(id:old.id);}
      on ApiException catch(e){
        if(scopedApi==null||!_outcomes.missingTrip(e)||!['assigned','arriving'].contains(old.status))rethrow;
        final session=_session!,generation=_generation;
        // Immediately remove former-trip data and disable actions, even if
        // the subsequent owned collection or duty request fails.
        _assignmentUnconfirmed=true;notifyListeners();
        final actual=await _outcomes.released(client,session,old.id,()=>_current(generation));
        return (){_trip=actual;_assignmentUnconfirmed=false;_clearOffer();error='تغير إسناد الرحلة؛ تم تحديث الرحلات المسندة';};
      }
      _validate(result);
      if (result.id != old.id || result.version < old.version || result.quote.id != old.quote.id) {
        throw const FormatException('Invalid trip revision');
      }
      return () { _trip = result; _assignmentUnconfirmed=false; stale=false; };
    }, onFailure: (_) => stale = true);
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

  void _validate(Trip result)=>checkOwnedTrip(result,_session?.actorId);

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
