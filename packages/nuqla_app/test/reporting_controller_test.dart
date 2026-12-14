import 'dart:async';
import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/reporting/application/reporting_controller.dart';

final now = DateTime.utc(2026, 12, 13);
const firstId = '11111111-1111-4111-8111-111111111111';
const secondId = '22222222-2222-4222-8222-222222222222';
const jobId = '33333333-3333-4333-8333-333333333333';
const cityId = '44444444-4444-4444-8444-444444444444';

Session admin({List<String> permissions = const [
  'adm-01.queryReport', 'adm-01.createExport', 'adm-01.getExport',
]}) => Session(
  accessToken: 'test-token', refreshToken: 'test-refresh', actorId: firstId,
  role: 'control', expiresAt: now.add(const Duration(hours: 1)), permissions: permissions,
);
ReportRequest selection({String kind = 'trips'}) => ReportRequest(
  kind: kind, from: now.subtract(const Duration(days: 1)), to: now, cityId: cityId,
);
ReportRow row(String id) => ReportRow(id: id, label: 'Row', metrics: []);
http.Response page(List<ReportRow> rows, [String? cursor]) => http.Response(
  jsonEncode(ReportRowPage(items: rows, nextCursor: cursor).toJson()), 200,
);
http.Response job(String status, {String id = jobId}) => http.Response(jsonEncode(
  ExportJob(id: id, status: status,
    downloadUrl: status == 'ready' ? 'https://api.test/private/report-exports/$id' : null,
    expiresAt: status == 'ready' ? now.add(const Duration(minutes: 5)) : null,
  ).toJson()), 200);

ReportingController makeController(MockClient client, Stream<Session?> sessions,
    {Session? initial, String Function()? key, DateTime Function()? clock, ReportArtifactTransport? artifactTransport}) {
  final controller = ReportingController(
    NuqlaClient(baseUri: Uri.parse('https://api.test'), transport: client,
      accessToken: () async => 'test-token'),
    sessionChanges: sessions, initialSession: initial ?? admin(), newKey: key,
    now: clock ?? () => now, artifactTransport: artifactTransport,
  );
  addTearDown(controller.dispose);
  return controller;
}

final class ArtifactClient extends http.BaseClient {
  ArtifactClient(this.handler);
  final Future<http.StreamedResponse> Function(http.BaseRequest) handler;
  @override
  Future<http.StreamedResponse> send(http.BaseRequest request) => handler(request);
}

Map<String, String> attachmentHeaders() => {
  'content-type': 'text/csv; charset=utf-8',
  'content-disposition': 'attachment; filename=report.csv',
  'cache-control': 'private, no-store',
  'x-content-type-options': 'nosniff',
};

