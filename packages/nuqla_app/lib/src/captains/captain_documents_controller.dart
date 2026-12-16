import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';
import 'private_files.dart';

/// The captain's own required documents: what is stored now, and one draft
/// replacement. A retry continues the same upload and submission.
final class CaptainDocumentsController extends ChangeNotifier {
  CaptainDocumentsController(this.auth,this.client,this.files,this.kinds,this.vehicleKinds,
      {this.scanInterval=const Duration(seconds:2)}):_session=auth.session{
    auth.addListener(_sessionChanged);
  }
  static const _statuses={'pending','approved','rejected','expired'};
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  final PrivateFileTransfer files;
  final Map<String,String> kinds;
  final Set<String> vehicleKinds;
  final Duration scanInterval;
  Session? _session;
  bool _disposed=false,busy=false,loaded=false;
  int _generation=0;
  String? error,_kind,_submitKey,_completeKey,_uploadId;
  bool _stored=false;
  List<Document> _documents=const [];
  DateTime? _expiry;
  PickedImage? _image;

  bool get live=>!_disposed&&!auth.busy&&!auth.restoring&&_session!=null&&
      identical(_session,auth.session)&&_session!.role=='captain'&&
      _session!.expiresAt.isAfter(DateTime.now().toUtc());
  String? get kind=>live?_kind:null;
  DateTime? get expiry=>live?_expiry:null;
  bool get hasImage=>live&&_image!=null;
  bool get canEdit=>live&&!busy&&_kind!=null;
  bool get canSubmit=>canEdit&&_expiry!=null&&_image!=null;
  Document? documentFor(String kind)=>live?_documents.where((d)=>d.kind==kind).firstOrNull:null;
  Document? get current=>_kind==null?null:documentFor(_kind!);

  void choose(String kind){
    if(!live||busy||!kinds.containsKey(kind))return;
    if(_kind!=kind){_kind=kind;_clearDraft();}
    notifyListeners();
  }
  void setExpiry(DateTime date){
    if(!canEdit)return;
    // The document stays valid through the end of its printed day in Yemen.
    _expiry=DateTime.utc(date.year,date.month,date.day,20,59,59);_submitKey=null;notifyListeners();
  }
  void setImage(PickedImage image){
    if(!canEdit)return;
    _image=image;_resetUpload();error=null;notifyListeners();
  }
  void _resetUpload(){_uploadId=null;_stored=false;_completeKey=null;_submitKey=null;}
  void _clearDraft(){_expiry=null;_image=null;_resetUpload();error=null;}

  Future<void> load()=>_run((api,current)async{
    final rows=<Document>[];
    String? cursor;
    for(var page=0;page<5;page++){
      final result=await api.listDocuments(cursor:cursor,limit:100);
      if(!current())return;
      rows.addAll(result.items);
      cursor=result.nextCursor;
      if(cursor==null)break;
    }
    if(rows.map((d)=>d.id).toSet().length!=rows.length||rows.any((d)=>!_statuses.contains(d.status)))
      throw const FormatException('Invalid documents');
    _documents=List.unmodifiable(rows);loaded=true;
  });

  /// True only once the server stored the document for review.
  Future<bool> submit()async{
    if(!canSubmit)return false;
    final kind=_kind!,image=_image!,expiry=_expiry!;
    var done=false;
    await _run((api,current)async{
      if(_uploadId==null){
        final ticket=await api.createDocumentUpload(idempotencyKey:newRequestKey(),body:FileUploadRequest(
          fileName:image.contentType=='image/png'?'document.png':'document.jpg',contentType:image.contentType,
          sizeBytes:image.bytes.length,sha256:image.digest,
          purpose:vehicleKinds.contains(kind)?'vehicleDocument':'identity'));
        if(!current())return;
        await files.upload(ticket,image);
        if(!current())return;
        _uploadId=ticket.uploadId;
      }
      final id=_uploadId!;
      if(!_stored){
        var state=await api.completeDocumentUpload(id:id,idempotencyKey:_completeKey??=newRequestKey());
        for(var i=0;i<45&&state.status=='verifying'&&current();i++){
          await Future<void>.delayed(scanInterval);
          if(current())state=await api.getDocumentUploadState(id:id);
        }
        if(!current())return;
        if(state.uploadId!=id)throw const FormatException('Invalid upload state');
        if(state.status=='verifying')throw const FormatException('ما زال فحص الملف جاريًا، أعد المحاولة بعد قليل');
        if(state.status!='ready'){
          _image=null;_resetUpload();
          throw const FormatException('لم يُقبل الملف بعد فحصه، اختر صورة أخرى');
        }
        _stored=true;
      }
      final result=await api.submitDocument(idempotencyKey:_submitKey??=newRequestKey(),
        body:DocumentInput(kind:kind,uploadId:id,expiresAt:expiry));
      if(!current())return;
      if(result.kind!=kind||result.file?.id!=id)throw const FormatException('Invalid submitted document');
      _documents=List.unmodifiable([..._documents.where((d)=>d.kind!=kind),result]);
      _clearDraft();done=true;
    });
    return done;
  }

  Future<void> _run(Future<void> Function(NuqlaClient,bool Function()) work)async{
    if(!live||busy)return;
    final generation=++_generation,session=_session!;
    bool current()=>live&&generation==_generation;
    busy=true;error=null;notifyListeners();
    try{await work(client(session),current);}
    catch(e){
      if(current()){
        error=e is FormatException&&RegExp('[؀-ۿ]').hasMatch(e.message)?e.message:errorMessage(e);
        if(e is ApiException&&[400,404,409].contains(e.statusCode))_resetUpload();
      }
    }finally{if(!_disposed&&generation==_generation){busy=false;notifyListeners();}}
  }
  void _sessionChanged(){
    final next=auth.busy||auth.restoring?null:auth.session;
    if(_disposed||identical(next,_session))return;
    _session=next;++_generation;busy=false;loaded=false;_documents=const [];_kind=null;_clearDraft();notifyListeners();
  }
  @override
  void dispose(){_disposed=true;++_generation;auth.removeListener(_sessionChanged);super.dispose();}
}
