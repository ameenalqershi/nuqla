import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, actor, session, jsonResponse, tapKey;

/// A captain whose account is not approved is told why on the original C21, and nothing is sent.
void main() {
  for (final (status, said, line) in [
    ('pending', 'حسابك قيد المراجعة. يمكنك بدء العمل بعد اعتماده', 'الحساب قيد المراجعة'),
    ('rejected', 'لم يُعتمد حسابك. تواصل مع الدعم لمعرفة السبب', 'الحساب غير معتمد'),
    ('suspended', 'حسابك موقوف. تواصل مع الدعم', 'الحساب موقوف'),
  ]) {
    testWidgets('a $status captain cannot start work and reads why', (tester) async {
      await tester.binding.setSurfaceSize(const Size(390, 844));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      final writes = <String>[];
      final deps = AppDependencies(role: 'captain', enableCashCycle: true, baseUri: Uri.parse('https://api.test'),
        vault: MemoryVault()..value = session(),
        transport: MockClient((r) async {
          if (r.url.path == '/api/v1/captains/me' && r.method == 'GET') {
            return jsonResponse(Captain(id: actor, fullName: 'كابتن جديد', phone: '+967777123456', status: status,
                availability: 'offline', version: 1).toJson());
          }
          writes.add('${r.method} ${r.url.path}');
          throw StateError('Unexpected request: ${r.url.path}');
        }));
      addTearDown(deps.dispose);
      await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 44, home: 1, dependencies: deps));
      for (var i = 0; i < 60 && find.byKey(const ValueKey('screen-21')).evaluate().isEmpty; i++) {
        await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
        await tester.pump(const Duration(milliseconds: 20));
      }
      await tester.pumpAndSettle();
      expect(find.text(line), findsOneWidget);
      await tapKey(tester, 'captain-21-fig-19:2120');
      expect(find.byKey(const ValueKey('screen-21')), findsOneWidget);
      expect(find.text(said), findsOneWidget);
      expect(writes, isEmpty);
      await tester.pumpWidget(const SizedBox());
    });
  }

  testWidgets('the account list on C15 names the captain\'s own car, not the design sample', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    const city = '33333333-3333-4333-8333-333333333333', category = '44444444-4444-4444-8444-444444444444';
    final deps = AppDependencies(role: 'captain', enableCashCycle: true, enableCaptainRegistration: true, enableCaptainDocuments: true,
      documentKindLabels: const {'id': 'الهوية الشخصية'}, documentRejectionReasons: const {'unclear': 'الصورة غير واضحة'},
      documentImages: ({required bool camera}) async => null, baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault()..value = session(),
      transport: MockClient((r) async => switch (r.url.path.replaceFirst('/api/v1', '')) {
        '/captains/me' => jsonResponse(Captain(id: actor, fullName: 'كابتن', phone: '+967777123456', status: 'approved', availability: 'offline', version: 1,
            vehicle: const Vehicle(id: '55555555-5555-4555-8555-555555555555', captainId: actor, categoryId: category, make: 'هيونداي', model: 'أكسنت',
                plate: '1-2345', color: 'أبيض', seats: 4, status: 'approved', version: 1, manufactureYear: 2018)).toJson()),
        '/captains/me/documents' => jsonResponse(const DocumentPage(items: []).toJson()),
        '/cities' => jsonResponse(const CityPage(items: [City(id: city, name: 'عدن', enabled: true)]).toJson()),
        '/vehicle-categories' => jsonResponse(const VehicleCategoryPage(items: [VehicleCategory(id: category, name: 'اقتصادي', seats: 4, enabled: true, version: 1)]).toJson()),
        _ => jsonResponse(const TripPage(items: []).toJson()),
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 53, home: 53, dependencies: deps));
    for (var i = 0; i < 30; i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
      await tester.pump(const Duration(milliseconds: 20));
    }
    await tapKey(tester, 'captain-53-fig-32:2690');
    expect(find.byKey(const ValueKey('screen-15')), findsOneWidget);
    expect(find.text('هيونداي أكسنت'), findsOneWidget);
    expect(find.text('تويوتا كورولا'), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });
}
