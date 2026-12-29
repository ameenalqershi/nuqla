import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../shared/list_filter.dart';
import '../shared/error_message.dart';
import 'trip_recovery.dart' show receiptMatches,samePayment,validDiscount,validPayment;

/// Read-only history, never writes into the live journey controller.
/// Each page, selected trip and cash receipt is bound to one current session.
final class TripHistoryController extends ChangeNotifier {
  TripHistoryController(this.auth,this.client,this.role):_session=auth.session{
    auth.addListener(_sessionChanged);
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  final String role;
  Session? _session;
  int _generation=0;
  bool _disposed=false;
  bool busy=false;
  /// A page of the list is on its way, not a trip of it.
  bool listing=false;
  String? error;
  List<Trip> _rows=const [];
  Trip? _selected;
  TripReceipt? _receipt;
  String? _cursor,_next;
  final _back=<String?>[];
  bool get live=>!_disposed&&!auth.busy&&!auth.restoring&&_session!=null&&
      identical(_session,auth.session)&&_session!.role==role;
  List<Trip> get rows=>canList?List.unmodifiable(_rows):const [];
  Trip? get selected=>canDetail?_selected:null;
  TripReceipt? get receipt=>live?_receipt:null;
  int get _pageSize=>role=='control'?25:3;
  bool get canList=>live&&(role!='control'||_session!.permissions.contains('trp-01.listTrips'));
  bool get canDetail=>live&&(role!='control'||_session!.permissions.contains('trp-01.getTrip'));
  bool get canReceipt=>selected?.status=='completed'&&['succeeded','refunded'].contains(selected?.paymentStatus)&&selected?.finalFare!=null;
  bool _current(int g)=>live&&g==_generation;

  void _sessionChanged(){
    if(_disposed)return;
    final next=auth.busy||auth.restoring?null:auth.session;
    if(!identical(next,_session)||!live){_session=next;filter=ListFilter();reset();}
  }
  void reset(){
    if(_disposed)return;
    ++_generation;busy=false;listing=false;error=null;moreError=null;_rows=const [];_selected=null;_receipt=null;
    _cursor=null;_next=null;_back.clear();notifyListeners();
  }
  void clearSelection(){
    if(_disposed)return;
    ++_generation;busy=false;listing=false;error=null;_selected=null;_receipt=null;notifyListeners();
  }
  static const states=['searching','assigned','arriving','arrived','inProgress','completed','cancelled','noShow'];
  static bool _validMoney(Money m)=>m.currency=='YER'&&m.minorUnits>=0;
  void _validate(Trip trip){
    if(!live||trip.version<1||trip.referenceNumber.trim().isEmpty||
        !states.contains(trip.status)||!validPayment(trip)||
        trip.rider.id!=trip.riderId||
        (role=='rider'&&trip.riderId!=_session!.actorId||role=='captain'&&trip.captainId!=_session!.actorId)||
        (trip.captainId!=null&&trip.captain?.id!=trip.captainId)||
        !validDiscount(trip)||!_validMoney(trip.quote.amount)||(trip.finalFare!=null&&!_validMoney(trip.finalFare!))||
        (trip.status=='completed'&&(trip.finalFare==null||trip.completedAt==null))||
        trip.pickup.label.trim().isEmpty||trip.destination.label.trim().isEmpty)
      throw const FormatException('Invalid owned trip history');
  }
  /// What staff chose on the trip filter; a person's own history is never filtered.
  ListFilter filter=ListFilter();
  DateTime? _since;
  Future<void> load([ListFilter? next])async{
    reset();filter=next??ListFilter();_since=filter.since(appClock.now());
    await _page(null);
  }
  bool get hasNext=>!busy&&_next!=null;
  /// The newest page is in view, so reading it again keeps the place in the list.
  bool get atTop=>canList&&!busy&&_cursor==null;
  /// More trips wait on the server below the ones read; staff read them as the list scrolls.
  bool get hasMore=>_next!=null;
  /// Why the page after the rows did not come; asking for it again is [more].
  String? moreError;
  /// Reads the page after the rows shown and puts it under them.
  Future<void> more()async{
    if(!live||busy||_next==null||role!='control')return;
    moreError=null;
    await _page(_next,append:true);
  }
  /// Back on the list: the newest page with the same filter puts newer trips above the rows and
  /// updates the ones it holds, the rest stay as read. With no row in common, the list is read again.
  Future<void> fresh()async{
    if(!canList||busy||role!='control')return;
    if(_rows.isEmpty)return load(filter);
    final g=_generation,session=_session!;
    try{
      final page=await _list(session,null);
      if(!_current(g)||busy)return;
      for(final trip in page.items)_validate(trip);
      final known={for(final (i,t) in _rows.indexed)t.id:i};
      if(!page.items.any((t)=>known.containsKey(t.id))){await load(filter);return;}
      final rows=[..._rows],newer=page.items.takeWhile((t)=>!known.containsKey(t.id)).toList();
      for(final trip in page.items.skip(newer.length)){
        final at=known[trip.id];
        if(at!=null&&trip.version>=rows[at].version)rows[at]=trip;
      }
      _rows=List.unmodifiable([...newer,...rows]);notifyListeners();
    }catch(_){/* The rows already read stay; the next visit asks again. */}
  }
  Future<TripPage> _list(Session session,String? cursor)=>client(session).listTrips(cursor:cursor,limit:_pageSize,
      status:filter.status,from:_since,cityId:filter.city?.id,categoryId:filter.category?.id,riderId:filter.rider?.profile.id,
      query:role=='control'?filter.query:null);
  Future<void> next()async{
    if(!live||busy||_next==null)return;
    final previous=_cursor,target=_next;
    await _page(target,pushPrevious:previous,push:true);
  }
  Future<void> previous()async{
    if(!live||busy||_back.isEmpty)return;
    await _page(_back.last,pop:true);
  }
  Future<void> _page(String? cursor,{String? pushPrevious,bool push=false,bool pop=false,bool append=false})async{
    if(!canList||busy)return;
    final g=++_generation,session=_session!;
    busy=true;listing=true;error=null;if(!append)_rows=const [];_selected=null;_receipt=null;notifyListeners();
    try{
      final page=await _list(session,cursor);
      if(!_current(g))return;
      final ids={if(append)for(final t in _rows)t.id};
      DateTime? prior=append&&_rows.isNotEmpty?_rows.last.bookedAt:null;
      if(page.items.length>_pageSize)throw const FormatException('Oversized trip page');
      for(final trip in page.items){
        _validate(trip);
        if(filter.rider!=null&&trip.riderId!=filter.rider!.profile.id)throw const FormatException('Unexpected customer trip');
        if(!ids.add(trip.id)||prior!=null&&trip.bookedAt.isAfter(prior))
          throw const FormatException('Invalid history order');
        prior=trip.bookedAt;
      }
      final next=page.nextCursor;
      if(next!=null&&(page.items.isEmpty||!RegExp(r'^[0-9a-fA-F]{32}$').hasMatch(next)||
          next.toLowerCase()!=page.items.last.id.replaceAll('-','').toLowerCase()||
          next==cursor||_back.contains(next)&&!pop))
        throw const FormatException('Invalid history cursor');
      _rows=List.unmodifiable([if(append)..._rows,...page.items]);_cursor=cursor;_next=next;
      if(push)_back.add(pushPrevious);
      if(pop)_back.removeLast();
    }catch(e){
      // A page under the rows that failed is asked for again; the rows stay.
      if(_current(g)){if(append){moreError=errorMessage(e);}else{_next=null;error=errorMessage(e);}}
    }finally{
      if(_current(g)){busy=false;listing=false;notifyListeners();}
    }
  }
  Future<bool> select(Trip row)async=>canList&&_rows.any((item)=>identical(item,row))&&await _select(row.id,row);
  /// Opens a trip that is not on the page in view, such as the one a notice names.
  Future<bool> selectId(String id)=>_select(id,null);
  Future<bool> _select(String id,Trip? row)async{
    if(!canDetail||busy)return false;
    final g=++_generation,session=_session!;
    busy=true;error=null;_selected=null;_receipt=null;notifyListeners();
    try{
      final trip=await client(session).getTrip(id:id);
      if(!_current(g))return false;
      _validate(trip);
      if(trip.id!=id||row!=null&&(trip.version<row.version||trip.quote.id!=row.quote.id||
          !samePayment(trip,row)))
        throw const FormatException('Trip changed identity');
      _selected=trip;
      return true;
    }catch(e){if(_current(g)){error=errorMessage(e);if(role=='control'&&e is ApiException&&[401,403,404].contains(e.statusCode)){_rows=const [];_next=null;}}return false;}
    finally{if(_current(g)){busy=false;notifyListeners();}}
  }
  Future<bool> refreshSelected()async{
    final prior=selected;
    if(prior==null||busy||!canDetail)return false;
    final g=++_generation,session=_session!;
    busy=true;error=null;_selected=null;_receipt=null;notifyListeners();
    try{
      final t=await client(session).getTrip(id:prior.id);
      if(!_current(g))return false;
      _validate(t);
      if(t.id!=prior.id||t.version<prior.version||t.quote.id!=prior.quote.id||
          !samePayment(t,prior))throw const FormatException('Trip changed identity');
      _selected=t;return true;
    }catch(e){if(_current(g)){error=errorMessage(e);if(role=='control'&&e is ApiException&&[401,403,404].contains(e.statusCode)){_rows=const [];_next=null;}}return false;}
    finally{if(_current(g)){busy=false;notifyListeners();}}
  }
  Future<bool> loadReceipt()async{
    final trip=selected;
    if(!canReceipt||trip==null||busy)return false;
    final g=++_generation,session=_session!;
    busy=true;error=null;_receipt=null;notifyListeners();
    try{
      final result=await client(session).getReceipt(id:trip.id);
      if(!_current(g)||!identical(trip,_selected))return false;
      if(result.tripId!=trip.id||result.paymentMethod.id!=trip.paymentMethod.id||
          [result.fare,result.waitingFee,result.tip,result.discount,result.paid]
            .any((m)=>!_validMoney(m))||
          !receiptMatches(result,trip)||
          result.issuedAt.isBefore(trip.completedAt!))
        throw const FormatException('Invalid owned cash receipt');
      _receipt=result;return true;
    }catch(e){if(_current(g)){error=errorMessage(e);if(role=='control'&&e is ApiException&&[401,403,404].contains(e.statusCode)){_rows=const [];_next=null;}}return false;}
    finally{if(_current(g)){busy=false;notifyListeners();}}
  }
  @override
  void dispose(){_disposed=true;++_generation;auth.removeListener(_sessionChanged);super.dispose();}
}
