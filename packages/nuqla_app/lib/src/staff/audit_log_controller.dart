import 'dart:async';
import '../administration/setting_text.dart' show settingNames;
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../finance/settlement_text.dart';
import '../payments/payment_control_text.dart';
import '../shared/error_message.dart';
import '../shared/money_text.dart';
import '../shared/app_clock.dart';
import '../shared/yemen_time.dart';
export '../shared/yemen_time.dart' show auditTime;

/// The kinds of action staff can narrow the log to, each the action domains it covers.
const auditKinds=<(String,List<String>)>[
  ('الموظفون والصلاحيات',['staff','role','security']),('الكباتن والوثائق',['captain','document','vehicle']),
  ('العملاء',['rider']),('الرحلات',['trip']),('المالية',['settlement','refund','withdrawal','provider','reconciliation']),
  ('التسعير والإعدادات',['tariff','setting','dispatch','category','zone']),('البلاغات والأمان',['incident','risk']),('الإشعارات',['notice']),
];

/// How far back the log reaches.
enum AuditPeriod{all('كل الفترات'),today('اليوم'),week('آخر 7 أيام'),month('آخر 30 يومًا'),range('فترة محددة');
  const AuditPeriod(this.label);final String label;}

/// What the log is narrowed to: typed words, kinds of action and a period.
final class AuditQuery{
  const AuditQuery({this.text='',this.kinds=const {},this.period=AuditPeriod.all,this.from,this.to});
  final String text;
  /// Indexes into [auditKinds].
  final Set<int> kinds;
  final AuditPeriod period;
  /// The first and last day of a chosen period, as dates in Yemen.
  final DateTime? from,to;
  bool get narrowed=>kinds.isNotEmpty||period!=AuditPeriod.all;
  int get count=>kinds.length+(period==AuditPeriod.all?0:1);
  AuditQuery copyWith({String? text,Set<int>? kinds,AuditPeriod? period,DateTime? from,DateTime? to})=>
    AuditQuery(text:text??this.text,kinds:kinds??this.kinds,period:period??this.period,from:from??this.from,to:to??this.to);
  AuditQuery get cleared=>AuditQuery(text:text);

  /// The instants the server is asked for, counted in Yemen days.
  (DateTime?,DateTime?) span(DateTime now){
    DateTime day(DateTime d)=>DateTime.utc(d.year,d.month,d.day).subtract(const Duration(hours:3));
    final today=day(yemenTime(now));
    return switch(period){
      AuditPeriod.all=>(null,null),
      AuditPeriod.today=>(today,null),
      AuditPeriod.week=>(today.subtract(const Duration(days:6)),null),
      AuditPeriod.month=>(today.subtract(const Duration(days:29)),null),
      AuditPeriod.range=>(from==null?null:day(from!),to==null?null:day(to!).add(const Duration(days:1))),
    };
  }
}

/// Letters that Arabic writes in more than one way are read as one.
String auditFold(String text)=>text.trim().toLowerCase().replaceAll(RegExp('[\u064B-\u0652\u0640]'),'')
  .replaceAll(RegExp('[أإآ]'),'ا').replaceAll('ة','ه').replaceAll('ى','ي');

/// The actions whose name contains the typed words.
List<String> auditActionsNamed(String text){
  final typed=auditFold(text);
  if(typed.length<2)return const [];
  return [for(final e in auditActionNames.entries)if(auditFold(e.value).contains(typed))e.key];
}

/// The server's immutable audit log, newest first, read a page at a time as the list scrolls.
final class AuditLogController extends ChangeNotifier {
  AuditLogController(this.auth,this.client):_session=auth.session{auth.addListener(_sessionChanged);}
  static const pageSize=25;
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  bool _disposed=false,busy=false,loading=false,loaded=false;
  int _generation=0,_listing=0;
  /// Why the detail, or the list, could not be read.
  String? error,listError,_next;
  AuditQuery query=const AuditQuery();
  List<AuditEvent> _rows=const [];
  AuditEvent? _selected;
  AuditDetail? _detail;

  bool _may(String permission)=>!_disposed&&!auth.busy&&!auth.restoring&&_session!=null&&identical(_session,auth.session)&&
      _session!.role=='control'&&_session!.permissions.contains(permission);
  bool get canList=>_may('adm-02.listAudit');
  bool get canOpen=>_may('adm-02.getAuditDetail');
  List<AuditEvent> get rows=>canList?_rows:const [];
  AuditDetail? get detail=>canOpen?_detail:null;
  /// More rows wait on the server.
  bool get hasMore=>_next!=null;

  /// Reads the first page for [next], or for the current query, in place of any list being read.
  Future<void> load([AuditQuery? next])async{
    if(next!=null)query=next;
    if(!canList)return;
    final listing=++_listing;
    _rows=const [];_next=null;loaded=false;listError=null;loading=true;notifyListeners();
    await _read(listing,null);
  }

  /// Reads the page after the last row shown. A failed page is asked for again by calling this again.
  Future<void> more()async{
    if(!canList||loading||_next==null)return;
    loading=true;listError=null;notifyListeners();
    await _read(_listing,_next);
  }

