import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../shared/error_message.dart';
import 'staff_access_controller.dart';

final staffActivationCode=RegExp(r'^NQ(-[0-9A-F]{4}){4}$');

Future<T?> chooseFrom<T>(BuildContext c,String title,List<(T,String)> options)=>showModalBottomSheet<T>(context:c,
  builder:(sheet)=>Directionality(textDirection:TextDirection.rtl,child:SafeArea(child:ListView(shrinkWrap:true,children:[
    ListTile(title:Text(title,style:const TextStyle(fontWeight:FontWeight.bold))),
    for(final (value,label) in options)ListTile(title:Text(label),onTap:()=>Navigator.pop(sheet,value)),
  ]))));

/// Shown once. The administrator passes it to the staff member privately.
Future<void> showActivation(BuildContext c,Staff staff)=>showDialog<void>(context:c,barrierDismissible:false,
  builder:(dialog)=>Directionality(textDirection:TextDirection.rtl,child:AlertDialog(
    key:const ValueKey('staff-activation-code'),title:const Text('رمز تفعيل الموظف'),
    content:Column(mainAxisSize:MainAxisSize.min,children:[
      Text('سلّم هذا الرمز إلى ${staff.name} مباشرة. يكتبه مع بريده في شاشة الدخول مكان كلمة المرور. صلاحيته 72 ساعة.'),
      const SizedBox(height:16),
      SelectableText(staff.activationCode!,textDirection:TextDirection.ltr,style:const TextStyle(fontSize:20,fontWeight:FontWeight.bold)),
    ]),
    actions:[
      TextButton(onPressed:()=>Clipboard.setData(ClipboardData(text:staff.activationCode!)),child:const Text('نسخ')),
      FilledButton(onPressed:()=>Navigator.pop(dialog),child:const Text('تم')),
    ])));

/// Members of one role, and the way into its permissions.
class StaffRoleSheet extends StatelessWidget {
  const StaffRoleSheet(this.x,this.role,{super.key});
  final StaffAccessController x;
  final StaffRole role;
  @override
  Widget build(BuildContext context)=>ListenableBuilder(listenable:x,builder:(context,_){
    final owner=x.isOwner(role),members=x.membersOf(role);
    return Directionality(textDirection:TextDirection.rtl,child:SafeArea(child:ListView(shrinkWrap:true,children:[
      ListTile(title:Text(role.name,style:const TextStyle(fontWeight:FontWeight.bold)),
        subtitle:Text(owner?'صلاحيات كاملة، وتُدار من الخادم':members.isEmpty?'لا يوجد موظفون بهذا الدور':'${members.length} موظف')),
      if(!owner)ListTile(key:const ValueKey('staff-role-permissions'),leading:const Icon(Icons.tune),
        title:const Text('صلاحيات الدور'),onTap:()=>Navigator.pop(context,true)),
      if(x.busy)const LinearProgressIndicator(),
      if(x.error!=null)Padding(padding:const EdgeInsets.all(16),child:Text(x.error!,style:TextStyle(color:Theme.of(context).colorScheme.error))),
      for(final m in members)ListTile(key:ValueKey('staff-${m.id}'),leading:Icon(m.active?Icons.person_outline:Icons.block),
        title:Text(m.name),subtitle:Text('${m.username}\n${x.cityName(m)} • ${m.active?'نشط':'موقوف'}'),isThreeLine:true,
        trailing:owner||x.isSelf(m)||!x.canUpdate?null:PopupMenuButton<String>(key:ValueKey('staff-menu-${m.id}'),enabled:!x.busy,
          onSelected:(v)=>_act(context,m,v),itemBuilder:(_)=>[
            PopupMenuItem(value:'active',child:Text(m.active?'إيقاف الحساب':'إعادة التفعيل')),
            const PopupMenuItem(value:'role',child:Text('تغيير الدور')),
            const PopupMenuItem(value:'city',child:Text('تغيير المدينة')),
            const PopupMenuItem(value:'reset',child:Text('إصدار رمز دخول جديد')),
          ])),
    ])));
  });
  Future<void> _act(BuildContext c,Staff m,String action)async{
    switch(action){
      case 'active':await x.update(m,active:!m.active);
      case 'role':
        final next=await chooseFrom(c,'الدور',[for(final r in x.roles)if(!x.isOwner(r))(r,r.name)]);
        if(next!=null)await x.update(m,role:next);
      case 'city':
        final next=await chooseFrom(c,'المدينة',[for(final v in x.cities)(v,v.name)]);
        if(next!=null)await x.update(m,city:next);
      case 'reset':
        final sure=await showDialog<bool>(context:c,builder:(d)=>AlertDialog(
          content:Text('سيتوقف دخول ${m.name} الحالي فورًا حتى يستخدم الرمز الجديد.'),actions:[
            TextButton(onPressed:()=>Navigator.pop(d,false),child:const Text('تراجع')),
            FilledButton(key:const ValueKey('staff-reset-confirm'),onPressed:()=>Navigator.pop(d,true),child:const Text('إصدار الرمز')),
          ]));
        if(sure!=true)return;
        final result=await x.update(m,reset:true);
        if(result?.activationCode!=null&&c.mounted)await showActivation(c,result!);
    }
  }
}

