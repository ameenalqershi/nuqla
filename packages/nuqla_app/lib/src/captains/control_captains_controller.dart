import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../shared/list_filter.dart';
import '../shared/error_message.dart';

/// Read-only control view of granted captains and their current documents.
/// Nothing here approves or rejects: a reviewer must first see the file.
final class ControlCaptainsController extends ChangeNotifier {
  ControlCaptainsController(this.auth,this.client):_session=auth.session{
    auth.addListener(_sessionChanged);
  }
  static const documentPageSize=3;
  static const _statuses={'pending','approved','rejected','suspended'};
  static const _availability={'offline','online','break','busy'};
  static const _documentStatuses={'pending','approved','rejected','expired'};
  static final _cursorShape=RegExp(r'^[0-9a-fA-F]{32}$');
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  bool _disposed=false,busy=false;
  int _generation=0;
  String? error;
  String? _status='approved',_stateFilter;
  ListFilter applied=ListFilter();
  bool filtered=false;
  List<Captain> _rows=const [];
  List<Document> _documents=const [];
  Captain? _selected;
  _Pages _list=_Pages(),_files=_Pages();

  bool get live=>!_disposed&&!auth.busy&&!auth.restoring&&_session!=null&&
      identical(_session,auth.session)&&_session!.role=='control';
  bool get canList=>live&&_session!.permissions.contains('cap-01.listCaptains');
  bool get canReadDocuments=>live&&_session!.permissions.contains('cap-01.listCaptainDocuments');
  List<Captain> get rows=>canList?_rows:const [];
  Captain? get selected=>canList?_selected:null;
  bool get hasMoreDocuments=>canReadDocuments&&_files.next!=null;
  List<Document> get documents=>canReadDocuments?_documents:const [];
  int get _pageSize=>_status=='pending'?3:4;

  Future<void> load(String status)async{
    if(!const{'approved','pending','suspended'}.contains(status))throw ArgumentError('Unsupported captain list');
    applied=ListFilter();filtered=false;await _start(status,null);
  }
  /// The choices of the original filter screen. A duty state and an account state share one field there.
  Future<void> filter(ListFilter next)async{
    applied=next;filtered=true;
    final duty=_availability.contains(next.status);
    await _start(duty?null:next.status,duty?next.status:null);
  }
  Future<void> _start(String? status,String? availability)async{
    ++_generation;busy=false;error=null;_status=status;_stateFilter=availability;
    _rows=const [];_selected=null;_documents=const [];_list=_Pages();_files=_Pages();
    if(!canList){if(!_disposed)notifyListeners();return;}
    await _readList(null,_Move.reset);
  }
  bool get hasNext=>!busy&&canList&&_list.next!=null;
  /// Reads the shown page again, or the one before it when a decision emptied this one.
  Future<void> refresh()async{
    if(busy)return;
    await _readList(_list.cursor,_Move.stay);
    if(!busy&&error==null&&_rows.isEmpty)await previous();
  }
  /// Reads the captain in front again, keeping the documents that are open.
  Future<void> again()async{
    final shown=selected;
    if(shown==null||busy||!_session!.permissions.contains('cap-01.getCaptainById'))return;
    await _run(()=>canList&&_selected?.id==shown.id,(client)async{
      final captain=(await client.getCaptainById(id:shown.id)).captain;
      if(captain.id!=shown.id||captain.version<1)throw const FormatException('Invalid captain');
      return ()=>_selected=captain;
    });
  }
  bool get atTopOfDocuments=>canReadDocuments&&_files.back.isEmpty;
  Future<void> next()async{if(!busy&&_list.next!=null)await _readList(_list.next,_Move.forward);}
  Future<void> previous()async{if(!busy&&_list.back.isNotEmpty)await _readList(_list.back.last,_Move.backward);}
  bool select(Captain row){
    if(!canList||busy||!_rows.any((r)=>identical(r,row)))return false;
    _selected=row;_documents=const [];_files=_Pages();error=null;notifyListeners();return true;
  }
  /// The server's answer to an account action replaces what was on screen.
  void replaceSelected(Captain value){
    if(_disposed||_selected?.id!=value.id)return;
    _selected=value;_rows=List.unmodifiable(_rows.where((r)=>r.id!=value.id||_status==null||value.status==_status).map((r)=>r.id==value.id?value:r));
    notifyListeners();
  }
  Future<void> loadDocuments()async{
    _documents=const [];_files=_Pages();
    if(!busy)await _readDocuments(null,_Move.reset);
  }
  /// Reads the shown captain's documents again and keeps the old rows until the new ones arrive.
  Future<void> refreshDocuments()async{if(!busy)await _readDocuments(null,_Move.reset);}
  Future<void> nextDocuments()async{if(!busy&&_files.next!=null)await _readDocuments(_files.next,_Move.forward);}
  Future<void> previousDocuments()async{if(!busy&&_files.back.isNotEmpty)await _readDocuments(_files.back.last,_Move.backward);}

