import '../administration/setting_text.dart' show settingNames;
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../finance/settlement_text.dart';
import '../payments/payment_control_text.dart';
import '../shared/error_message.dart';
import '../shared/money_text.dart';
export '../shared/yemen_time.dart' show auditTime;

/// Read-only pages of the server's immutable audit log, newest first.
final class AuditLogController extends ChangeNotifier {
  AuditLogController(this.auth,this.client):_session=auth.session{auth.addListener(_sessionChanged);}
  static const pageSize=4;
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  bool _disposed=false,busy=false;
  int _generation=0;
  String? error,_cursor,_next;
  final _back=<String?>[];
  List<AuditEvent> _rows=const [];
  AuditEvent? _selected;
  AuditDetail? _detail;

  bool _may(String permission)=>!_disposed&&!auth.busy&&!auth.restoring&&_session!=null&&identical(_session,auth.session)&&
      _session!.role=='control'&&_session!.permissions.contains(permission);
  bool get canList=>_may('adm-02.listAudit');
  bool get canOpen=>_may('adm-02.getAuditDetail');
  List<AuditEvent> get rows=>canList?_rows:const [];
  AuditDetail? get detail=>canOpen?_detail:null;

  Future<void> load()async{_back.clear();await _page(null);}
  bool get hasNext=>!busy&&_next!=null;
  Future<void> next()async{
    if(busy||_next==null)return;
    final from=_cursor;
    if(await _page(_next))_back.add(from);
  }
  Future<void> previous()async{
    if(busy||_back.isEmpty)return;
    if(await _page(_back.last))_back.removeLast();
  }
  Future<bool> _page(String? cursor)=>_run(canList,(api,current)async{
    final page=await api.listAudit(cursor:cursor,limit:pageSize);
    if(!current())return;
    _rows=List.unmodifiable(page.items);_cursor=cursor;_next=page.nextCursor;
  });
  void select(AuditEvent event){_selected=event;_detail=null;notifyListeners();}
  Future<bool> open()=>_run(canOpen&&_selected!=null,(api,current)async{
    final id=_selected!.id,result=await api.getAuditDetail(id:id);
    if(!current())return;
    if(result.event.id!=id)throw const FormatException('Invalid audit entry');
    _detail=result;
  });
  Future<bool> _run(bool allowed,Future<void> Function(NuqlaClient,bool Function()) work)async{
    if(!allowed||busy)return false;
    final generation=++_generation,session=_session!;
    bool current()=>!_disposed&&generation==_generation&&identical(session,auth.session);
    busy=true;error=null;notifyListeners();
    try{await work(client(session),current);return current();}
    // The server shows the audit only to staff over every city, whatever else the role allows.
    catch(e){if(current())error=e is ApiException&&e.statusCode==403?'سجل التدقيق متاح لمن يدير كل المدن فقط':errorMessage(e);return false;}
    finally{if(!_disposed&&generation==_generation){busy=false;notifyListeners();}}
  }
  void _sessionChanged(){
    final next=auth.busy||auth.restoring?null:auth.session;
    if(_disposed||identical(next,_session))return;
    _session=next;++_generation;busy=false;error=null;_rows=const [];_back.clear();_cursor=null;_next=null;_selected=null;_detail=null;
    notifyListeners();
  }
  @override
  void dispose(){_disposed=true;++_generation;auth.removeListener(_sessionChanged);super.dispose();}
}

