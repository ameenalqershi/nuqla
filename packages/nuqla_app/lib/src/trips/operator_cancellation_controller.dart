import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../dispatch/trip_reassignment_controller.dart' show TripReassignmentController;
import '../network/request_key.dart';
import '../shared/error_message.dart';

/// Operator cancellation of one trip revision: server quote first, explicit
/// confirmation second. All state applies only to the exact trip id/version
/// it was quoted for, so a changed trip can never be cancelled by mistake.
final class OperatorCancellationController extends ChangeNotifier {
  OperatorCancellationController(this.auth,this.client,Map<String,String> reasons)
      :reasons=Map.unmodifiable(reasons),_session=auth.session{
    if(!TripReassignmentController.validReasons(reasons))throw ArgumentError('Explicit cancellation reasons required');
    auth.addListener(_sessionChanged);
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  final Map<String,String> reasons;
  Session? _session;
  bool _disposed=false,busy=false,_pending=false;
  int _generation=0;
  String? error,_key;
  CancellationQuote? _quote;

  bool get permitted=>!_disposed&&!auth.busy&&!auth.restoring&&_session!=null&&
      identical(_session,auth.session)&&_session!.role=='control'&&
      _session!.expiresAt.isAfter(DateTime.now().toUtc())&&
      _session!.permissions.contains('trp-02.quoteCancellation')&&
      _session!.permissions.contains('trp-01.transitionTrip');
  bool eligible(Trip? t)=>permitted&&t!=null&&t.paymentMethod.kind=='cash'&&
      ['searching','assigned','arriving','arrived'].contains(t.status);
  CancellationQuote? quoteFor(Trip? t){
    final q=_quote;
    return eligible(t)&&q!=null&&q.tripId==t!.id&&q.tripVersion==t.version&&
        (_pending||q.expiresAt.isAfter(DateTime.now().toUtc()))?q:null;
  }
  /// The command was sent and its outcome is not known yet.
  bool unresolvedFor(Trip? t)=>_pending&&quoteFor(t)!=null;
  bool canQuote(Trip? t)=>eligible(t)&&!busy&&!unresolvedFor(t);
  bool canConfirm(Trip? t)=>!busy&&quoteFor(t)!=null;

  void _clear(){_quote=null;_key=null;_pending=false;}
  Future<bool> quote(Trip t,String reason)async{
    if(!canQuote(t)||!reasons.containsKey(reason))return false;
    final generation=++_generation,session=_session!;
    _clear();busy=true;error=null;notifyListeners();
    bool current()=>permitted&&generation==_generation;
    try{
      final q=await client(session).quoteCancellation(id:t.id,body:CancellationRequest(reasonCode:reason));
      if(!current())return false;
      if(q.tripId!=t.id||q.reasonCode!=reason||q.tripVersion!=t.version||!q.canCancel||
          q.currency!='YER'||q.fee.currency!='YER'||q.fee.minorUnits<0||
          !q.expiresAt.isAfter(DateTime.now().toUtc()))
        throw const FormatException('Invalid cancellation quote');
      _quote=q;return true;
    }catch(e){if(current())error=errorMessage(e);return false;}
    finally{if(current())busy=false;if(!_disposed)notifyListeners();}
  }
  /// True only after the server confirms this cancellation. After a lost reply
  /// the identical command and key are kept for an exact retry.
  Future<bool> confirm(Trip t)async{
    if(!canConfirm(t))return false;
    final generation=++_generation,session=_session!,q=_quote!,key=_key??=newRequestKey();
    _pending=true;busy=true;error=null;notifyListeners();
    bool current()=>permitted&&generation==_generation;
    try{
      final result=await client(session).transitionTrip(id:t.id,
          body:TripAction(action:'cancel',reasonCode:q.reasonCode,cancellationQuoteId:q.id),
          idempotencyKey:key,ifMatch:'"${q.tripVersion}"');
      if(!current())return false;
      if(result.id!=t.id||result.status!='cancelled'||result.version!=t.version+1||
          result.cancellationReasonCode!=q.reasonCode||result.quote.id!=t.quote.id)
        throw const FormatException('Invalid cancellation result');
      _clear();return true;
    }catch(e){
      if(current()){
        error=errorMessage(e);
        if(e is ApiException&&[400,403,404,409,412].contains(e.statusCode))_clear();
      }
      return false;
    }finally{if(current())busy=false;if(!_disposed)notifyListeners();}
  }
  void _sessionChanged(){
    final next=auth.busy||auth.restoring?null:auth.session;
    if(_disposed||identical(next,_session))return;
    _session=next;++_generation;busy=false;error=null;_clear();notifyListeners();
  }
  @override
  void dispose(){_disposed=true;++_generation;auth.removeListener(_sessionChanged);super.dispose();}
}