/// First sign-in of a staff member: choose a password, then add the authenticator.
class StaffActivationDialog extends StatefulWidget {
  const StaffActivationDialog(this.api,this.email,this.code,{super.key});
  final NuqlaClient api;
  final String email,code;
  @override
  State<StaffActivationDialog> createState()=>_StaffActivationDialogState();
}
class _StaffActivationDialogState extends State<StaffActivationDialog> {
  final _password=TextEditingController(),_again=TextEditingController();
  bool _busy=false;
  String? _error,_secret;
  @override
  void dispose(){_password.dispose();_again.dispose();super.dispose();}
  Future<void> _send()async{
    if(_password.text.length<12){setState(()=>_error='اختر كلمة مرور من 12 حرفًا على الأقل');return;}
    if(_password.text!=_again.text){setState(()=>_error='كلمتا المرور غير متطابقتين');return;}
    setState((){_busy=true;_error=null;});
    try{
      final result=await widget.api.activateStaff(body:StaffActivationRequest(email:widget.email,activationCode:widget.code,password:_password.text));
      if(mounted)setState(()=>_secret=result.totpSecret);
    }catch(e){if(mounted)setState(()=>_error=errorMessage(e));}
    finally{if(mounted)setState(()=>_busy=false);}
  }
  @override
  Widget build(BuildContext context)=>Directionality(textDirection:TextDirection.rtl,child:AlertDialog(
    key:const ValueKey('staff-activation'),title:Text(_secret==null?'تفعيل الحساب':'اربط تطبيق المصادقة'),scrollable:true,
    content:Column(mainAxisSize:MainAxisSize.min,children:_secret==null?[
      TextField(key:const ValueKey('staff-password'),controller:_password,obscureText:true,enabled:!_busy,maxLength:256,
        decoration:const InputDecoration(labelText:'كلمة مرور جديدة',helperText:'12 حرفًا على الأقل')),
      TextField(key:const ValueKey('staff-password-again'),controller:_again,obscureText:true,enabled:!_busy,maxLength:256,
        decoration:const InputDecoration(labelText:'أعد كتابتها')),
      if(_error!=null)Text(_error!,style:TextStyle(color:Theme.of(context).colorScheme.error)),
    ]:[
      const Text('أضف هذا المفتاح في تطبيق مصادقة مثل Google Authenticator، ثم سجّل الدخول بكلمة المرور والرمز الذي يظهر فيه. لن يظهر المفتاح مرة أخرى.'),
      const SizedBox(height:12),
      SelectableText(_secret!,textDirection:TextDirection.ltr,style:const TextStyle(fontWeight:FontWeight.bold)),
    ]),
    actions:_secret==null?[
      TextButton(onPressed:_busy?null:()=>Navigator.pop(context),child:const Text('إلغاء')),
      FilledButton(key:const ValueKey('staff-activate'),onPressed:_busy?null:_send,child:Text(_busy?'جارٍ التفعيل':'تفعيل')),
    ]:[
      TextButton(onPressed:()=>Clipboard.setData(ClipboardData(text:_secret!)),child:const Text('نسخ المفتاح')),
      FilledButton(key:const ValueKey('staff-activation-done'),onPressed:()=>Navigator.pop(context),child:const Text('أضفته')),
    ]));
}
