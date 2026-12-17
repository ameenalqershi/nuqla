import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';
import '../documents/document_upload.dart';
import '../documents/private_files.dart';

enum JoiningStep{profile,identity,vehicle,done}

/// One identity image with the expiry date printed on it.
final class JoiningFile {
  JoiningFile(PickedImage image,DateTime day):upload=DocumentUpload(image,'identity'),
      expiresAt=DateTime.utc(day.year,day.month,day.day,20,59,59);
  final DocumentUpload upload;
  final DateTime expiresAt;
}

/// The signed-in captain's own registration: what the server still needs, and the
/// draft being filled in. Nothing is considered saved before the server says so.
final class CaptainJoiningController extends ChangeNotifier {
  CaptainJoiningController(this.auth,this.client,this.files,{this.scanInterval=const Duration(seconds:2)}):_session=auth.session{
    auth.addListener(_sessionChanged);
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  final PrivateFileTransfer files;
  final Duration scanInterval;
  Session? _session;
  bool _disposed=false,busy=false;
  int _generation=0;
  String? error,_registerKey,_registerBody,_identityKey,_identityBody;
  Captain? _captain;
  List<City> _cities=const [];
  List<VehicleCategory> _categories=const [];
  bool _hasDocuments=false;
  City? _city;
  JoiningFile? _identity,_license;

  bool get live=>!_disposed&&!auth.busy&&!auth.restoring&&_session!=null&&
      identical(_session,auth.session)&&_session!.role=='captain'&&
      _session!.expiresAt.isAfter(DateTime.now().toUtc());
  bool get ready=>live&&!busy&&_captain!=null;
  Captain? get captain=>live?_captain:null;
  List<City> get cities=>live?_cities:const [];
  List<VehicleCategory> get categories=>live?_categories:const [];
  City? get city=>live?_city:null;
  JoiningFile? get identity=>live?_identity:null;
  JoiningFile? get license=>live?_license:null;
  JoiningStep? get step{
    final c=captain;
    if(c==null)return null;
    if(c.status!='pending')return JoiningStep.done;
    if(c.fullName.isEmpty)return JoiningStep.profile;
    if(!_hasDocuments)return JoiningStep.identity;
    return c.vehicle==null?JoiningStep.vehicle:JoiningStep.done;
  }

  void chooseCity(City value){if(ready&&_cities.contains(value)){_city=value;notifyListeners();}}
  void attach(PickedImage image,DateTime expiry,{required bool license}){
    if(!ready)return;
    final file=JoiningFile(image,expiry);
    if(license){_license=file;}else{_identity=file;}
    error=null;notifyListeners();
  }

  Future<bool> load()=>_run((api,current)async{
    final captain=await api.getCaptain();
    if(!current())return;
    final documents=await api.listDocuments(limit:1);
    if(!current())return;
    final cities=<City>[];String? cursor;
    do{
      final page=await api.listCities(cursor:cursor,limit:100);
      if(!current())return;
      cities.addAll(page.items);cursor=page.nextCursor;
    }while(cursor!=null&&cities.length<500);
    final categories=(await api.listCategories(limit:100)).items;
    if(!current())return;
    _accept(captain);
    _hasDocuments=documents.items.isNotEmpty;
    _cities=List.unmodifiable(cities.where((c)=>c.enabled));
    _categories=List.unmodifiable(categories.where((c)=>c.enabled));
    _city=_cities.where((c)=>c.id==_city?.id).firstOrNull??(_cities.length==1?_cities.single:null);
  });

  Future<bool> register(String name)async{
    final city=_city;
    if(!ready||city==null)return false;
    final body=CaptainRegistration(fullName:name.trim(),cityId:city.id);
    final text='${body.fullName}|${body.cityId}';
    if(_registerBody!=text){_registerBody=text;_registerKey=newRequestKey();}
    return _run((api,current)async{
      final result=await api.registerCaptain(body:body,idempotencyKey:_registerKey!);
      if(current())_accept(result);
    });
  }

  Future<bool> submitIdentity(String number)async{
    final identity=_identity,license=_license;
    if(!ready||identity==null||license==null)return false;
    return _run((api,current)async{
      final ids=<String>[];
      for(final file in [identity,license]){
        try{
          final id=await file.upload.send(api,files,scanInterval,current);
          if(id==null)return;
          ids.add(id);
        }on RefusedFile{
          if(current()){if(identical(file,license)){_license=null;}else{_identity=null;}}
          rethrow;
        }
      }
      final body=CaptainIdentitySubmission(nationalNumber:number,identityUploadId:ids[0],drivingLicenseUploadId:ids[1],
        identityExpiresAt:identity.expiresAt,drivingLicenseExpiresAt:license.expiresAt);
      final text=[number,...ids,identity.expiresAt,license.expiresAt].join('|');
      if(_identityBody!=text){_identityBody=text;_identityKey=newRequestKey();}
      final result=await api.submitCaptainIdentity(body:body,idempotencyKey:_identityKey!);
      if(!current())return;
      _accept(result);
      _hasDocuments=true;_identity=null;_license=null;_identityBody=null;
    });
  }

  Future<bool> saveVehicle(VehicleInput input)async{
    if(!ready)return false;
    return _run((api,current)async{
      Vehicle saved;
      try{
        saved=await api.updateVehicle(body:input,ifMatch:'"${_captain!.vehicle?.version??1}"');
      }catch(_){
        // The reply may be lost after the server saved it: read before failing.
        if(!current())return;
        final actual=await api.getCaptain();
        if(!current())return;
        _accept(actual);
        final v=actual.vehicle;
        if(v==null||v.make!=input.make||v.model!=input.model||v.plate!=input.plate||v.color!=input.color||
           v.categoryId!=input.categoryId||v.seats!=input.seats||v.manufactureYear!=input.manufactureYear)rethrow;
        saved=v;
      }
      if(!current())return;
      if(saved.captainId!=_session!.actorId)throw const FormatException('Invalid vehicle');
      final fresh=await api.getCaptain();
      if(current())_accept(fresh);
    });
  }

  void _accept(Captain value){
    if(value.id!=_session!.actorId||value.version<1)throw const FormatException('Invalid captain');
    _captain=value;
  }

  Future<bool> _run(Future<void> Function(NuqlaClient,bool Function()) work)async{
    if(!live||busy)return false;
    final generation=++_generation,session=_session!;
    bool current()=>live&&generation==_generation;
    busy=true;error=null;notifyListeners();
    try{await work(client(session),current);return current();}
    catch(e){
      if(current())error=e is FormatException&&RegExp('[؀-ۿ]').hasMatch(e.message)?e.message:errorMessage(e);
      return false;
    }finally{if(!_disposed&&generation==_generation){busy=false;notifyListeners();}}
  }
  void _sessionChanged(){
    final next=auth.busy||auth.restoring?null:auth.session;
    if(_disposed||identical(next,_session))return;
    _session=next;++_generation;busy=false;error=null;_captain=null;_cities=const [];_categories=const [];
    _hasDocuments=false;_city=null;_identity=null;_license=null;_registerBody=null;_identityBody=null;
    notifyListeners();
  }
  @override
  void dispose(){_disposed=true;++_generation;auth.removeListener(_sessionChanged);super.dispose();}
}