  Future<void> _readList(String? cursor,_Move move)async{
    if(!canList)return;
    await _run(()=>canList,(client)async{
      var at=cursor;
      CaptainPage page;
      var steps=0;
      // The server rechecks every row, so a page can be empty but not last.
      do{
        page=await client.listCaptains(cursor:at,limit:_pageSize,status:_status,availability:_stateFilter,
          cityId:applied.city?.id,categoryId:applied.category?.id,documentStatus:applied.documents);
        _checkPage(page.items.map((c)=>c.id),page.items.length,_pageSize,page.nextCursor,at);
        for(final c in page.items){
          if(c.version<1||_status!=null&&c.status!=_status||_stateFilter!=null&&c.availability!=_stateFilter||!_availability.contains(c.availability)||
              !_statuses.contains(c.status)||c.vehicle!=null&&c.vehicle!.captainId!=c.id||
              c.rating!=null&&(c.rating!<1||c.rating!>5))throw const FormatException('Invalid captain');
        }
        if(page.items.isNotEmpty||page.nextCursor==null)break;
        at=page.nextCursor;
      }while(++steps<5);
      return (){_rows=List.unmodifiable(page.items);_list.moved(move,at,page.nextCursor);};
    });
  }
  Future<void> _readDocuments(String? cursor,_Move move)async{
    final captain=selected;
    if(captain==null||!canReadDocuments)return;
    await _run(()=>canReadDocuments&&identical(captain,_selected),(client)async{
      final page=await client.listCaptainDocuments(id:captain.id,cursor:cursor,limit:documentPageSize);
      _checkPage(page.items.map((d)=>d.id),page.items.length,documentPageSize,page.nextCursor,cursor);
      if(page.items.any((d)=>d.kind.trim().isEmpty||!_documentStatuses.contains(d.status)))
        throw const FormatException('Invalid captain document');
      return (){_documents=List.unmodifiable(page.items);_files.moved(move,cursor,page.nextCursor);};
    });
  }
  static void _checkPage(Iterable<String> ids,int count,int size,String? next,String? cursor){
    if(count>size||ids.toSet().length!=count||next!=null&&(!_cursorShape.hasMatch(next)||next==cursor))
      throw const FormatException('Invalid captain page');
  }
  Future<void> _run(bool Function() allowed,Future<VoidCallback> Function(NuqlaClient) read)async{
    final generation=++_generation,session=_session!;
    bool current()=>live&&generation==_generation&&allowed();
    busy=true;error=null;notifyListeners();
    try{
      final apply=await read(client(session));
      if(current())apply();
    }catch(e){
      if(current()){
        error=errorMessage(e);
        // Withdrawn access must not leave earlier personal data on screen.
        if(e is ApiException&&[401,403,404].contains(e.statusCode)){_rows=const [];_documents=const [];}
      }
    }finally{
      if(!_disposed&&generation==_generation){busy=false;notifyListeners();}
    }
  }
  void _sessionChanged(){
    final next=auth.busy||auth.restoring?null:auth.session;
    if(_disposed||identical(next,_session))return;
    _session=next;++_generation;busy=false;error=null;applied=ListFilter();filtered=false;
    _rows=const [];_documents=const [];_selected=null;_list=_Pages();_files=_Pages();
    notifyListeners();
  }
  @override
  void dispose(){_disposed=true;++_generation;auth.removeListener(_sessionChanged);super.dispose();}
}

enum _Move{reset,forward,backward,stay}
final class _Pages{
  String? cursor,next;
  final back=<String?>[];
  void moved(_Move move,String? at,String? following){
    if(move==_Move.reset)back.clear();
    if(move==_Move.forward)back.add(cursor);
    if(move==_Move.backward)back.removeLast();
    cursor=at;next=following;
  }
}
