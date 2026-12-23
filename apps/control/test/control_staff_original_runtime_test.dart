import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'control_trip_original_runtime_test.dart' show controlSession,ready;
import 'original_runtime_test.dart' show MemoryVault,jsonResponse,tapKey;

String id(int n)=>'${'$n'*8}-1111-4111-8111-111111111111';
const code='NQ-12AB-34CD-56EF-7890';
const grants=['id-02.listStaffRoles','id-02.listStaff','id-02.createStaff','id-02.updateStaff','id-02.updateStaffRole','cus-02.listCities'];

void main(){
  late List<http.Request> writes;
  late List<StaffRole> roles;
  late List<Staff> members;
  var loseReply=false;
  Future<void> open(WidgetTester tester,{List<String>? permissions=grants})async{
    writes=[];loseReply=false;
    roles=[StaffRole(id:id(1),name:'المالك',permissions:const ['trp-01.listTrips'],version:1,description:'كل شيء'),
      StaffRole(id:id(2),name:'مشرف عدن',permissions:const ['trp-01.listTrips','saf-01.listIncidents'],version:4,description:'الأسطول')];
    members=[Staff(id:id(5),name:'سالم أحمد',username:'salem@example.test',permissions:const [],active:true,version:3,
      email:'salem@example.test',roleId:id(2),cityId:id(7))];
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final vault=MemoryVault();
    if(permissions!=null)vault.value=controlSession(permissions);
    final deps=AppDependencies(role:'control',enableStaffAccess:true,baseUri:Uri.parse('https://api.test'),vault:vault,
      transport:MockClient((r)async{
        final path=r.url.path.replaceFirst('/api/v1','');
        if(r.method=='GET'){
          if(path=='/staff/roles')return jsonResponse(StaffRolePage(items:roles).toJson());
          if(path=='/staff')return jsonResponse(StaffPage(items:members).toJson());
          if(path=='/cities')return jsonResponse(CityPage(items:[City(id:id(7),name:'عدن',enabled:true),City(id:id(8),name:'تعز',enabled:true)]).toJson());
        }
        writes.add(r);
        final body=jsonDecode(r.body) as Map<String,dynamic>;
        if(path=='/auth/admin/activate')return jsonResponse(const StaffActivation(totpSecret:'ABCDEFGH',totpUri:'otpauth://totp/x').toJson());
        if(path.startsWith('/staff/roles/')){
          return jsonResponse(StaffRole(id:id(2),name:body['name'] as String,permissions:(body['permissions'] as List).cast<String>(),version:5).toJson());
        }
        if(loseReply){loseReply=false;throw http.ClientException('lost');}
        final update=r.method=='PUT';
        return jsonResponse(Staff(id:update?id(5):id(6),name:body['name'] as String,username:body['email'] as String,permissions:const [],
          active:body['active']!=false,version:update?4:1,email:body['email'] as String,roleId:body['roleId'] as String,cityId:body['cityId'] as String,
          activationCode:!update||body['resetAccess']==true?code:null).toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:26,dependencies:deps));
    if(permissions==null){await ready(tester,find.byKey(const ValueKey('screen-38')));return;}
    await ready(tester,find.byKey(const ValueKey('screen-26')));
    await tapKey(tester,'control-26-fig-19:2378');
  }

  testWidgets('original 23 and 44 show real roles and save exact permissions',(tester)async{
    await open(tester);
    await ready(tester,find.text('مشرف عدن'));
    for(final sample in ['مشرف العمليات','المحاسب','موظف الدعم'])expect(find.text(sample),findsNothing);
    await tapKey(tester,'control-23-fig-19:2348');
    await ready(tester,find.text('سالم أحمد'));
    expect(find.textContaining('عدن • نشط'),findsOneWidget);
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('staff-role-permissions')));
    await ready(tester,find.byKey(const ValueKey('screen-44')));
    expect(find.text('مسموح جزئيًا'),findsOneWidget);
    expect(find.text('مسموح'),findsNothing);
    await tapKey(tester,'control-44-fig-32:2972');
    expect(writes,isEmpty);
    await tapKey(tester,'control-44-group-1');
    expect(find.text('مسموح'),findsOneWidget);
    await tapKey(tester,'control-44-fig-32:2972');
    await ready(tester,find.byKey(const ValueKey('screen-49')));
    expect(writes.single.headers['if-match'],'"4"');
    // A permission without a switch on this screen is never dropped.
    expect((jsonDecode(writes.single.body) as Map)['permissions'],
      ['dsp-01.listDispatchCandidates','dsp-01.reassignTrip','saf-01.listIncidents','trp-01.listTrips']);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 35 creates one account and shows its code once',(tester)async{
    await open(tester);
    await ready(tester,find.text('مشرف عدن'));
    await tapKey(tester,'control-23-fig-19:2354');
    await ready(tester,find.byKey(const ValueKey('screen-35')));
    await tapKey(tester,'control-35-fig-32:2884');
    expect(find.text('اكتب اسم الموظف بحرفين على الأقل'),findsOneWidget);expect(writes,isEmpty);
    await tester.enterText(find.byKey(const ValueKey('design-field-control-staff-name')),'هدى علي');
    await tester.enterText(find.byKey(const ValueKey('design-field-control-staff-email')),'huda@host');
    await tapKey(tester,'control-35-fig-32:2884');
    expect(find.text('أدخل بريدًا صحيحًا مثل name@example.com'),findsOneWidget);expect(writes,isEmpty);
    await tester.enterText(find.byKey(const ValueKey('design-field-control-staff-email')),'Huda@example.test');
    for(final (key,choice) in [('control-35-role','مشرف عدن'),('control-35-city','تعز')]){
      await tapKey(tester,key);await tester.pumpAndSettle();
      expect(find.text('المالك'),findsNothing);
      await tester.tap(find.widgetWithText(ListTile,choice).last);await tester.pumpAndSettle();
      await ready(tester,find.text(choice));
    }
    loseReply=true;
    await tapKey(tester,'control-35-fig-32:2884');
    await ready(tester,find.textContaining('تعذّر الاتصال'));
    await tapKey(tester,'control-35-fig-32:2884');
    await ready(tester,find.text(code));
    expect(writes,hasLength(2));
    expect(writes[0].headers['idempotency-key'],writes[1].headers['idempotency-key']);
    expect(jsonDecode(writes[1].body),{'name':'هدى علي','email':'huda@example.test','roleId':id(2),'cityId':id(8)});
    await tester.pumpAndSettle();await tester.tap(find.text('تم'));
    await ready(tester,find.byKey(const ValueKey('screen-49')));
    expect(find.text(code),findsNothing);
    // The confirmation is about this change, and its button leads back to the staff.
    await tester.pumpAndSettle();
    expect(find.text('عرض الإعدادات'),findsNothing);
    await tester.tap(find.text('متابعة'),warnIfMissed:false);await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('screen-23')),findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a member can be suspended from the role sheet',(tester)async{
    await open(tester);
    await ready(tester,find.text('مشرف عدن'));
    await tapKey(tester,'control-23-fig-19:2348');
    await ready(tester,find.text('سالم أحمد'));await tester.pumpAndSettle();
    Future<void> menu(String item)async{
      await tester.tap(find.byKey(ValueKey('staff-menu-${id(5)}')));await tester.pumpAndSettle();
      await tester.tap(find.text(item));await tester.pumpAndSettle();
    }
    // The same role and the same city change nothing and say so.
    await menu('تغيير الدور');
    await tester.tap(find.text('مشرف عدن').last);await tester.pumpAndSettle();
    expect(find.text('سالم أحمد يعمل بهذا الدور أصلًا'),findsOneWidget);
    await menu('تغيير المدينة');
    await tester.tap(find.text('عدن').last);await tester.pumpAndSettle();
    expect(find.text('سالم أحمد يعمل في عدن أصلًا'),findsOneWidget);
    expect(writes,isEmpty);
    // Stopping a colleague is asked once more, and stepping back sends nothing.
    await menu('إيقاف الحساب');
    await tester.tap(find.text('تراجع'));await tester.pumpAndSettle();
    expect(writes,isEmpty);
    await menu('إيقاف الحساب');
    await tester.tap(find.byKey(const ValueKey('staff-stop-confirm')));
    await ready(tester,find.textContaining('موقوف'));
    expect(jsonDecode(writes.single.body),containsPair('active',false));
    expect(find.text('أُوقف حساب سالم أحمد'),findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a staff member activates from the original sign-in screen',(tester)async{
    await open(tester,permissions:null);
    await tester.enterText(find.byKey(const ValueKey('design-field-admin-email')),'huda@example.test');
    await tester.enterText(find.byKey(const ValueKey('design-field-admin-secret')),code);
    final login=nuqlaScreens[38]!.actions.firstWhere((a)=>a.target==1).id;
    await tapKey(tester,login);
    await ready(tester,find.byKey(const ValueKey('staff-activation')));await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const ValueKey('staff-password')),'short');
    await tester.tap(find.byKey(const ValueKey('staff-activate')));await tester.pump();
    expect(writes,isEmpty);
    for(final key in ['staff-password','staff-password-again'])await tester.enterText(find.byKey(ValueKey(key)),'a long password');
    await tester.tap(find.byKey(const ValueKey('staff-activate')));
    await ready(tester,find.text('ABCDEFGH'));
    expect(jsonDecode(writes.single.body),{'email':'huda@example.test','activationCode':code,'password':'a long password'});
    await tester.pumpAndSettle();await tester.tap(find.byKey(const ValueKey('staff-activation-done')));await tester.pumpAndSettle();
    expect(find.text('ABCDEFGH'),findsNothing);
    await tester.pumpWidget(const SizedBox());
  });
}