void main() {
  test('generated query transport preserves filters and pages; cyclic cursor rejected', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    var calls = 0;
    final c = makeController(MockClient((r) async {
      expect(r.method, 'POST');
      expect(r.url.path, '/api/v1/reports/query');
      expect(r.headers['authorization'], 'Bearer test-token');
      expect(jsonDecode(r.body), selection().toJson());
      expect(r.url.queryParameters['limit'], '25');
      calls++;
      if (calls == 1) {
        expect(r.url.queryParameters['cursor'], isNull);
        return page([row(firstId)], 'cursor-one');
      }
      expect(r.url.queryParameters['cursor'], 'cursor-one');
      if (calls == 2) return page([row(secondId)], 'cursor-one');
      return page([row(secondId)]);
    }), sessions.stream);
    await c.load(selection());
    expect(c.rows.map((r) => r.id), [firstId]);
    expect(c.hasMore, isTrue);
    await c.nextPage();
    expect(c.queryError, isNotNull);
    expect(c.rows.map((r) => r.id), [firstId]);
    await c.retryQuery();
    expect(c.rows.map((r) => r.id), [firstId, secondId]);
    expect(c.hasMore, isFalse);
    expect(c.queryError, isNull);
  });

  test('new selection and session changes invalidate in-flight responses', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    final pending = <Completer<http.Response>>[];
    final c = makeController(MockClient((_) {
      final response = Completer<http.Response>();
      pending.add(response);
      return response.future;
    }), sessions.stream);
    final first = c.load(selection());
    await Future<void>.delayed(Duration.zero);
    final second = c.load(selection(kind: 'revenue'));
    await Future<void>.delayed(Duration.zero);
    pending[1].complete(page([]));
    await second;
    pending[0].complete(page([row(firstId)]));
    await first;
    expect(c.empty, isTrue);
    final third = c.load(selection());
    await Future<void>.delayed(Duration.zero);
    sessions.add(null);
    pending[2].complete(page([row(firstId)]));
    await third;
    expect(c.rows, isEmpty);
    expect(c.loaded, isFalse);
    expect(c.queryBusy, isFalse);
  });

  test('permissions are independent and denial on next page clears private data', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    var calls = 0;
    final c = makeController(MockClient((r) async {
      calls++;
      expect(r.url.path, '/api/v1/reports/query');
      return calls == 1 ? page([row(firstId)], 'next') : http.Response('', 403);
    }), sessions.stream, initial: admin(permissions: ['adm-01.queryReport']));
    await c.load(selection());
    await c.createExport('csv');
    expect(calls, 1);
    await c.nextPage();
    expect(c.rows, isEmpty);
    expect(c.queryError, isNotNull);
    sessions.add(admin(permissions: ['adm-01.createExport']));
    await c.load(selection());
    expect(calls, 2);
    expect(c.rows, isEmpty);
  });

  test('ambiguous export retry uses same key and exact filters; ready expires', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    var keys = 0;
    var creates = 0;
    var polls = 0;
    var clock = now;
    final c = makeController(MockClient((r) async {
      if (r.url.path == '/api/v1/reports/query') return page([]);
      if (r.url.path == '/api/v1/reports/exports') {
        expect(r.method, 'POST');
        expect(r.headers['idempotency-key'], 'test-export-key-0001');
        expect(jsonDecode(r.body), {...selection().toJson(), 'exportFormat': 'csv'});
        creates++;
        return creates == 1 ? http.Response('', 503) : job('queued');
      }
      expect(r.method, 'GET');
      expect(r.url.path, '/api/v1/reports/exports/$jobId');
      polls++;
      return polls == 1 ? job('ready') : http.Response('', 503);
    }), sessions.stream, key: () { keys++; return 'test-export-key-0001'; }, clock: () => clock);
    await c.load(selection());
    await c.createExport('csv');
    expect(c.canRetryExport, isTrue);
    await c.createExport('csv');
    expect(creates, 1);
    await c.retryExport();
    expect(keys, 1);
    expect(creates, 2);
    expect(c.exportStatus, 'queued');
    await c.refreshExport();
    expect(c.exportReady, isTrue);
    clock = now.add(const Duration(minutes: 5));
    expect(c.exportReady, isFalse);
    clock = now;
    await c.refreshExport();
    expect(c.exportReady, isFalse);
    expect(c.exportError, isNotNull);
    sessions.add(null);
    expect(c.exportId, isNull);
    expect(c.rows, isEmpty);
    expect(c.canRetryExport, isFalse);
  });

  test('late export response cannot survive logout', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    final pending = Completer<http.Response>();
    final c = makeController(MockClient((r) {
      if (r.url.path == '/api/v1/reports/query') return Future.value(page([]));
      return pending.future;
    }), sessions.stream, key: () => 'test-export-key-0001');
    await c.load(selection());
    final creating = c.createExport('csv');
    await Future<void>.delayed(Duration.zero);
    sessions.add(null);
    pending.complete(job('ready'));
    await creating;
    expect(c.exportId, isNull);
    expect(c.exportReady, isFalse);
    expect(c.exportBusy, isFalse);
  });
  test('generic and typed summaries have independent permissions and exact filters', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    var calls = 0;
    final c = makeController(MockClient((r) async {
      calls++;
      final body = jsonDecode(r.body) as Map<String, dynamic>;
      if (r.url.path == '/api/v1/reports/summary') {
        expect(body, selection().toJson());
        return http.Response(jsonEncode(ReportSummary(kind: 'trips',
          metrics: [], series: [], from: selection().from, to: selection().to).toJson()), 200);
      }
      expect(r.url.path, '/api/v1/reports/trips/summary');
      expect(body, ReportFilter(from: selection().from, to: selection().to, cityId: cityId).toJson());
      return http.Response(jsonEncode(const TripReportSummary(totalTrips: 2,
        completedTrips: 1, completedBasisPoints: 5000, cancelledTrips: 0,
        cancelledBasisPoints: 0, averagePickupSeconds: 30,
        averageFare: Money(minorUnits: 100, currency: 'YER')).toJson()), 200);
    }), sessions.stream, initial: admin(permissions: ['adm-01.getReportSummary','adm-01.getTripReport']));
    await c.load(selection());
    expect(calls, 0);
    await c.loadSummary();
    expect(c.summary?.kind, 'trips');
    await c.loadDetails();
    expect(c.tripSummary?.totalTrips, 2);
    expect(c.revenueSummary, isNull);
    expect(calls, 2);
    await c.load(ReportRequest(kind: 'trips', from: selection().from,
      to: selection().to, cityId: cityId, zoneId: secondId));
    await c.loadDetails();
    expect(calls, 2);
    expect(c.tripSummary, isNull);
    expect(c.detailError, isNotNull);
  });

  test('mismatched summary and late detail after session reset are never displayed', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    final pending = Completer<http.Response>();
    final c = makeController(MockClient((r) {
      if (r.url.path == '/api/v1/reports/summary') {
        return Future.value(http.Response(jsonEncode(ReportSummary(kind: 'revenue',
          metrics: [], series: [], from: selection().from, to: selection().to).toJson()), 200));
      }
      return pending.future;
    }), sessions.stream, initial: admin(permissions: ['adm-01.getReportSummary','adm-01.getTripReport']));
    await c.load(selection());
    await c.loadSummary();
    expect(c.summary, isNull);
    expect(c.summaryError, isNotNull);
    final reading = c.loadDetails();
    await Future<void>.delayed(Duration.zero);
    sessions.add(null);
    pending.complete(http.Response(jsonEncode(const TripReportSummary(totalTrips: 2,
      completedTrips: 1, completedBasisPoints: 5000, cancelledTrips: 0,
      cancelledBasisPoints: 0, averagePickupSeconds: 30,
      averageFare: Money(minorUnits: 100, currency: 'YER')).toJson()), 200));
    await reading;
    expect(c.tripSummary, isNull);
    expect(c.detailBusy, isFalse);
  });

  test('synchronous reset during notification does not send abandoned request', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    var calls = 0;
    final c = makeController(MockClient((r) async {
      calls++;
      return page([]);
    }), sessions.stream);
    void listener() {
      if (c.queryBusy) c.reset();
    }
    c.addListener(listener);
    await c.load(selection());
    c.removeListener(listener);
    expect(calls, 0);
    expect(c.queryBusy, isFalse);
    expect(c.rows, isEmpty);
  });

  test('overview permissions, exact analytics filters and dashboard transport', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    var calls = 0;
    final c = makeController(MockClient((r) async {
      calls++;
      expect(r.method, 'GET');
      if (r.url.path == '/api/v1/dashboard') {
        return http.Response(jsonEncode(OperationsDashboard(cityId: cityId, cityName: 'City',
          generatedAt: now, todayTrips: 2, tripChangeBasisPoints: 0,
          todayRevenue: const Money(minorUnits: 100, currency: 'YER'),
          revenueChangeBasisPoints: 0, availableCaptains: 1, pendingTrips: 1,
          openAlerts: 0, pendingCaptainReviews: 0, daily: []).toJson()), 200);
      }
      expect(r.url.path, '/api/v1/dashboard/analytics');
      expect(r.url.queryParameters['cityId'], cityId);
      expect(r.url.queryParameters['from'], selection().from.toIso8601String());
      expect(r.url.queryParameters['to'], now.toIso8601String());
      return http.Response(jsonEncode(const AnalyticsSummary(completionBasisPoints: 5000,
        completionChangeBasisPoints: 0, averageWaitSeconds: 20, waitChangeSeconds: 0,
        cancellationBasisPoints: 0, cancellationChangeBasisPoints: 0,
        satisfactionRating: 4, daily: []).toJson()), 200);
    }), sessions.stream, initial: admin(permissions: ['adm-01.getDashboard','adm-01.getAnalyticsSummary']));
    await c.loadDashboard();
    expect(c.dashboard?.todayTrips, 2);
    await c.loadAnalytics(cityId: cityId, from: selection().from);
    expect(calls, 1);
    expect(c.overviewError('getAnalyticsSummary'), isNotNull);
    await c.loadAnalytics(cityId: cityId, from: selection().from, to: now);
    expect(c.analytics?.completionBasisPoints, 5000);
    await c.loadForecast(cityId: cityId);
    await c.loadEvents();
    expect(calls, 2);
    expect(c.forecast, isNull);
    expect(c.eventsError, isNotNull);
  });

  test('forecast rejects wrong city and stale overlapping response', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    final pending = <Completer<http.Response>>[];
    http.Response forecastFor(String city) => http.Response(jsonEncode(DemandForecast(
      cityId: city, zones: [], recommendedCaptainCount: 0, generatedAt: now,
      forecastZones: [], historicalDaily: []).toJson()), 200);
    final c = makeController(MockClient((r) {
      expect(r.url.path, '/api/v1/demand-forecast');
      final result = Completer<http.Response>();
      pending.add(result);
      return result.future;
    }), sessions.stream, initial: admin(permissions: ['adm-01.getDemandForecast']));
    final a = c.loadForecast(cityId: firstId);
    await Future<void>.delayed(Duration.zero);
    final b = c.loadForecast(cityId: cityId);
    await Future<void>.delayed(Duration.zero);
    pending[1].complete(forecastFor(firstId));
    await b;
    expect(c.forecast, isNull);
    expect(c.overviewError('getDemandForecast'), isNotNull);
    pending[0].complete(forecastFor(firstId));
    await a;
    expect(c.forecast, isNull);
    final reading = c.loadForecast(cityId: cityId);
    await Future<void>.delayed(Duration.zero);
    pending[2].complete(forecastFor(cityId));
    await reading;
    expect(c.forecast?.cityId, cityId);
    sessions.add(null);
    expect(c.forecast, isNull);
  });

  test('events reject duplicate or backward sequences, then clear on denial', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    var calls = 0;
    LiveEvent event(String id, int seq) => LiveEvent(eventId: id, sequence: seq,
      occurredAt: now, typeValue: 'trip.status.changed', resourceId: cityId, version: 1);
    http.Response eventsPage(List<LiveEvent> items, String? cursor) => http.Response(
      jsonEncode(LiveEventPage(items: items, nextCursor: cursor).toJson()), 200);
    final c = makeController(MockClient((r) async {
      expect(r.url.path, '/api/v1/events');
      calls++;
      if (calls == 1) return eventsPage([event(firstId, 1)], 'next');
      expect(r.url.queryParameters['cursor'], 'next');
      if (calls == 2) return eventsPage([event(secondId, 1)], null);
      if (calls == 3) return eventsPage([event(secondId, 2)], 'next');
      return http.Response('', 403);
    }), sessions.stream, initial: admin(permissions: ['adm-01.listEvents']));
    await c.loadEvents();
    expect(c.events.single.sequence, 1);
    await c.nextEventsPage();
    expect(c.events.length, 1);
    expect(c.eventsError, isNotNull);
    await c.nextEventsPage();
    expect(c.events.length, 1);
    await c.nextEventsPage();
    expect(c.events, isEmpty);
    expect(c.eventsLoaded, isFalse);
    expect(c.eventsError, isNotNull);
  });

  test('private download requires explicit approved origin and no redirect', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    var calls = 0;
    final body = utf8.encode('id,label\n1,report\n');
    final transport = ArtifactClient((request) async {
      calls++;
      expect(request.method, 'GET');
      expect(request.url.toString(), 'https://api.test/private/report-exports/$jobId');
      expect(request.followRedirects, isFalse);
      expect(request.headers['Authorization'], 'Bearer test-token');
      expect(request.headers['Accept'], 'text/csv');
      if (calls == 2) {
        return http.StreamedResponse(const Stream<List<int>>.empty(), 302,
          headers: {'location': 'https://other.test/private'});
      }
      return http.StreamedResponse(Stream.value(body), 200,
        headers: attachmentHeaders(), contentLength: body.length);
    });
    final c = makeController(MockClient((r) async =>
      r.url.path == '/api/v1/reports/query' ? page([]) : job('ready')), sessions.stream,
      key: () => 'test-export-key-0001',
      artifactTransport: ReportArtifactTransport(origin: Uri.parse('https://api.test'), transport: transport));
    await c.load(selection());
    await c.createExport('csv');
    final result = await c.downloadExport();
    expect(result?.bytes, body);
    expect(result?.fileName, 'report-${jobId.replaceAll('-', '')}.csv');
    expect(calls, 1);
    expect(await c.downloadExport(), isNull);
    expect(calls, 2);
    expect(c.exportReady, isFalse);
    expect(c.exportError, isNotNull);
  });

  test('foreign locator rejected before sending credentials', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    var calls = 0;
    final c = makeController(MockClient((r) async {
      if (r.url.path == '/api/v1/reports/query') return page([]);
      return http.Response(jsonEncode(ExportJob(id: jobId, status: 'ready',
        downloadUrl: 'https://other.test/private/report-exports/$jobId',
        expiresAt: now.add(const Duration(minutes: 5))).toJson()), 200);
    }), sessions.stream, key: () => 'test-export-key-0001',
      artifactTransport: ReportArtifactTransport(origin: Uri.parse('https://api.test'),
        transport: ArtifactClient((_) async {
          calls++;
          throw StateError('Must not send');
        })));
    await c.load(selection());
    await c.createExport('csv');
    expect(await c.downloadExport(), isNull);
    expect(calls, 0);
    expect(c.exportReady, isFalse);
    expect(() => ReportArtifactTransport(origin: Uri.parse('http://api.test'),
      transport: ArtifactClient((_) async => throw StateError('must not send'))), throwsArgumentError);
  });

  test('oversized attachment and session reset cannot return file bytes', () async {
    final sessions = StreamController<Session?>.broadcast(sync: true);
    addTearDown(sessions.close);
    final stream = StreamController<List<int>>();
    addTearDown(stream.close);
    var calls = 0;
    final c = makeController(MockClient((r) async =>
      r.url.path == '/api/v1/reports/query' ? page([]) : job('ready')), sessions.stream,
      key: () => 'test-export-key-0001',
      artifactTransport: ReportArtifactTransport(origin: Uri.parse('https://api.test'),
        transport: ArtifactClient((_) async {
          calls++;
          if (calls == 1) return http.StreamedResponse(const Stream<List<int>>.empty(),
            200, headers: attachmentHeaders(), contentLength: ReportArtifactTransport.maxBytes + 1);
          return http.StreamedResponse(stream.stream, 200, headers: attachmentHeaders());
        })));
    await c.load(selection());
    await c.createExport('csv');
    expect(await c.downloadExport(), isNull);
    expect(c.exportReady, isFalse);
    await c.refreshExport();
    final pending = c.downloadExport();
    await Future<void>.delayed(Duration.zero);
    sessions.add(null);
    stream.add([1, 2, 3]);
    expect(await pending, isNull);
    expect(c.downloadBusy, isFalse);
    expect(c.exportId, isNull);
  });

  test('suspend rejects queued session events, direct binding and late report or export results', () async {
    final sessions = StreamController<Session?>.broadcast();
    addTearDown(sessions.close);
    final delayed = Completer<http.Response>();
    var queryCalls = 0;
    var exportCalls = 0;
    final c = makeController(MockClient((r) async {
      if (r.url.path == '/api/v1/reports/query') {
        queryCalls++;
        return page([row(firstId)]);
      }
      exportCalls++;
      return delayed.future;
    }), sessions.stream, key: () => 'test-export-key-0001');
    await c.load(selection());
    expect(c.rows.single.id, firstId);
    final export = c.createExport('csv');
    await Future<void>.delayed(Duration.zero);
    expect(exportCalls, 1);
    sessions.add(admin());
    c.suspendSession();
    c.bindSession(admin());
    await Future<void>.delayed(Duration.zero);
    expect(c.rows, isEmpty);
    expect(c.exportId, isNull);
    expect(c.exportReady, isFalse);
    await c.load(selection());
    await c.createExport('csv');
    expect(queryCalls, 1);
    expect(exportCalls, 1);
    // Only the completed authoritative session can reopen; no old grants.
    c.resumeSession(admin(permissions: ['adm-01.queryReport']));
    delayed.complete(job('ready'));
    await export;
    expect(c.exportId, isNull);
    expect(c.exportReady, isFalse);
    expect(c.rows, isEmpty);
    await c.load(selection());
    expect(queryCalls, 2);
    expect(c.rows.single.id, firstId);
    await c.createExport('csv');
    expect(exportCalls, 1);
  });

}
