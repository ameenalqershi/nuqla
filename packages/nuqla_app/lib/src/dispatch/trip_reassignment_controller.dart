import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

/// Operator choice of a replacement captain for one selected trip revision.
/// Candidates are advisory. The command is bound to the exact trip version and
/// keeps one key until the server gives a definitive answer, so a lost reply
/// can only be retried, never turned into a second release.
final class TripReassignmentController extends ChangeNotifier {
  TripReassignmentController(this.auth,this.client,Map<String,String> reasons)
      :reasons=Map.unmodifiable(reasons),_session=auth.session{
    if(!validReasons(reasons))throw ArgumentError('Explicit reassignment reasons required');
    auth.addListener(_sessionChanged);
  }
  static const pageSize=3;
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  final Map<String,String> reasons;
  Session? _session;
  bool _disposed=false,busy=false,_stale=false;
  int _generation=0,_epoch=0;
  String? error;
  Trip? _trip;
  List<DispatchCandidate> _rows=const [];
  String? _captain,_reason,_cursor,_next,_key;
  TripReassignment? _pending;
  final _back=<String?>[];

  static bool validReasons(Map<String,String> value)=>value.isNotEmpty&&value.length<=32&&
      value.entries.every((e)=>e.key.isNotEmpty&&e.key.length<=128&&e.key.trim()==e.key&&e.value.trim().isNotEmpty);
  /// `code=label;code=label`, matching the server's configured reason codes.
  static Map<String,String> parseReasons(String raw){
    final result=<String,String>{};
    for(final part in raw.split(';').where((p)=>p.trim().isNotEmpty)){
      final split=part.indexOf('=');
      if(split<1||result.containsKey(part.substring(0,split).trim()))
        throw ArgumentError('Invalid reassignment reasons');
      result[part.substring(0,split).trim()]=part.substring(split+1).trim();
    }
    return result;
  }

  bool get live=>!_disposed&&!auth.busy&&!auth.restoring&&_session!=null&&
      identical(_session,auth.session)&&_session!.role=='control'&&
      _session!.expiresAt.isAfter(DateTime.now().toUtc());
  bool get permitted=>live&&_session!.permissions.contains('dsp-01.listDispatchCandidates')&&
      _session!.permissions.contains('dsp-01.reassignTrip');
  bool eligible(Trip? t)=>permitted&&t!=null&&t.paymentMethod.kind=='cash'&&
      ['assigned','arriving'].contains(t.status)&&t.captainId!=null&&t.arrivedAt==null;
  Trip? get trip=>permitted?_trip:null;
  List<DispatchCandidate> get rows=>trip==null?const []:_rows;
  /// Changes whenever the visible page is replaced.
  int get epoch=>_epoch;
  bool get unresolved=>_pending!=null;
  bool get needsRefresh=>_stale;
  String? get captainId=>_captain;
  String? get reasonCode=>_reason;
  bool get canChoose=>trip!=null&&!busy&&!unresolved&&!_stale;
  bool get canSubmit=>trip!=null&&!busy&&!_stale&&(unresolved||_captain!=null&&_reason!=null);

  bool open(Trip value){
    if(busy||!eligible(value))return false;
    final same=_trip?.id==value.id&&_trip?.version==value.version;
    if(!same||_stale)_reset();
    _trip=value;notifyListeners();return true;
  }
  void close(){
    // A command without a definitive answer survives leaving the screen.
    if(unresolved)return;
    _reset();notifyListeners();
  }
  void _reset(){
    ++_generation;++_epoch;busy=false;_stale=false;error=null;_trip=null;_rows=const [];
    _captain=null;_reason=null;_cursor=null;_next=null;_key=null;_pending=null;_back.clear();
  }
  void choose(DispatchCandidate row){
    if(!canChoose||!_rows.any((r)=>identical(r,row)))return;
    _captain=row.captainId;error=null;notifyListeners();
  }
  void chooseReason(String code){
    if(!canChoose||!reasons.containsKey(code))return;
    _reason=code;error=null;notifyListeners();
  }
  Future<void> load()async{
    if(!canChoose)return;
    _back.clear();await _page(null);
  }
  Future<void> next()async{
    if(!canChoose||_next==null)return;
    final previous=_cursor;await _page(_next,push:true,previous:previous);
  }
  Future<void> previous()async{
    if(!canChoose||_back.isEmpty)return;
    await _page(_back.last,pop:true);
  }
  Future<void> _page(String? cursor,{bool push=false,bool pop=false,String? previous})async{
    final generation=++_generation,session=_session!,t=_trip!;
    ++_epoch;busy=true;error=null;_rows=const [];_captain=null;notifyListeners();
    bool current()=>permitted&&generation==_generation;
    try{
      final page=await client(session).listDispatchCandidates(id:t.id,cursor:cursor,limit:pageSize);
      if(!current())return;
      final ids=<String>{};
      if(page.items.length>pageSize||page.items.any((c)=>!ids.add(c.captainId)||!c.available||
          c.captainId==t.captainId||c.captainId==t.riderId||c.displayName.trim().isEmpty||
          c.pickupEtaSeconds<=0||c.pickupDistanceMeters<=0||(c.rating!=null&&(c.rating!<1||c.rating!>5))))
        throw const FormatException('Invalid candidate page');
      final next=page.nextCursor;
      if(next!=null&&(!RegExp(r'^[0-9a-f]{32}$').hasMatch(next)||next==cursor||_back.contains(next)&&!pop))
        throw const FormatException('Invalid candidate cursor');
      _rows=List.unmodifiable(page.items);_cursor=cursor;_next=next;
      if(push)_back.add(previous);if(pop)_back.removeLast();
    }catch(e){
      if(current()){
        _next=null;error=errorMessage(e);
        // Conflict here means the trip itself moved on, or routes are down.
        if(e is ApiException&&[403,404].contains(e.statusCode))_stale=true;
      }
    }finally{if(current()){busy=false;notifyListeners();}}
  }

  /// Returns the released trip only when the server confirms this command.
  Future<Trip?> submit()async{
    if(!canSubmit)return null;
    final session=_session!,generation=++_generation,t=_trip!;
    final command=_pending??=TripReassignment(captainId:_captain!,reasonCode:_reason!);
    final key=_key??=newRequestKey();
    busy=true;error=null;notifyListeners();
    bool current()=>permitted&&generation==_generation;
    try{
      final result=await client(session).reassignTrip(body:command,id:t.id,
          idempotencyKey:key,ifMatch:'"${t.version}"');
      if(!current())return null;
      if(result.id!=t.id||result.status!='searching'||result.captainId!=null||
          result.version!=t.version+1||result.quote.id!=t.quote.id)
        throw const FormatException('Invalid reassignment result');
      _reset();return result;
    }catch(e){
      if(current()){
        error=errorMessage(e);
        // Any definitive refusal ends this command. Because it was bound to
        // one trip version, the operator must re-read the trip before another.
        if(e is ApiException&&[400,403,404,409,412].contains(e.statusCode)){
          _pending=null;_key=null;_stale=true;
        }
      }
      return null;
    }finally{if(current()){busy=false;}if(!_disposed)notifyListeners();}
  }
  void _sessionChanged(){
    final next=auth.busy||auth.restoring?null:auth.session;
    if(_disposed||identical(next,_session)&&live)return;
    _session=next;_reset();notifyListeners();
  }
  @override
  void dispose(){_disposed=true;++_generation;auth.removeListener(_sessionChanged);super.dispose();}
}
