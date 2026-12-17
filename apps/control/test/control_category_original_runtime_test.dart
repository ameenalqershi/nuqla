import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, jsonResponse, tapKey;
import 'control_trip_original_runtime_test.dart' show controlSession, ready;

String id(int n) => '3000000$n-1111-4111-8111-111111111111';
Finder screen(int n) => find.byKey(ValueKey('screen-$n'));
Finder input(String key) => find.byKey(ValueKey('design-field-$key'));
const save = 'control-59-fig-32:2922';

void main() {
  late List<http.Request> sent;
  CategoryProposal? pending;
  Future<void> open(WidgetTester tester) async {
    sent = [];
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'control',
      controlPricingScope: ControlPricingScope(zoneId: id(0), economyCategoryId: id(1), taxiCategoryId: id(2), familyCategoryId: id(3)),
      baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = controlSession(
        ['cap-02.listCategories', 'cap-02.updateCategory', 'cap-02.requestCategoryApproval']),
      transport: MockClient((r) async {
        if (r.method == 'GET') {
          return jsonResponse(VehicleCategoryPage(items: [for (var i = 1; i < 4; i++)
            VehicleCategory(id: id(i), name: 'فئة $i', seats: 4, enabled: true, version: 7, pendingChange: i == 1 ? pending : null)]).toJson());
        }
        sent.add(r);
        if (r.method == 'PUT') {
          pending = null;
          return jsonResponse(VehicleCategory(id: id(1), name: 'فئة 1', seats: 6, enabled: true, version: 8).toJson());
        }
        return jsonResponse(Approval(id: id(9), actionType: 'updateCategory', resourceId: id(1), requesterId: id(8), status: 'pending', version: 1,
          commandDigest: 'b' * 64, expiresAt: DateTime.now().toUtc().add(const Duration(days: 3)), resourceVersion: 7).toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: 11, dependencies: deps));
    await ready(tester, screen(11));
    await ready(tester, find.text('فئة 1'));
    await tapKey(tester, 'control-11-fig-32:2832'); await ready(tester, screen(59));
  }
  setUp(() => pending = null);

  testWidgets('original 59 proposes a reviewed category change', (tester) async {
    await open(tester);
    await tapKey(tester, save);
    expect(find.byType(AlertDialog), findsNothing);
    await tester.enterText(input('category-seats'), '0');
    await tapKey(tester, save);
    expect(find.byType(AlertDialog), findsNothing);
    await tester.enterText(input('category-seats'), '٦');
    await tester.enterText(input('category-requirements'), 'مكيف يعمل');
    await tapKey(tester, 'control-59-status');
    await ready(tester, find.widgetWithText(ListTile, 'متوقفة'));
    await tester.tap(find.widgetWithText(ListTile, 'متوقفة')); await tester.pumpAndSettle();
    await tapKey(tester, save);
    await ready(tester, find.text('عدد الركاب: من 4 إلى 6'));
    for (final line in ['إيقاف الفئة عن الحجوزات الجديدة', 'المتطلبات: من دون متطلبات إلى مكيف يعمل',
      'تغيير المتطلبات يوقف كل مركبات الفئة حتى تُراجع من جديد']) {
      expect(find.text(line), findsOneWidget);
    }
    expect(sent, isEmpty);
    await tester.tap(find.byKey(const ValueKey('change-send'))); await ready(tester, screen(11));
    expect(sent.single.url.path, '/api/v1/vehicle-categories/${id(1)}/approval-requests');
    expect(sent.single.headers['if-match'], '"7"');
    expect(jsonDecode(sent.single.body), {'name': 'فئة 1', 'seats': 6, 'enabled': false, 'vehicleRequirements': 'مكيف يعمل'});
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a colleague sees how many vehicles stop before approving', (tester) async {
    pending = CategoryProposal(id: id(9), requesterId: id(8), requesterName: 'سالم', vehiclesToReview: 3,
      expiresAt: DateTime.now().toUtc().add(const Duration(days: 2)), input: const VehicleCategoryInput(name: 'فئة 1', seats: 6, enabled: true));
    await open(tester);
    expect(find.byType(TextField), findsNothing);
    await tapKey(tester, save);
    await ready(tester, find.text('يتوقف 3 من المركبات المعتمدة حتى تُراجع من جديد'));
    expect(find.text('اقترحه: سالم'), findsOneWidget);
    await tester.tap(find.byKey(const ValueKey('change-approve'))); await ready(tester, screen(49));
    expect([sent.single.method, sent.single.url.path], ['PUT', '/api/v1/vehicle-categories/${id(1)}']);
    expect(jsonDecode(sent.single.body), {'name': 'فئة 1', 'seats': 6, 'enabled': true});
    await tapKey(tester, 'control-49-fig-32:2892'); await ready(tester, screen(11));
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('the author can only wait', (tester) async {
    pending = CategoryProposal(id: id(9), requesterId: controlSession(const []).actorId, vehiclesToReview: 0,
      expiresAt: DateTime.now().toUtc().add(const Duration(days: 2)), input: const VehicleCategoryInput(name: 'اسم جديد', seats: 4, enabled: true));
    await open(tester);
    expect(find.text('بانتظار اعتماد مدير آخر'), findsOneWidget);
    await tapKey(tester, save);
    expect(sent, isEmpty); expect(find.byType(AlertDialog), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });
}
