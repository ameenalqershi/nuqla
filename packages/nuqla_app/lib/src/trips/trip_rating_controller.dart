import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../shared/error_message.dart';
import 'trip_recovery.dart' show validPayment;

/// Rating is independent of the live trip mutation controller. One deterministic
/// actor-scoped operation key per trip permits exact retry even after restart.
final class TripRatingController extends ChangeNotifier {
  TripRatingController(this.auth,this.client,this.role):_session=auth.session {
    auth.addListener(_sessionChanged);
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  final String role;
  Session? _session;
  bool _disposed=false,busy=false,listBusy=false;
  int _generation=0,_listGeneration=0;
  Trip? _trip;
  TripRating? _pending;
  final _submitted=<String>{};
  String? error,listError;
  int score=0;
  List<ReceivedRating> _rows=const [];
  String? _cursor,_next;
  final _back=<String?>[];
  bool get live=>!_disposed&&!auth.busy&&!auth.restoring&&_session!=null&&
      identical(_session,auth.session)&&_session!.role==role;
  Trip? get trip=>live?_trip:null;
  bool get locked=>_pending!=null;
  /// The trip in front has its rating, from here or from another phone.
  bool get settled=>trip!=null&&_submitted.contains(trip!.id);
  bool get canSubmit=>live&&trip!=null&&!busy&&!_submitted.contains(trip!.id)&&
      (locked||score>=1&&score<=5);
  List<ReceivedRating> get rows=>live?List.unmodifiable(_rows):const [];
  bool eligible(Trip? t)=>live&&t!=null&&t.status=='completed'&&
      validPayment(t)&&t.captainId!=null&&
      t.rider.id==t.riderId&&t.captain?.id==t.captainId&&
      t.riderId!=t.captainId&&t.completedAt!=null&&t.finalFare!=null&&
      (role=='rider'?t.riderId==_session!.actorId:t.captainId==_session!.actorId)&&
      !_submitted.contains(t.id);
  bool open(Trip t){
    if(busy||!eligible(t))return false;
    if(_trip?.id!=t.id){
      ++_generation;_trip=t;_pending=null;score=0;error=null;
    }
    notifyListeners();return true;
  }
  void choose(int value){
    if(!live||busy||locked||trip==null||value<1||value>5)return;
    score=value;notifyListeners();
  }
  void abandon(){
    if(busy)return;
    ++_generation;_trip=null;_pending=null;score=0;error=null;notifyListeners();
  }
  Future<bool> submit(String raw)async {
    if(!canSubmit)return false;
    final session=_session!,generation=_generation,t=trip!;
    final comment=raw.trim();
    if(!locked&&(comment.length>1000||comment.contains('\u0000')))return false;
    final payload=_pending??TripRating(score:score,comment:comment.isEmpty?null:comment);
    _pending=payload;busy=true;error=null;notifyListeners();
    bool current()=>live&&generation==_generation&&identical(session,_session);
    try{
      final result=await client(session).rateTrip(body:payload,id:t.id,
          idempotencyKey:'rating-v1-${t.id}');
      if(!current())return false;
      if(result.tripId!=t.id||result.score!=payload.score||result.tipPayment!=null)
        throw const FormatException('Invalid rating receipt');
      _submitted.add(t.id);_pending=null;_trip=null;score=0;
      return true;
    }catch(e){
      if(current()){
        error=errorMessage(e);
        // The server's definitive conflict proves another rating already
        // exists or the original request differs. Never generate another key.
        if(e is ApiException&&e.statusCode==409){
          _submitted.add(t.id);_pending=null;
          error='سبق أن قيّمت هذه الرحلة';
        }
      }
      return false;
    }finally{if(current()){busy=false;notifyListeners();}}
  }
  Future<void> loadReceived()async{
    ++_listGeneration;listBusy=false;_cursor=null;_next=null;_back.clear();
    await _page(null);
  }
  /// The newest page is in view, so reading it again keeps the place in the list.
  bool get atTop=>!listBusy&&_cursor==null;
  bool get hasNext=>!listBusy&&_next!=null;
  Future<void> next()async{
    if(listBusy||_next==null)return;
    final old=_cursor;await _page(_next,push:true,previous:old);
  }
  Future<void> previous()async{
    if(listBusy||_back.isEmpty)return;
    await _page(_back.last,pop:true);
  }
  Future<void> _page(String? cursor,{bool push=false,bool pop=false,String? previous})async{
    if(!live||role!='captain'||listBusy)return;
    final generation=++_listGeneration,session=_session!;
    listBusy=true;listError=null;_rows=const [];notifyListeners();
    bool current()=>live&&generation==_listGeneration&&identical(session,_session);
    try{
      final page=await client(session).listReceivedRatings(cursor:cursor,limit:3);
      if(!current())return;
      final ids=<String>{};
      DateTime? last;
      for(final row in page.items){
        if(row.score<1||row.score>5||!ids.add(row.id)||
            row.createdAt.isAfter(appClock.now().toUtc().add(const Duration(minutes:5)))||
            (last!=null&&row.createdAt.isAfter(last)))throw const FormatException('Invalid rating page');
        last=row.createdAt;
      }
      final next=page.nextCursor;
      if(page.items.length>3||(next!=null&&(page.items.isEmpty||next==cursor||
          next!=page.items.last.id.replaceAll('-','').toLowerCase()||(_back.contains(next)&&!pop))))
        throw const FormatException('Invalid rating cursor');
      _rows=List.unmodifiable(page.items);_cursor=cursor;_next=next;
      if(push)_back.add(previous);if(pop)_back.removeLast();
    }catch(e){if(current()){listError=errorMessage(e);_next=null;}}
    finally{if(current()){listBusy=false;notifyListeners();}}
  }
  void _sessionChanged(){
    final next=auth.busy||auth.restoring?null:auth.session;
    if(identical(next,_session))return;
    _session=next;++_generation;++_listGeneration;_trip=null;_pending=null;
    _submitted.clear();score=0;busy=false;listBusy=false;error=null;listError=null;
    _rows=const [];_cursor=null;_next=null;_back.clear();notifyListeners();
  }
  @override
  void dispose(){_disposed=true;++_generation;++_listGeneration;auth.removeListener(_sessionChanged);super.dispose();}
}
