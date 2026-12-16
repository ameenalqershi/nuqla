import 'dart:async';
import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/authentication/application/auth_controller.dart';
import 'package:nuqla_app/src/authentication/domain/session_repository.dart';
import 'package:nuqla_app/src/wallets/wallet_read_controller.dart';

const actor = '11111111-1111-4111-8111-111111111111';
const foreign = '22222222-2222-4222-8222-222222222222';
const entryId = '33333333-3333-4333-8333-333333333333';
Session live() => Session(accessToken:'access',refreshToken:'refresh',
  expiresAt:DateTime.now().toUtc().add(const Duration(hours:1)),actorId:actor,role:'rider',permissions:const []);
class Repo implements SessionRepository {
  final events=StreamController<Session?>.broadcast();
  Session? value=live();
  Completer<void>? logoutGate;
  @override Stream<Session?> get changes=>events.stream;
  @override Future<Session?> restore()async=>value;
  @override Future<String?> accessToken()async=>value?.accessToken;
  @override Future<void> logout()async{
    if(logoutGate!=null) await logoutGate!.future;
    value=null;
  }
  @override Future<OtpChallenge> requestOtp(String phone)=>throw UnimplementedError();
  @override Future<Session> verifyOtp(String challengeId,String code)=>throw UnimplementedError();
  @override Future<Session> adminLogin(String email,String password,String otpCode)=>throw UnimplementedError();
}
http.Response response(Map<String,dynamic> json)=>http.Response(jsonEncode(json),200);
Wallet wallet(String id)=>Wallet(id:id,available:const Money(minorUnits:12345,currency:'YER'),
  held:const Money(minorUnits:200,currency:'YER'),version:2,updatedAt:DateTime.now().toUtc());
LedgerEntry entry(String id)=>LedgerEntry(id:id,amount:const Money(minorUnits:200,currency:'YER'),
  direction:'debit',kind:'hold',referenceId:actor,occurredAt:DateTime.now().toUtc());
Future<WalletReadController> create(Repo repo,MockClient transport)async{
  final auth=AuthController(repo);await auth.restore();
  final c=WalletReadController(NuqlaClient(baseUri:Uri.parse('https://api.test'),transport:transport,
    accessToken:repo.accessToken),auth,'rider');
  addTearDown(()async{c.dispose();auth.dispose();await repo.events.close();transport.close();});
  return c;
}
void main(){
  test('wallet rejects a mismatched owner and never leaves stale balance',()async{
    var n=0;
    final c=await create(Repo(),MockClient((r)async{
      expect(r.method,'GET');expect(r.url.path,'/api/v1/wallet');
      expect(r.headers['authorization'],'Bearer access');
      return response(wallet(++n==1?actor:foreign).toJson());
    }));
    await c.loadWallet();expect(c.wallet?.available.minorUnits,12345);
    await c.loadWallet();expect(c.wallet,isNull);expect(c.error,isNotNull);
  });
  test('history pages forward and back using the exact cursor',()async{
    final calls=<String?>[];
    final c=await create(Repo(),MockClient((r)async{
      expect(r.url.path,'/api/v1/wallet/entries');expect(r.url.queryParameters['limit'],'4');
      final cursor=r.url.queryParameters['cursor'];calls.add(cursor);
      return response(LedgerEntryPage(items:[entry(cursor==null?entryId:foreign)],
        nextCursor:cursor==null?'next':null).toJson());
    }));
    await c.loadHistory();expect(c.entries.single.id,entryId);
    await c.nextPage();expect(c.entries.single.id,foreign);
    await c.previousPage();expect(c.entries.single.id,entryId);
    expect(calls,[null,'next',null]);
  });
  test('logout synchronously invalidates outstanding response',()async{
    final repo=Repo()..logoutGate=Completer<void>();
    final started=Completer<void>();final pending=Completer<http.Response>();
    final c=await create(repo,MockClient((r){started.complete();return pending.future;}));
    final load=c.loadWallet();await started.future;
    final logout=c.auth.logout();
    expect(c.canRead,isFalse);expect(c.wallet,isNull);
    pending.complete(response(wallet(actor).toJson()));await load;
    expect(c.wallet,isNull);
    repo.logoutGate!.complete();await logout;
  });
}
