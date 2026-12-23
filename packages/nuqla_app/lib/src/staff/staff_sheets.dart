import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'staff_access_controller.dart';
import '../shared/arabic_count.dart';
import '../shared/choice_sheet.dart';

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
        subtitle:Text(owner?'صلاحيات كاملة، وتُدار من الخادم':members.isEmpty?'لا يوجد موظفون بهذا الدور':countedText(members.length,'موظف'))),
      if(!owner)ListTile(key:const ValueKey('staff-role-permissions'),leading:const Icon(Icons.tune),
        title:const Text('صلاحيات الدور'),onTap:()=>Navigator.pop(context,true)),
      if(x.busy)const LinearProgressIndicator(),
      if(x.error!=null)Padding(padding:const EdgeInsets.all(16),child:Text(x.error!,style:TextStyle(color:Theme.of(context).colorScheme.error))),
      if(x.note!=null&&x.error==null)Padding(padding:const EdgeInsets.all(16),child:Text(x.note!,key:const ValueKey('staff-note'),style:TextStyle(color:Theme.of(context).colorScheme.primary))),
      for(final m in members)ListTile(key:ValueKey('staff-${m.id}'),leading:Icon(m.active?Icons.person_outline:Icons.block),
        title:Text(m.name),subtitle:Text('${m.username}\n${x.cityName(m)} • ${m.active?'نشط':'موقوف'}'),isThreeLine:true,
        trailing:owner||x.isSelf(m)||!x.canUpdate?null:PopupMenuButton<String>(key:ValueKey('staff-menu-${m.id}'),tooltip:'إدارة حساب ${m.name}',enabled:!x.busy,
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
      case 'active':
        if(m.active){
          final sure=await showDialog<bool>(context:c,builder:(d)=>AlertDialog(
            content:Text('سيتوقف دخول ${m.name} فورًا حتى يُعاد تفعيل حسابه.'),actions:[
              TextButton(onPressed:()=>Navigator.pop(d,false),child:const Text('تراجع')),
              FilledButton(key:const ValueKey('staff-stop-confirm'),onPressed:()=>Navigator.pop(d,true),child:const Text('إيقاف الحساب')),
            ]));
          if(sure!=true)return;
        }
        if(await x.update(m,active:!m.active)!=null)x.tell(m.active?'أُوقف حساب ${m.name}':'أُعيد تفعيل حساب ${m.name}');
      case 'role':
        final next=await chooseFrom(c,'الدور',[for(final r in x.roles)if(!x.isOwner(r))(r,r.name)]);
        if(next==null)return;
        if(next.id==m.roleId)return x.tell('${m.name} يعمل بهذا الدور أصلًا');
        if(await x.update(m,role:next)!=null)x.tell('صار ${m.name} ${next.name}');
      case 'city':
        final next=await chooseFrom(c,'المدينة',[for(final v in x.cities)(v,v.name)]);
        if(next==null)return;
        if(next.id==m.cityId)return x.tell('${m.name} يعمل في ${next.name} أصلًا');
        if(await x.update(m,city:next)!=null)x.tell('نُقل ${m.name} إلى ${next.name}');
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
