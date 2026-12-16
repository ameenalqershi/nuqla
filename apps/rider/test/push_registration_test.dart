import 'dart:async';
import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/firebase_push_source.dart';
import 'original_runtime_test.dart' show MemoryVault,session;

final class FakeTokens implements PushTokenSource{
  final refreshed=StreamController<String>.broadcast();
  String? value='first-device-token-value';
  @override String get platform=>'android';
  @override Future<String?> token()async=>value;
  @override Stream<String> get changes=>refreshed.stream;
}
Future<void> pump()=>Future<void>.delayed(const Duration(milliseconds:30));

void main(){
  late List<Map<String,dynamic>> sent;
  AppDependencies open(FakeTokens tokens,{bool signedIn=true,int status=204}){
    sent=[];
    final vault=MemoryVault();
    if(signedIn)vault.value=session();
    return AppDependencies(role:'rider',baseUri:Uri.parse('https://api.test'),vault:vault,pushTokens:tokens,
      transport:MockClient((r)async{
        if(r.url.path!='/api/v1/notifications/devices/current')return http.Response('{}',404);
        expect(r.method,'PUT');expect(r.headers['authorization'],startsWith('Bearer '));
        sent.add(jsonDecode(r.body) as Map<String,dynamic>);
        return http.Response('',status);
      }));
  }
  test('a signed-in phone registers once and again when its address changes',()async{
    final tokens=FakeTokens(),deps=open(tokens);
    await deps.auth.restore();await pump();
    expect(sent,[{'token':'first-device-token-value','platform':'android'}]);
    tokens.refreshed.add('second-device-token-value');await pump();
    expect(sent.last['token'],'second-device-token-value');
    tokens.refreshed.add('second-device-token-value');await pump();
    expect(sent,hasLength(2));
    deps.dispose();
  });
  test('signed-out, declined and failing registration stay silent',()async{
    for(final (signedIn,token,status,count) in [(false,'first-device-token-value',204,0),(true,null,204,0),
      (true,'first-device-token-value',503,1)]){
      final deps=open(FakeTokens()..value=token,signedIn:signedIn,status:status);
      await deps.auth.restore();await pump();
      expect(sent,hasLength(count));
      deps.dispose();
    }
  });
  test('push stays off without build configuration',()=>expect(FirebasePushSource.fromEnvironment(),isNull));
}
