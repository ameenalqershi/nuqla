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
  CaptainDispatchController(this.api, this.auth,{this.scopedApi}) : _session = auth.session {
    auth.addListener(_authChanged);
  }
  final NuqlaClient api;
  final AuthController auth;
  final NuqlaClient Function(Session)? scopedApi;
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
  bool get live => !_disposed && !auth.busy && !auth.restoring &&
      _session?.role == 'captain' && identical(_session, auth.session) &&
      _session!.expiresAt.isAfter(DateTime.now().toUtc());
  TripOffer? get offer => live ? _offer : null;
  Trip? get trip => live ? _trip : null;
  bool get expired => offer != null && (_expired || !offer!.expiresAt.isAfter(DateTime.now().toUtc()));
  bool get unresolved => live && _pending != null;
  String? get pendingKind => live ? _pending?.kind : null;
  bool _current(int generation) => live && generation == _generation;
  void _authChanged() {
    if (_disposed) return;
    final next = auth.busy || auth.restoring ? null : auth.session;
    if (!identical(next, _session)) {
      _session = next; ++_generation;
      _clearOffer(); _trip = null; _pending = null;
      _uncertain = false; cashConfirmed = false; busy = false; error = null; recovered=false;
      notifyListeners();
    }
  }

  Future<bool> recover() {
    if(!recoveryRequired)return Future.value(true);
    if(!live||busy)return Future.value(false);
    final session=_session!,generation=_generation;
    return _run(() async {
      final result=await findRecoverableTrip(scopedApi!(session),session,_validate,
        current:()=>_current(generation));
      return () {
        recovered=true;
        if(result!=null && (activeTripStates.contains(result.status) ||
            (result.status=='completed'&&result.paymentStatus=='pending'))) _trip=result;
      };
    });
  }

  Future<bool> loadOffer() {
    if (unresolved || trip != null || recoveryRequired) return Future.value(false);
    return _run(() async {
      final page = await api.listOffers(limit:100);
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
      if (_pending!.kind != action || _pending!.code != code) return Future.value(false);
      return retry();
    }
    final current = trip;
    if (current == null) return Future.value(false);
    final allowed = switch (action) {
      'arrive' => ['assigned','arriving'].contains(current.status),
      'start' => current.status == 'arrived' && RegExp(r'^[0-9]{6}$').hasMatch(code ?? ''),
      'complete' => current.status == 'inProgress',
      'cash' => current.status == 'completed' && current.paymentStatus == 'pending' &&
          current.finalFare != null && current.finalFare!.minorUnits > 0,
      _ => false,
    };
    if (!allowed) return Future.value(false);
    _pending = _Command(action,current.id,current.version,newRequestKey(),code:code);
    return retry();
  }

  Future<bool> retry() {
    final command = _pending;
    if (command == null) return Future.value(false);
    final wasUncertain = _uncertain;
    return _run(() async {
      final version = '"${command.version}"';
      if (command.kind == 'reject') {
        await api.rejectOffer(id:command.id,body:Reason(reasonCode:command.reason!),
          idempotencyKey:command.key,ifMatch:version);
        return () { _clearCommand(); _clearOffer(); };
      }
      if (command.kind == 'cash') {
        final receipt = await api.confirmCashReceipt(id:command.id,
          idempotencyKey:command.key,ifMatch:version);
        final current = _trip;
        if (current == null || receipt.tripId != current.id ||
            receipt.amount.currency != 'YER' ||
            receipt.amount.minorUnits != current.finalFare?.minorUnits) {
          throw const FormatException('Invalid cash receipt');
        }
        return () { cashConfirmed = true; _clearCommand(); };
      }
      final result = command.kind == 'accept'
          ? await api.acceptOffer(id:command.id,idempotencyKey:command.key,ifMatch:version)
          : await api.transitionTrip(id:command.id,body:TripAction(action:command.kind,startCode:command.code),
              idempotencyKey:command.key,ifMatch:version);
      _validate(result);
      final expected = switch(command.kind) {
        'accept' => 'assigned', 'arrive' => 'arrived', 'start' => 'inProgress',
        'complete' => 'completed', _ => '',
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
      if (definitive && !wasUncertain) {
        _clearCommand();
        if (['accept','reject'].contains(command.kind)) _clearOffer();
      } else {
        _uncertain = true;
      }
    });
  }

  Future<bool> refreshTrip() {
    final old = trip;
    if (old == null || unresolved) return Future.value(false);
    return _run(() async {
      final result = await api.getTrip(id:old.id);
      _validate(result);
      if (result.id != old.id || result.version < old.version || result.quote.id != old.quote.id) {
        throw const FormatException('Invalid trip revision');
      }
      return () { _trip = result; };
    });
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
        result.paymentMethod.kind != 'cash' || result.quote.amount.currency != 'YER' ||
        result.quote.amount.minorUnits < 0 || result.vehicle == null ||
        !['assigned','arriving','arrived','inProgress','completed','cancelled'].contains(result.status) ||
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
