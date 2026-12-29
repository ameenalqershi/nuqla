import 'package:flutter/foundation.dart';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../documents/document_upload.dart';
import '../documents/private_files.dart';
import '../shared/error_message.dart';
import 'application/support_ticket_commands.dart';
import 'application/support_ticket_reader.dart';

const supportCategories={'trip':'مشكلة في رحلة','payment':'مشكلة في الدفع','account':'مشكلة في الحساب','safety':'بلاغ طوارئ','other':'أخرى'};
String supportStatus(Ticket t)=>switch(t.status){'open'=>t.priority=='urgent'?'عاجلة':'بانتظار الرد','inProgress'=>'قيد المعالجة','closed'=>'مغلقة',_=>'غير متاحة'};

/// One draft, one open ticket and the visible window of the ticket list.
/// Reads and writes stay in the reader and commands; a draft survives a failure.
final class SupportDesk extends ChangeNotifier {
  SupportDesk({required this.auth,required NuqlaClient api,required Stream<Session?> sessionChanges,required Uri baseUri,
    required http.Client transport,required this.client,required this.files,required this.scanInterval,
    Future<String?> Function(Session owner)? accessToken}):_session=auth.session,
      reader=SupportTicketReader(api,sessionChanges:sessionChanges,initialSession:auth.session),
      commands=SupportTicketCommands(baseUri:baseUri,transport:transport,sessionChanges:sessionChanges,initialSession:auth.session,
        accessToken:accessToken){
    auth.addListener(_sessionChanged);reader.addListener(notifyListeners);commands.addListener(notifyListeners);
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  final PrivateFileTransfer files;
  final Duration scanInterval;
  final SupportTicketReader reader;
  final SupportTicketCommands commands;
  Session? _session;
  bool _disposed=false,_working=false,closedList=false;
  int offset=0,_generation=0;
  String? error,category,tripId,tripLabel,editStatus,staffId,staffName;
  int? closedThisWeek;
  PickedImage? image;
  DocumentUpload? _upload;

  bool get busy=>_working||reader.busy||commands.busy;
  Ticket? get ticket=>reader.selected;
  bool get _live=>!_disposed&&!auth.busy&&_session!=null&&identical(_session,auth.session);
  bool get isControl=>_session?.role=='control';
  bool may(String operation)=>_live&&(!isControl||_session!.permissions.contains('eng-02.$operation'));
  bool get _mayListStaff=>_live&&_session!.permissions.contains('id-02.listStaff');
  String? get actorId=>_live?_session!.actorId:null;

  List<Ticket> window(int size)=>reader.items.skip(offset).take(size).toList();
  /// Staff may look at the tickets of one customer; the filter lasts until the centre is opened again.
  RiderAdminSummary? requester;
  Future<void> load({bool closed=false,RiderAdminSummary? of})async{
    offset=0;closedList=closed;requester=of;
    await reader.load(status:closed?'closed':null,requesterId:of?.profile.id);
    error=reader.error;
    await countClosed();
  }
  Future<void> countClosed()async{
    if(isControl&&may('getSupportSummary'))await _run((api,current)async{
      final summary=await api.getSupportSummary();
      if(current())closedThisWeek=summary.closedThisWeek;
    });
  }
  bool hasBelow(int size)=>offset+size<reader.items.length||reader.hasMore;
  Future<void> move(int size,bool forward)async{
    if(busy)return;
    if(!forward){offset=(offset-size).clamp(0,reader.items.length);notifyListeners();return;}
    if(offset+size>=reader.items.length&&reader.hasMore)await reader.load(more:true);
    if(offset+size<reader.items.length){offset+=size;notifyListeners();}
  }
  Future<bool> open(String id)async{
    await reader.open(id);error=reader.error;
    final t=ticket;
    if(t==null)return false;
    _adopt(t);
    return true;
  }
  void _adopt(Ticket t){
    editStatus=t.status=='open'?'inProgress':t.status;
    staffId=t.assignedStaffId;staffName=t.assignedStaffName;
    if(staffId==null&&isControl){staffId=actorId;staffName='أنا';}
    notifyListeners();
  }
  /// The other side may have written to the open ticket meanwhile.
  Future<void> again()async{
    if(!busy&&await reader.again()&&ticket!=null)_adopt(ticket!);
  }
  bool get atTop=>offset==0&&!busy&&reader.atTop;
  /// The newest tickets of the list in view.
  Future<void> fresh()=>load(closed:closedList,of:requester);

  void begin(String? value,{Trip? trip}){
    if(commands.hasUnresolvedWrite&&!commands.busy)commands.reset();
    category=value;tripId=trip?.id;tripLabel=trip?.destination.label;image=null;_upload=null;error=null;notifyListeners();
  }
  void chooseCategory(String value){category=value;notifyListeners();}
  void chooseTrip(Trip trip){tripId=trip.id;tripLabel=trip.destination.label;notifyListeners();}
  void setImage(PickedImage value){image=value;_upload=DocumentUpload(value,'ticket');notifyListeners();}
  void chooseStatus(String value){editStatus=value;notifyListeners();}
  void chooseStaff(String id,String name){staffId=id;staffName=name;notifyListeners();}

  Future<List<Trip>> recentTrips()async{
    var rows=const <Trip>[];
    await _run((api,current)async{final page=await api.listTrips(limit:10);if(current())rows=page.items;});
    return rows;
  }
  /// People who can take the open ticket. Without staff access, only oneself.
  Future<List<(String,String)>> colleagues()async{
    final rows=[(actorId!,'أنا')];
    if(_mayListStaff)await _run((api,current)async{
      final page=await api.listStaff(limit:100);
      if(current())rows.addAll([for(final s in page.items)if(s.active&&s.id!=actorId&&s.permissions.contains('eng-02.addTicketMessage'))(s.id,s.name)]);
    });
    return rows;
  }
  Future<SupportContact?> contact()async{
    SupportContact? found;
    await _run((api,current)async{final c=await api.getSupportContact();if(current())found=c;});
    return found;
  }
  Future<Uint8List?> file(String id)async{
    Uint8List? bytes;
    await _run((api,current)async{final b=await files.download(await api.getAttachmentAccess(id:id));if(current())bytes=b;});
    return bytes;
  }

  /// An unconfirmed earlier write that is not this one is left as it is: never sent again in its place.
  /// Whether it arrived shows when its ticket is opened, read from the server.
  void _dropOtherWrite(String kind,[String target='']){
    if(commands.hasUnresolvedWrite&&!commands.busy&&!commands.pendingIs(kind,target))commands.reset();
  }
  Future<Ticket?> submit(String message)async{
    if(busy)return null;
    _dropOtherWrite('create');
    if(!commands.hasUnresolvedWrite){
      final ids=await _attachments();
      if(ids==null)return null;
      await commands.create(TicketInput(subject:supportCategories[category]!,category:category!,message:message,tripId:tripId,attachmentIds:ids.isEmpty?null:ids));
    }else{await commands.retry();}
    error=commands.error;
    final created=commands.created;
    if(created!=null)begin(null);
    return created;
  }
  Future<bool> reply(String id,String body)async{
    if(busy)return false;
    _dropOtherWrite('reply',id);
    if(!commands.hasUnresolvedWrite){
      final ids=await _attachments();
      if(ids==null)return false;
      await commands.reply(id,MessageInput(body:body,attachmentIds:ids.isEmpty?null:ids));
    }else{await commands.retry();}
    error=commands.error;
    if(commands.sent==null)return false;
    begin(null);
    return open(id);
  }
  /// True when saving now would leave the ticket exactly as it is.
  bool unchanged(String message){
    final t=ticket;
    if(t==null||message.isNotEmpty)return false;
    final staff=switch(editStatus){'open'=>null,'closed'=>t.assignedStaffId,_=>staffId};
    return editStatus==t.status&&staff==t.assignedStaffId;
  }
  Future<bool> save(String message)async{
    final t=ticket;
    if(busy||t==null)return false;
    // A closed ticket keeps whoever had it, even nobody: closing hands it to no one.
    final staff=switch(editStatus){'open'=>null,'closed'=>t.assignedStaffId,_=>staffId};
    await commands.update(t,TicketUpdate(status:editStatus!,assignedStaffId:staff,message:message.isEmpty?null:message));
    error=commands.error;
    final done=commands.changed!=null;
    // Never resend a versioned change: read what the server holds now.
    if(!done&&commands.hasUnresolvedWrite)commands.reset();
    final refreshed=await this.open(t.id);
    if(!done)error??='تعذر حفظ التذكرة';
    return done&&refreshed;
  }
  Future<List<String>?> _attachments()async{
    final upload=_upload;
    if(upload==null)return const [];
    String? id;
    await _run((api,current)async{
      try{id=await upload.send(api,files,scanInterval,current);}
      on RefusedFile{if(current()){image=null;_upload=null;}rethrow;}
    });
    return id==null?null:[id!];
  }

  Future<void> _run(Future<void> Function(NuqlaClient,bool Function()) work)async{
    if(!_live||_working)return;
    final generation=++_generation,session=_session!;
    bool current()=>_live&&generation==_generation;
    _working=true;error=null;notifyListeners();
    try{await work(client(session),current);}
    catch(e){if(current())error=e is FormatException&&RegExp('[؀-ۿ]').hasMatch(e.message)?e.message:errorMessage(e);}
    finally{if(!_disposed&&generation==_generation){_working=false;notifyListeners();}}
  }
  void _sessionChanged(){
    final next=auth.busy||auth.restoring?null:auth.session;
    if(_disposed||identical(next,_session))return;
    _session=next;++_generation;_working=false;closedList=false;offset=0;closedThisWeek=null;
    error=null;category=null;tripId=null;tripLabel=null;image=null;_upload=null;editStatus=null;staffId=null;staffName=null;
    notifyListeners();
  }
  @override
  void dispose(){
    _disposed=true;++_generation;auth.removeListener(_sessionChanged);
    reader.removeListener(notifyListeners);commands.removeListener(notifyListeners);
    reader.dispose();commands.dispose();super.dispose();
  }
}