  Future<AuditEventPage> _page(Session session,String? cursor){
    final q=query,text=q.text.trim(),named=auditActionsNamed(text);
    final (from,to)=q.span(appClock.now());
    return client(session).listAudit(cursor:cursor,limit:pageSize,
      query:text.isEmpty?null:text,queryActions:named.isEmpty?null:named.join(','),
      kinds:q.kinds.isEmpty?null:[for(final i in q.kinds.toList()..sort())...auditKinds[i].$2].join(','),from:from,to:to);
  }

  Future<void> _read(int listing,String? cursor)async{
    final session=_session!;
    bool current()=>!_disposed&&listing==_listing&&identical(session,auth.session);
    try{
      final page=await _page(session,cursor);
      if(!current())return;
      final seen={for(final r in _rows)r.id};
      _rows=List.unmodifiable([..._rows,...page.items.where((r)=>seen.add(r.id))]);
      _next=page.nextCursor;loaded=true;
    }
    // The server shows the audit only to staff over every city, whatever else the role allows.
    catch(e){if(current())listError=e is ApiException&&e.statusCode==403?'سجل التدقيق متاح لمن يدير كل المدن فقط':errorMessage(e);}
    finally{if(current()){loading=false;notifyListeners();}}
  }

  /// Puts the events recorded since the list was read above its rows, and keeps every row already read.
  /// When more arrived than one page holds, the list is read again from the newest.
  Future<void> fresh()async{
    if(!canList||loading||!loaded||_rows.isEmpty)return;
    final listing=_listing,session=_session!;
    try{
      final page=await _page(session,null);
      if(_disposed||listing!=_listing||loading||!identical(session,auth.session))return;
      final known={for(final r in _rows)r.id};
      final added=page.items.takeWhile((r)=>!known.contains(r.id)).toList();
      if(added.isEmpty)return;
      if(added.length==page.items.length){unawaited(load());return;}
      _rows=List.unmodifiable([...added,..._rows]);notifyListeners();
    }
    // The rows already read stay as they were; the next visit asks again.
    catch(_){}
  }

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
    catch(e){if(current())error=errorMessage(e);return false;}
    finally{if(!_disposed&&generation==_generation){busy=false;notifyListeners();}}
  }
  void _sessionChanged(){
    final next=auth.busy||auth.restoring?null:auth.session;
    if(_disposed||identical(next,_session))return;
    _session=next;++_generation;++_listing;busy=false;loading=false;loaded=false;error=null;listError=null;_rows=const [];_next=null;
    query=const AuditQuery();_selected=null;_detail=null;
    notifyListeners();
  }
  @override
  void dispose(){_disposed=true;++_generation;++_listing;auth.removeListener(_sessionChanged);super.dispose();}
}

/// The name of every action the server writes, as staff read it.
const auditActionNames=<String,String>{
  'staff.create':'إضافة موظف','staff.update':'تعديل حساب موظف','staff.resetAccess':'إصدار رمز دخول لموظف',
  'role.update':'تغيير الصلاحيات','captain.approve':'اعتماد كابتن',
  'rider.suspend':'تعليق حساب عميل','rider.reactivate':'إعادة تفعيل عميل',
  'captain.suspend':'تعليق حساب كابتن','captain.reactivate':'إعادة تفعيل كابتن',
  'rider.deletion_wait':'تأجيل حذف حساب عميل','captain.deletion_wait':'تأجيل حذف حساب كابتن',
  'document.approve':'اعتماد وثيقة','document.reject':'رفض وثيقة','document.revoke':'إلغاء اعتماد وثيقة',
  'vehicle.approve':'اعتماد مركبة','vehicle.reject':'رفض مركبة',
  'incident.assign':'تعيين مسؤول عن بلاغ','incident.investigate':'بدء متابعة بلاغ','incident.escalate':'تصعيد بلاغ','incident.resolve':'إغلاق بلاغ',
  'settlement.approve':'اعتماد تسوية','settlement.reject':'رفض تسوية','settlement.collect':'تسجيل سداد عمولة','trip.complete_at_estimate':'إنهاء رحلة بالأجرة المقدرة','refund.request':'طلب استرداد','refund.approve':'اعتماد استرداد','refund.reject':'رفض استرداد',
  'withdrawal.approve':'اعتماد سحب','withdrawal.reject':'رفض سحب','provider.update':'تعديل بوابة دفع','reconciliation.approve':'اعتماد مطابقة','trip.reassign':'إعادة تعيين كابتن الرحلة',
  'category.create':'إضافة فئة مركبات','category.update':'تعديل فئة مركبات','category.propose':'اقتراح تعديل فئة',
  'trip.contact':'عرض رقم طرف في رحلة','rider.wallet':'عرض رصيد عميل',
  'setting.update':'تعديل إعداد','setting.propose':'اقتراح تعديل إعداد','setting.approve':'اعتماد تعديل إعداد','setting.withdraw':'إلغاء اقتراح إعداد','risk.decide':'قرار مراجعة عملية مشبوهة',
  'security.update':'تعديل سياسة الأمان','dispatch.update':'تعديل قواعد التوزيع',
  'zone.create':'إضافة منطقة خدمة','zone.update':'تعديل منطقة خدمة','zone.propose':'اقتراح منطقة خدمة','notice.send':'إرسال إشعار تشغيلي',
  'tariff.create':'إضافة سعر','tariff.update':'تعديل سعر','tariff.propose':'اقتراح تعديل سعر'
};

String auditAction(String action)=>auditActionNames[action]??action;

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