String auditAction(String action)=>switch(action){
  'staff.create'=>'إضافة موظف','staff.update'=>'تعديل حساب موظف','staff.resetAccess'=>'إصدار رمز دخول لموظف',
  'role.update'=>'تغيير الصلاحيات','captain.approve'=>'اعتماد كابتن',
  'rider.suspend'=>'تعليق حساب عميل','rider.reactivate'=>'إعادة تفعيل عميل',
  'captain.suspend'=>'تعليق حساب كابتن','captain.reactivate'=>'إعادة تفعيل كابتن',
  'document.approve'=>'اعتماد وثيقة','document.reject'=>'رفض وثيقة','document.revoke'=>'إلغاء اعتماد وثيقة',
  'vehicle.approve'=>'اعتماد مركبة','vehicle.reject'=>'رفض مركبة',
  'incident.assign'=>'تعيين مسؤول عن بلاغ','incident.investigate'=>'بدء متابعة بلاغ','incident.escalate'=>'تصعيد بلاغ','incident.resolve'=>'إغلاق بلاغ',
  'settlement.approve'=>'اعتماد تسوية','settlement.reject'=>'رفض تسوية','settlement.collect'=>'تسجيل سداد عمولة','trip.complete_at_estimate'=>'إنهاء رحلة بالأجرة المقدرة','refund.request'=>'طلب استرداد','refund.approve'=>'اعتماد استرداد','refund.reject'=>'رفض استرداد',
  'withdrawal.approve'=>'اعتماد سحب','withdrawal.reject'=>'رفض سحب','provider.update'=>'تعديل بوابة دفع','reconciliation.approve'=>'اعتماد مطابقة','trip.reassign'=>'إعادة تعيين كابتن الرحلة',
  'category.create'=>'إضافة فئة مركبات','category.update'=>'تعديل فئة مركبات','category.propose'=>'اقتراح تعديل فئة',
  'trip.contact'=>'عرض رقم طرف في رحلة','rider.wallet'=>'عرض رصيد عميل',
  'setting.update'=>'تعديل إعداد','setting.propose'=>'اقتراح تعديل إعداد','setting.approve'=>'اعتماد تعديل إعداد','setting.withdraw'=>'إلغاء اقتراح إعداد','risk.decide'=>'قرار مراجعة عملية مشبوهة',
  'security.update'=>'تعديل سياسة الأمان','dispatch.update'=>'تعديل قواعد التوزيع',
  'zone.create'=>'إضافة منطقة خدمة','zone.update'=>'تعديل منطقة خدمة','zone.propose'=>'اقتراح منطقة خدمة','notice.send'=>'إرسال إشعار تشغيلي',
  'tariff.create'=>'إضافة سعر','tariff.update'=>'تعديل سعر','tariff.propose'=>'اقتراح تعديل سعر',_=>action,
};

/// What an action is about, as the row icons name it.
String auditSubject(String action)=>switch(action.split('.').first){
  _ when action=='rider.wallet'=>'payment',
  'staff'||'captain'||'rider'=>'account','role'||'security'||'incident'||'risk'=>'safety',
  'vehicle'||'trip'||'category'=>'trip','document'||'settlement'=>'settlement',
  'refund'||'withdrawal'||'provider'||'reconciliation'||'tariff'=>'payment','notice'=>'broadcast',_=>'setting',
};

/// The action of one row. A changed setting is named, because its value alone does not say which one it is.
String auditTitle(AuditEvent e)=>switch((auditAction(e.action),settingNames[e.resourceType])){
  (final action,final name?) when e.action.startsWith('setting.')=>'$action: $name',
  (final action,_)=>action,
};

const _auditWords={
  'active':'نشط','suspended':'معلّق','pending':'قيد المراجعة','approved':'معتمدة','paid':'مسددة','inProgress':'جارية',
  'captains':'الكباتن','riders':'العملاء','staff':'الموظفون',...refundReasons,
};
final _auditId=RegExp(r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$');

/// The stored value in words staff read. A code keeps its place when no word is known
/// for it, and an internal id, which means nothing to a reader, is left out.
/// [words] adds the reasons and document names of this deployment.
String auditWords(String action,String value,[Map<String,String> words=const {}]){
  if(action=='role.update')return value;
  final settled={for(final (code,name) in settlementMethods)if(action=='settlement.collect')code:name};
  String word(String part){
    final text=part.trim(),split=text.indexOf(':');
    final known=settled[text]??words[text]??_auditWords[text];
    if(known!=null||split<1)return known??text;
    // A document or a trip with its reason, and the fare of an estimated trip in minor units.
    final head=text.substring(0,split),tail=text.substring(split+1).trim(),minor=int.tryParse(tail);
    if(action=='trip.complete_at_estimate'&&minor!=null)return '${words[head]??head} • ${moneyText(Money(minorUnits:minor,currency:'YER'))}';
    return words.containsKey(head)||words.containsKey(tail)?'${words[head]??head}: ${words[tail]??tail}':text;
  }
  return value.split(RegExp(r' [•|] ')).where((part)=>!_auditId.hasMatch(part.trim())).map(word).join(' • ');
}

/// One line for the card; the full stored value opens when the card is tapped.
String auditValue(String action,String? value,[Map<String,String> words=const {}]){
  if(value==null||value.isEmpty)return '—';
  if(action!='role.update')return auditWords(action,value,words);
  final split=value.lastIndexOf(': ');
  return split<0?value:'${value.substring(0,split)} • ${value.substring(split+2).split(', ').where((p)=>p.isNotEmpty).length} صلاحية';
}
