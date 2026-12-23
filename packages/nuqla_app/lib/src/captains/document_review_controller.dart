import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';
import '../documents/private_files.dart';

enum ApprovalResult{failed,documentsOnly,captain,already,inactive,documentsOfInactive}

/// Decisions about one captain's documents. A document can be decided only
/// after its own file was opened here; the server enforces the same rule.
final class DocumentReviewController extends ChangeNotifier {
  DocumentReviewController(this.auth,this.client,this.files,Map<String,String> reasons)
      :reasons=Map.unmodifiable(reasons),_session=auth.session{
    auth.addListener(_sessionChanged);
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  final PrivateFileTransfer files;
  final Map<String,String> reasons;
  Session? _session;
  bool _disposed=false,busy=false;
  int _generation=0;
  String? error,_captainId,_reason;
  Document? _target;
  String? _number;
  final _opened=<String>{};
  // One key per exact command, so a lost reply is retried and never repeated.
  final _keys=<String,String>{};

  bool _may(List<String> permissions)=>!_disposed&&!auth.busy&&!auth.restoring&&_session!=null&&
      identical(_session,auth.session)&&_session!.role=='control'&&permissions.every(_session!.permissions.contains);
  bool get canOpen=>_may(const ['eng-02.getAttachmentAccess']);
  bool get canDecide=>_may(const ['eng-02.getAttachmentAccess','cap-01.reviewDocument','cap-01.listCaptainDocuments']);
  bool get canApproveCaptain=>_may(const ['cap-01.reviewCaptain','cap-01.getCaptainById']);
  bool opened(Document d)=>_opened.contains(d.id);
  Document? get target=>canDecide?_target:null;
  String? get reasonCode=>_reason;
  /// Typed by the captain; compare it with the identity photo.
  String? get nationalNumber=>canDecide?_number:null;
  bool get canReject=>!busy&&target!=null&&_reason!=null;

  void begin(String captainId){
    if(_captainId==captainId)return;
    ++_generation;_reset();_captainId=captainId;notifyListeners();
  }
  void chooseReason(String code){
    if(busy||!reasons.containsKey(code))return;
    _reason=code;notifyListeners();
  }
  void _reset(){busy=false;error=null;_captainId=null;_target=null;_reason=null;_number=null;_opened.clear();_keys.clear();}

  Future<Uint8List?> open(Document d)async{
    final file=d.file;
    if(!canOpen||file==null)return null;
    return _run<Uint8List>((api,current)async{
      final captain=_captainId;
      if(_number==null&&captain!=null&&canDecide&&_may(const ['cap-01.getCaptainById'])){
        _number=(await api.getCaptainById(id:captain)).nationalNumber;
        if(!current())return null;
      }
      final bytes=await files.download(await api.getAttachmentAccess(id:file.id));
      if(!current())return null;
      _opened.add(d.id);
      if(d.status=='pending'&&d.version!=null){_target=d;_reason=null;}
      return bytes;
    });
  }

  Future<bool> reject(String instructions)async{
    final d=target,reason=_reason,text=instructions.trim();
    if(!canReject||d==null||reason==null)return false;
    return await _run<bool>((api,current)async{
      await _decide(api,d,DocumentDecision(decision:'reject',reasonCode:reason,
          reuploadInstructions:text.isEmpty?null:text),'rejected');
      if(!current())return null;
      _target=null;_reason=null;
      return true;
    })??false;
  }

  /// Approves every pending document, all of which must have been opened, and
  /// then the captain once no document is missing a decision.
  Future<ApprovalResult> approve()async{
    final captain=_captainId;
    if(busy||captain==null||!canDecide)return ApprovalResult.failed;
    return await _run<ApprovalResult>((api,current)async{
      final rows=await _documents(api,captain,current);
      if(rows==null)return null;
      if(rows.isEmpty)throw const FormatException('لا توجد وثائق لاعتمادها');
      if(rows.any((d)=>d.status!='pending'&&d.status!='approved'))
        throw const FormatException('توجد وثيقة مرفوضة أو منتهية، يلزم رفع بديل لها أولًا');
      final pending=rows.where((d)=>d.status=='pending').toList();
      if(pending.any((d)=>!_opened.contains(d.id)))throw const FormatException('افتح ملف كل وثيقة قبل الاعتماد');
      for(final d in pending){
        await _decide(api,d,const DocumentDecision(decision:'approve'),'approved');
        if(!current())return null;
      }
      _target=null;
      if(!canApproveCaptain)return ApprovalResult.documentsOnly;
      var observed=(await api.getCaptainById(id:captain)).captain;
      if(!current())return null;
      if(observed.id!=captain)throw const FormatException('Invalid captain');
      final vehicle=observed.vehicle;
      final waited=pending.isNotEmpty||vehicle?.status=='pending';
      if(vehicle!=null&&vehicle.status=='pending'){
        // Without an approved vehicle the captain could never go online.
        if(!_may(const ['cap-02.reviewVehicle']))throw const FormatException('اعتماد المركبة خارج صلاحياتك');
        final approved=await api.reviewVehicle(id:vehicle.id,body:const Decision(decision:'approve'),
            idempotencyKey:_keys['vehicle:${vehicle.id}:${vehicle.version}']??=newRequestKey(),ifMatch:'"${vehicle.version}"');
        if(!current())return null;
        if(approved.id!=vehicle.id||approved.status!='approved')throw const FormatException('Invalid vehicle decision');
        observed=(await api.getCaptainById(id:captain)).captain;
        if(!current())return null;
        if(observed.id!=captain)throw const FormatException('Invalid captain');
      }
      if(observed.status=='approved')return waited?ApprovalResult.captain:ApprovalResult.already;
      // The server approves only a pending account; a suspended one is restored from its own screen.
      if(observed.status!='pending')return waited?ApprovalResult.documentsOfInactive:ApprovalResult.inactive;
      final result=await api.reviewCaptain(id:captain,body:const Decision(decision:'approve'),
          idempotencyKey:_keys['captain:${observed.version}']??=newRequestKey(),ifMatch:'"${observed.version}"');
      if(!current())return null;
      if(result.id!=captain||result.status!='approved')throw const FormatException('Invalid captain decision');
      return ApprovalResult.captain;
    })??ApprovalResult.failed;
  }

  /// Every document of the captain, not only those on the screen.
  Future<List<Document>?> all()async{
    final captain=_captainId;
    if(captain==null||!canOpen||!_may(const ['cap-01.listCaptainDocuments']))return null;
    return _run((api,current)=>_documents(api,captain,current));
  }

  static Future<List<Document>?> _documents(NuqlaClient api,String captain,bool Function() current)async{
    final rows=<Document>[];
    String? cursor;
    do{
      final page=await api.listCaptainDocuments(id:captain,cursor:cursor,limit:100);
      if(!current())return null;
      rows.addAll(page.items);cursor=page.nextCursor;
    }while(cursor!=null&&rows.length<500);
    return rows;
  }

  Future<void> _decide(NuqlaClient api,Document d,DocumentDecision decision,String expected)async{
    final command='${d.id}:${d.version}:${decision.decision}:${decision.reasonCode}:${decision.reuploadInstructions}';
    final result=await api.reviewDocument(id:d.id,body:decision,
        idempotencyKey:_keys[command]??=newRequestKey(),ifMatch:'"${d.version}"');
    if(result.id!=d.id||result.status!=expected||result.version!=d.version!+1)
      throw const FormatException('Invalid document decision');
  }

  Future<T?> _run<T>(Future<T?> Function(NuqlaClient,bool Function()) work)async{
    if(busy||_session==null)return null;
    final generation=++_generation,session=_session!;
    bool current()=>_may(const [])&&generation==_generation;
    busy=true;error=null;notifyListeners();
    try{return await work(client(session),current);}
    catch(e){
      if(current())error=e is FormatException&&RegExp('[؀-ۿ]').hasMatch(e.message)?e.message:errorMessage(e);
      return null;
    }finally{if(!_disposed&&generation==_generation){busy=false;notifyListeners();}}
  }
  void _sessionChanged(){
    final next=auth.busy||auth.restoring?null:auth.session;
    if(_disposed||identical(next,_session))return;
    _session=next;++_generation;_reset();notifyListeners();
  }
  @override
  void dispose(){_disposed=true;++_generation;auth.removeListener(_sessionChanged);super.dispose();}
}
