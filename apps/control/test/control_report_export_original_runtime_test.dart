import 'dart:convert';
import 'dart:typed_data';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, jsonResponse, tapKey;
import 'control_trip_original_runtime_test.dart' show controlSession, ready;

const job = 'd1000000-1111-4111-8111-222222222222';
const csv = '\uFEFF"المعرّف","البيان","الأجرة (ر.ي)","الرحلات (عدد)"\n'
    'a1,"سامي ""أبو علي"", صنعاء",1686.53,3\na2,خالد,2300,\n';
Finder screen(int n) => find.byKey(ValueKey('screen-$n'));

void main() {
  late List<http.Request> sent;
  late List<(String, String, String)> saved;
  late String outcome;

  Future<void> open(WidgetTester tester, {bool allowed = true, bool canSave = true, Widget Function(Uint8List)? pages}) async {
    sent = []; saved = []; outcome = 'ready';
    var polls = 0;
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'control', enableReportingDashboard: true, enableSupport: false, baseUri: Uri.parse('https://api.test'),
      documentScanInterval: const Duration(milliseconds: 5),
      pdfPages: pages,
      saveFile: !canSave ? null : (name, type, bytes) async { saved.add((name, type, utf8.decode(bytes))); return true; },
      vault: MemoryVault()..value = controlSession(['adm-01.getTripReport', if (allowed) ...['adm-01.createExport', 'adm-01.getExport']]),
      transport: MockClient((r) async {
        sent.add(r);
        final path = r.url.path;
        if (path == '/api/v1/reports/trips/summary') {
          return jsonResponse(const TripReportSummary(totalTrips: 21, completedTrips: 15, completedBasisPoints: 7143, cancelledTrips: 6,
            cancelledBasisPoints: 2857, averagePickupSeconds: 300, averageFare: Money(minorUnits: 123400, currency: 'YER')).toJson());
        }
        if (path == '/api/v1/reports/exports') { polls = 0; return jsonResponse(const ExportJob(id: job, status: 'queued').toJson()); }
        if (path == '/api/v1/reports/exports/$job') {
          if (++polls < 2) return jsonResponse(const ExportJob(id: job, status: 'running').toJson());
          return jsonResponse(outcome == 'failed' ? const ExportJob(id: job, status: 'failed').toJson()
            : ExportJob(id: job, status: 'ready', downloadUrl: 'https://api.test/private/report-exports/$job',
                expiresAt: DateTime.now().toUtc().add(const Duration(hours: 1))).toJson());
        }
        if (path == '/private/report-exports/$job') {
          expect(r.headers['Authorization'], startsWith('Bearer '));
          if (r.headers['Accept'] == 'application/pdf') {
            return http.Response.bytes(utf8.encode('%PDF-1.7 %%EOF'), 200, headers: {'content-type': 'application/pdf', 'content-disposition': 'attachment; filename=r.pdf',
              'cache-control': 'private, no-store', 'x-content-type-options': 'nosniff'});
          }
          final bytes = Uint8List.fromList(utf8.encode(csv));
          return http.Response.bytes(bytes, 200, headers: {'content-type': 'text/csv; charset=utf-8', 'content-disposition': 'attachment; filename=r.csv',
            'cache-control': 'private, no-store', 'x-content-type-options': 'nosniff'});
        }
        throw StateError('Unexpected $path');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: 22, dependencies: deps));
    await ready(tester, screen(22));
  }
  Future<void> choose(WidgetTester tester, String action, String option) async {
    await tapKey(tester, action);
    await ready(tester, find.widgetWithText(ListTile, option));
    await tester.tap(find.widgetWithText(ListTile, option)); await tester.pumpAndSettle();
  }

  testWidgets('original 22, 36 and 53 make a real file and hand it to the phone', (tester) async {
    await open(tester);
    expect(find.text('CSV / PDF'), findsNothing);
    await choose(tester, 'control-22-fig-32:2862', 'تقرير الكباتن');
    await ready(tester, screen(36));
    expect(find.text('CSV'), findsOneWidget);
    expect(find.text('تصدير الكباتن'), findsOneWidget);
    // The design's trip type row says it has no meaning for a captains report.
    expect(find.text('لا ينطبق على هذا التقرير'), findsOneWidget);
    await choose(tester, 'control-36-report-period', 'آخر 7 أيام');
    await tapKey(tester, 'control-36-fig-32:2886');
    await ready(tester, screen(53));
    final create = sent.firstWhere((r) => r.url.path == '/api/v1/reports/exports');
    final body = jsonDecode(create.body) as Map;
    expect((body['kind'], body['exportFormat']), ('captains', 'csv'));
    expect(DateTime.parse(body['to'] as String).difference(DateTime.parse(body['from'] as String)), const Duration(days: 7));
    expect(create.headers['Idempotency-Key'], isNotEmpty);
    expect(saved, isEmpty);
    await tapKey(tester, 'control-53-fig-32:2906');
    // The file opens inside the app, with exactly its rows, and is shared from there.
    await ready(tester, find.byKey(const ValueKey('report-viewer')));
    expect(find.text('تقرير الكباتن'), findsOneWidget);
    expect(find.text('آخر 7 أيام • كل المدن'), findsOneWidget);
    expect(find.text('سامي "أبو علي", صنعاء'), findsOneWidget);
    expect(find.text('1,686.53 ر.ي'), findsOneWidget);
    expect(find.text('3,986.53 ر.ي'), findsOneWidget);
    expect(saved, isEmpty);
    await tester.tap(find.text('حفظ الملف أو مشاركته')); await tester.pumpAndSettle();
    expect(saved.single, ('nuqla-captains-report-${job.replaceAll('-', '')}.csv', 'text/csv', csv.substring(1)));
    await tester.tap(find.byTooltip('إغلاق')); await tester.pumpAndSettle();
    await tapKey(tester, 'control-53-fig-32:2908'); await ready(tester, screen(22));
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('an open report can be shown or exported, and a failed file returns to 36', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-22-fig-32:2852'); await ready(tester, find.text('21'));
    await tapKey(tester, 'control-45-fig-19:2418'); await ready(tester, screen(36));
    expect(find.text('عرض على الشاشة'), findsOneWidget);
    await choose(tester, 'control-36-report-format', 'ملف CSV يُفتح في Excel');
    outcome = 'failed';
    await tapKey(tester, 'control-36-fig-32:2886');
    await ready(tester, screen(52));
    // «إعادة المحاولة» asks for the file at once, without another press on 36.
    outcome = 'ready';
    await tapKey(tester, 'control-52-fig-32:2902');
    await ready(tester, screen(53));
    // A failed file is asked for again as a new request, not replayed.
    final keys = [for (final r in sent) if (r.url.path == '/api/v1/reports/exports') r.headers['Idempotency-Key']];
    expect(keys.toSet(), hasLength(2));
    // The figures of the open report are still there behind the file.
    Navigator.of(tester.element(screen(53))).pop(); await tester.pumpAndSettle();
    expect(find.text('21'), findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a report is also saved as a PDF file', (tester) async {
    await open(tester);
    await choose(tester, 'control-22-fig-32:2862', 'تقرير الكباتن'); await ready(tester, screen(36));
    await choose(tester, 'control-36-report-format', 'ملف PDF للطباعة والمشاركة');
    await ready(tester, find.text('PDF'));
    await tapKey(tester, 'control-36-fig-32:2886'); await ready(tester, screen(53));
    expect((jsonDecode(sent.firstWhere((r) => r.url.path == '/api/v1/reports/exports').body) as Map)['exportFormat'], 'pdf');
    await tapKey(tester, 'control-53-fig-32:2906');
    for (var i = 0; i < 20 && saved.isEmpty; i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10))); await tester.pump();
    }
    expect((saved.single.$1.endsWith('.pdf'), saved.single.$2), (true, 'application/pdf'));
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a PDF report shows its pages inside the app', (tester) async {
    await open(tester, pages: (bytes) => Text('صفحات ${bytes.length}'));
    await choose(tester, 'control-22-fig-32:2862', 'تقرير الكباتن'); await ready(tester, screen(36));
    await choose(tester, 'control-36-report-format', 'ملف PDF للطباعة والمشاركة');
    await tapKey(tester, 'control-36-fig-32:2886'); await ready(tester, screen(53));
    await tapKey(tester, 'control-53-fig-32:2906');
    await ready(tester, find.text('صفحات 14'));
    expect(saved, isEmpty);
    await tester.tap(find.text('حفظ الملف أو مشاركته')); await tester.pumpAndSettle();
    expect(saved.single.$2, 'application/pdf');
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('without the permission nothing is exported', (tester) async {
    await open(tester, allowed: false);
    await tapKey(tester, 'control-22-fig-32:2862');
    expect(find.text('لا تملك صلاحية تصدير التقارير'), findsOneWidget);
    expect(screen(36), findsNothing);
    expect(sent, isEmpty);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('where files cannot be saved, staff with the permission are told it is the device', (tester) async {
    await open(tester, canSave: false);
    await tapKey(tester, 'control-22-fig-32:2862');
    expect(find.text('تصدير التقارير غير متاح على هذا الجهاز أو الاتصال'), findsOneWidget);
    expect(find.text('لا تملك صلاحية تصدير التقارير'), findsNothing);
    expect(sent.where((r) => r.url.path == '/api/v1/reports/exports'), isEmpty);
    await tester.pumpWidget(const SizedBox());
  });
}
