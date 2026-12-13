import 'dart:convert';
import 'dart:io';
import 'dart:math';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:test/test.dart';

void main() {
  final endpoint = Platform.environment['NUQLA_TEST_API_URI'];
  final outbox = Platform.environment['NUQLA_TEST_SMS_OUTBOX'];
  test('real SMS challenge, session, profile and revocation across C# and Dart', () async {
    final transport = http.Client(); addTearDown(transport.close);
    Session? session;
    final client = NuqlaClient(baseUri: Uri.parse(endpoint!), transport: transport, accessToken: () async => session?.accessToken);
    final challenge = await client.requestOtp(body: OtpRequest(phone: '+9677${10000000 + Random.secure().nextInt(89999999)}', purpose: 'signIn', role: 'rider'));
    final message = jsonDecode(await File('$outbox/${challenge.challengeId}.json').readAsString()) as Map<String, dynamic>;
    session = await client.verifyOtp(body: OtpVerify(challengeId: challenge.challengeId, code: message['code'] as String));
    final original = await client.getProfile();
    final updated = await client.updateProfile(body: const UpdateProfile(fullName: 'اختبار الربط الفعلي'), ifMatch: original.version.toString());
    expect(updated.fullName, 'اختبار الربط الفعلي'); expect(updated.version, original.version + 1);
    await client.logout();
    await expectLater(client.getProfile(), throwsA(isA<ApiException>().having((e) => e.statusCode, 'status', 401)));
  }, skip: endpoint == null || outbox == null ? 'Requires an isolated running API and private development SMS outbox' : false);
}
