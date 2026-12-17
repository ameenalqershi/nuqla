import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, session, jsonResponse, tapKey;
import 'cancellation_receipt_original_runtime_test.dart' show CashFixture, tripId;
import 'support_original_runtime_test.dart' show screen, until;
import 'trip_recovery_original_runtime_test.dart' show MemoryJournal, MemoryCancellationJournal;

void main() {
  late List<http.Request> sent;
  late List<Uri> opened;
  late List<String> dialled;
  var loseReply = false;
  Incident incident() => Incident(id: tripId, status: 'open', category: 'sos', createdAt: DateTime.utc(2026), version: 1,
    referenceNumber: 'S-7', updatedAt: DateTime.utc(2026));

  Future<void> open(WidgetTester tester, {String? status = 'inProgress'}) async {
    sent = []; opened = []; dialled = [];
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final trip = status == null ? null : Trip.fromJson(CashFixture().trip('completed', 5).toJson()
      ..['status'] = status..remove('completedAt')..remove('finalFare'));
    final deps = AppDependencies(role: 'rider', enableCashCycle: true, enableTripRecovery: true, enableSupport: true, enableSafety: true, documentImages: ({required bool camera}) async => null,
      bookingJournal: MemoryJournal(), cancellationJournal: MemoryCancellationJournal(),
      dial: (phone) async { dialled.add(phone); return true; }, openLink: (link) async { opened.add(link); return true; },
      baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = session(),
      transport: MockClient((r) async {
        final path = r.url.path.replaceFirst('/api/v1', '');
        if (r.method != 'GET') sent.add(r);
        if (path == '/trips') return jsonResponse(TripPage(items: trip != null && r.url.queryParameters['status'] == status ? [trip] : []).toJson());
        if (path == '/trips/$tripId') return jsonResponse(trip!.toJson());
        if (path == '/me/places') return jsonResponse({'items': []});
        if (path == '/me') return jsonResponse(Profile(id: session().actorId, fullName: 'راكب', phone: '+967770000001', emergencyPhone: '+967770000009', status: 'active', version: 1).toJson());
        if (path == '/support/contact') return jsonResponse(const SupportContact(phone: '+9671000000').toJson());
        if (path == '/trips/$tripId/contact') return jsonResponse(ContactSession(contactUri: 'tel:+967770000005', expiresAt: DateTime.now().toUtc()).toJson());
        if (path == '/incidents') {
          if (loseReply) { loseReply = false; throw http.ClientException('lost'); }
          return jsonResponse(incident().toJson());
        }
        if (path == '/trips/$tripId/share' && r.method == 'POST') {
          return jsonResponse(ShareLink(url: 'https://api.test/share#${'A' * 64}', expiresAt: DateTime.now().toUtc().add(const Duration(hours: 6))).toJson());
        }
        if (path == '/trips/$tripId/share') return http.Response('', 204);
        throw StateError('Unexpected ${r.method} ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'rider', screens: nuqlaScreens, start: 1, home: 2, dependencies: deps));
    await until(tester, screen(switch (status) { 'inProgress' => 36, 'assigned' => 33, _ => 2 }));
  }

  testWidgets('original 57 shares one link with the trusted contact and stops it', (tester) async {
    await open(tester);
    expect(find.text('اتصال بالكابتن   •   مشاركة الرحلة'), findsOneWidget);
    await tapKey(tester, 'safety-reach');
    await tester.tap(find.text('الاتصال بالدعم')); await tester.pumpAndSettle();
    await until(tester, find.text('+9671000000'));
    await tester.tap(find.text('إغلاق')); await tester.pumpAndSettle();
    await tapKey(tester, 'rider-36-fig-32:2620');
    await until(tester, screen(57));
    await until(tester, find.textContaining('+967770000009'));
    expect(find.text('الرحلة جارية'), findsOneWidget);
    expect(find.text('جارية • 12 دقيقة للوصول'), findsNothing);
    expect(sent, isEmpty);
    await tapKey(tester, 'rider-57-local-1-None-20-754');
    await until(tester, find.textContaining('واتساب إلى'));
    await tester.tap(find.textContaining('واتساب إلى'));
    await until(tester, find.textContaining('فعّال حتى'));
    expect(opened.single.toString(), startsWith('https://wa.me/967770000009?text='));
    expect(opened.single.queryParameters['text'], endsWith('https://api.test/share#${'A' * 64}'));
    String? copied;
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, (call) async {
      if (call.method == 'Clipboard.setData') copied = (call.arguments as Map)['text'] as String;
      return null;
    });
    await tapKey(tester, 'rider-57-local-1-None-20-754');
    await until(tester, find.text('نسخ الرابط'));
    await tester.tap(find.text('نسخ الرابط'));
    await until(tester, find.textContaining('نُسخ الرابط'));
    expect(copied, 'https://api.test/share#${'A' * 64}');
    expect(sent, hasLength(1));
    await tapKey(tester, 'safety-share-stop');
    await until(tester, find.byKey(const ValueKey('change-stop')));
    expect(sent, hasLength(1));
    await tester.tap(find.byKey(const ValueKey('change-stop')));
    await until(tester, find.textContaining('ينتهي بانتهاء الرحلة'));
    expect(sent.last.method, 'DELETE');
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 33 opens sharing before the trip starts', (tester) async {
    await open(tester, status: 'assigned');
    expect(tester.getRect(find.byKey(const ValueKey('safety-reach'))).contains(tester.getCenter(find.text('اتصال بالكابتن   •   مشاركة الرحلة'))), isTrue);
    await tapKey(tester, 'safety-reach');
    await tester.tap(find.text('الاتصال بالكابتن')); await tester.pumpAndSettle();
    for (var i = 0; i < 60 && dialled.isEmpty; i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10)));
      await tester.pump(const Duration(milliseconds: 20));
    }
    expect(dialled, ['+967770000005']);
    expect(jsonDecode(sent.single.body), {'party': 'captain'});
    await tapKey(tester, 'safety-reach');
    await tester.tap(find.text('مشاركة الرحلة').last); await tester.pumpAndSettle();
    await until(tester, screen(57));
    expect(find.text('الكابتن في الطريق إليك'), findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 41 reports an emergency once and then offers the call', (tester) async {
    await open(tester);
    await tapKey(tester, 'rider-36-fig-19:2092');
    await until(tester, screen(41));
    for (var attempt = 0; attempt < 2; attempt++) {
      loseReply = attempt == 0;
      await tapKey(tester, 'rider-41-fig-32:2602');
      await until(tester, find.textContaining('إرسال بلاغ طوارئ'));
      await tester.tap(find.textContaining('إرسال بلاغ طوارئ'));
      await until(tester, find.text('+9671000000'));
      if (attempt == 1) expect(find.text('وصل بلاغك S-7 إلى فريق السلامة'), findsOneWidget);
      await tester.tap(find.text('إغلاق'));
      await tester.pump(const Duration(seconds: 5));
      await tester.pumpAndSettle();
    }
    expect(sent, hasLength(2));
    expect(sent[0].headers['idempotency-key'], sent[1].headers['idempotency-key']);
    expect(jsonDecode(sent[1].body), {'category': 'sos', 'description': 'طلب مساعدة عاجلة من التطبيق', 'tripId': tripId});
    await tester.pumpWidget(const SizedBox());
  });
}
