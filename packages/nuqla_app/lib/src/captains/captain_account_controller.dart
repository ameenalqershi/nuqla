import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

const suspensionPeriods={'day':('24 ساعة',Duration(days:1)),'week':('7 أيام',Duration(days:7)),'month':('30 يومًا',Duration(days:30))};

/// A reviewed suspension or restoration of one captain. Nothing is sent before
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
  Captain? _captain;
  String? error,reason,period,notes;
  (String,int,AccountAction)? _pending;

  bool get canChange=>!_disposed&&!auth.busy&&!auth.restoring&&_session!=null&&identical(_session,auth.session)&&
      _session!.role=='control'&&const ['id-02.changeCaptainAccount','cap-01.getCaptainById'].every(_session!.permissions.contains);
  Captain? get captain=>canChange?_captain:null;
  bool get restoring=>_captain?.status=='suspended';
  bool get ready=>captain!=null&&(restoring||reason!=null&&period!=null);

  void begin(Captain value){++_generation;busy=false;_captain=value;error=null;reason=null;period=null;notes=null;_pending=null;notifyListeners();}
  void chooseReason(String value){if(busy||!reasons.containsKey(value))return;reason=value;_pending=null;notifyListeners();}
  void choosePeriod(String value){if(busy)return;period=value;_pending=null;notifyListeners();}
  void review(String text){if(busy)return;final next=text.isEmpty?null:text;if(next!=notes)_pending=null;notes=next;notifyListeners();}

  Future<Captain?> submit()async{
    final target=captain;
    if(target==null||!ready||busy)return null;
    final generation=++_generation,api=client(_session!);
    bool current()=>canChange&&generation==_generation;
    busy=true;error=null;notifyListeners();
    try{
      if(_pending==null){
        // The list row ages with every duty change, so act on the captain as of now.
        final now=(await api.getCaptainById(id:target.id)).captain;
        if(!current())return null;
        if((now.status=='suspended')!=restoring){error='تغيرت حالة الحساب. ارجع إلى القائمة وحدّثها.';return null;}
        final length=suspensionPeriods[period]?.$2;
        _pending=(newRequestKey(),now.version,AccountAction(action:restoring?'reactivate':'suspend',
          reasonCode:restoring?'review_completed':reason!,notes:notes,until:restoring||length==null?null:DateTime.now().toUtc().add(length)));
      }
      final (key,version,body)=_pending!;
      final result=await api.changeCaptainAccount(id:target.id,idempotencyKey:key,ifMatch:'"$version"',body:body);
      if(!current())return null;
      if(result.id!=target.id||(result.status=='suspended')==restoring)throw const FormatException('Invalid account result');
      _captain=null;_pending=null;
      return result;
    }catch(e){
      if(current()){
        error=errorMessage(e);
        // Only an answered request may be rebuilt; a lost one keeps its key.
        if(e is ApiException&&e.statusCode<500)_pending=null;
      }
      return null;
    }finally{if(!_disposed&&generation==_generation){busy=false;notifyListeners();}}
  }
  void _sessionChanged(){
    final next=auth.busy||auth.restoring?null:auth.session;
    if(_disposed||identical(next,_session))return;
    _session=next;++_generation;busy=false;_captain=null;error=null;reason=null;period=null;notes=null;_pending=null;notifyListeners();
  }
  @override
  void dispose(){_disposed=true;++_generation;auth.removeListener(_sessionChanged);super.dispose();}
}
