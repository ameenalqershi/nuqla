import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

const suspensionPeriods={'day':('24 ساعة',Duration(days:1)),'week':('7 أيام',Duration(days:7)),'month':('30 يومًا',Duration(days:30))};

/// The captain or customer whose account is being decided on.
final class AccountTarget {
  const AccountTarget(this.role,this.id,this.name,this.status);
  final String role,id,name,status;
}

/// A reviewed suspension or restoration of one account. Nothing is sent before
/// the confirmation screen, and a lost reply is retried as the same command.
final class CaptainAccountController extends ChangeNotifier {
  CaptainAccountController(this.auth,this.client,Map<String,String> reasons):reasons=Map.unmodifiable(reasons),_session=auth.session{
    auth.addListener(_sessionChanged);
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  final Map<String,String> reasons;
  Session? _session;
  bool _disposed=false,busy=false;
  int _generation=0;
  AccountTarget? _target;
  String? error,reason,period,notes;
  (String,int,AccountAction)? _pending;

  bool mayChange(String role)=>!_disposed&&!auth.busy&&!auth.restoring&&_session!=null&&identical(_session,auth.session)&&
      _session!.role=='control'&&(role=='rider'?const ['id-02.changeRiderAccount','cus-01.getRider']:
          const ['id-02.changeCaptainAccount','cap-01.getCaptainById']).every(_session!.permissions.contains);
  AccountTarget? get target=>_target!=null&&mayChange(_target!.role)?_target:null;
  bool get restoring=>_target?.status=='suspended';
  bool get ready=>target!=null&&(restoring||reason!=null&&period!=null);

  void begin(Captain value)=>_begin(AccountTarget('captain',value.id,value.fullName.trim().isEmpty?'كابتن دون اسم مسجل':value.fullName,value.status));
  void beginRider(RiderAdminSummary value)=>_begin(AccountTarget('rider',value.profile.id,
      '${value.profile.fullName.trim().isEmpty?'عميل دون اسم':value.profile.fullName} • ${value.referenceNumber}',value.profile.status));
  void _begin(AccountTarget value){++_generation;busy=false;_target=value;error=null;reason=null;period=null;notes=null;_pending=null;notifyListeners();}
  void chooseReason(String value){if(busy||!reasons.containsKey(value))return;reason=value;_pending=null;notifyListeners();}
  void choosePeriod(String value){if(busy)return;period=value;_pending=null;notifyListeners();}
  void review(String text){if(busy)return;final next=text.isEmpty?null:text;if(next!=notes)_pending=null;notes=next;notifyListeners();}

  /// True once the server confirmed the new state; [captain] then holds its answer for a captain.
  Captain? captain;
  Future<bool> submit()async{
    final target=this.target;
    if(target==null||!ready||busy)return false;
    final generation=++_generation,api=client(_session!),rider=target.role=='rider',wasSuspended=restoring;
    bool current()=>mayChange(target.role)&&generation==_generation;
    busy=true;error=null;captain=null;notifyListeners();
    try{
      if(_pending==null){
        // A list row ages with every duty or profile change, so act on the account as of now.
        final (status,version)=rider?await api.getRider(id:target.id).then((r)=>(r.profile.status,r.profile.version)):
            await api.getCaptainById(id:target.id).then((r)=>(r.captain.status,r.captain.version));
        if(!current())return false;
        if((status=='suspended')!=wasSuspended){error='تغيرت حالة الحساب. ارجع إلى القائمة وحدّثها.';return false;}
        final length=suspensionPeriods[period]?.$2;
        _pending=(newRequestKey(),version,AccountAction(action:wasSuspended?'reactivate':'suspend',
          reasonCode:wasSuspended?'review_completed':reason!,notes:notes,until:wasSuspended||length==null?null:appClock.now().toUtc().add(length)));
      }
      final (key,version,body)=_pending!;
      Captain? changed;
      final String id,status;
      if(rider){
        final profile=await api.changeRiderAccount(id:target.id,idempotencyKey:key,ifMatch:'"$version"',body:body);
        id=profile.id;status=profile.status;
      }else{
        changed=await api.changeCaptainAccount(id:target.id,idempotencyKey:key,ifMatch:'"$version"',body:body);
        id=changed.id;status=changed.status;
      }
      if(!current())return false;
      if(id!=target.id||(status=='suspended')==wasSuspended)throw const FormatException('Invalid account result');
      _target=null;_pending=null;captain=changed;
      return true;
    }catch(e){
      if(current()){
        error=errorMessage(e);
        // Only an answered request may be rebuilt; a lost one keeps its key.
        if(e is ApiException&&e.statusCode<500)_pending=null;
      }
      return false;
    }finally{if(!_disposed&&generation==_generation){busy=false;notifyListeners();}}
  }
  void _sessionChanged(){
    final next=auth.busy||auth.restoring?null:auth.session;
    if(_disposed||identical(next,_session))return;
    _session=next;++_generation;busy=false;_target=null;captain=null;error=null;reason=null;period=null;notes=null;_pending=null;notifyListeners();
  }
  @override
  void dispose(){_disposed=true;++_generation;auth.removeListener(_sessionChanged);super.dispose();}
}
