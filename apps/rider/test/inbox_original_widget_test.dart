import 'dart:async';
import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/notifications/application/notice_inbox_controller.dart';
import 'package:nuqla_app/src/notifications/presentation/notice_inbox_slots.dart';
import 'package:nuqla_core/nuqla_core.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';

const role = 'rider';
const screen = 58;
const firstAction = 'rider-58-fig-32:2614';
const emptyAction = 'rider-58-fig-32:2618';
const noticeId = '11111111-1111-4111-8111-111111111111';
final now = DateTime.utc(2026, 12, 14, 1, 2);

// Qualification-only adapter: exercises the actual Figma widgets, hit
// targets, navigation registry, generated HTTP client and owned controller.
// Does not stand in for acceptance of the shared production runtime.
final class _InboxQualificationRuntime extends DesignRuntime {
  _InboxQualificationRuntime(this.controller)
      : slots = NoticeInboxSlots(controller, role: role) {
    controller.addListener(notifyListeners);
  }
  final NoticeInboxController controller;
  final NoticeInboxSlots slots;

  @override
  Widget value(String key, Text original) {
    final text = slots.textFor(key);
    if (text == null) return original;
    return Text(text, style: original.style,
      textDirection: original.textDirection, textAlign: original.textAlign,
      textHeightBehavior: original.textHeightBehavior,
      maxLines: 1, overflow: TextOverflow.ellipsis);
  }

  @override
  void enter(BuildContext context, int number) {
    if (number == screen) unawaited(controller.load());
  }

  @override
  List<ScreenAction> actions(ScreenSpec spec) => slots.actionsFor(spec);

  @override
  Future<bool> activate(BuildContext context, int number, ScreenAction action) async {
    if (number != screen || !slots.handlesAction(action.id)) return false;
    final selected = slots.noticeForAction(action.id);
    if (selected != null) await controller.markRead(selected.id);
    // Always intercept known card slots, including empty/unavailable rows.
    return true;
  }

  @override
  void dispose() {
    controller.removeListener(notifyListeners);
    super.dispose();
  }
}

Future<void> until(WidgetTester tester, bool Function() ready) async {
  for (var i = 0; i < 50; i++) {
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
    await tester.pump(const Duration(milliseconds: 20));
    if (ready()) return;
  }
  fail('Inbox widget did not reach the expected state');
}

final class _Vault implements SessionVault {
  _Vault(this.value);
  Session? value;
  @override
  Future<Session?> read() async => value;
  @override
  Future<void> write(Session session) async { value = session; }
  @override
  Future<void> clear() async { value = null; }
}

void main() {
  testWidgets('original rider inbox renders actual notices and intercepts empty card targets',
    (tester) async {
      await tester.binding.setSurfaceSize(const Size(390, 844));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      final events = StreamController<Session?>.broadcast();
      final calls = <String>[];
      var read = false;
      final session = Session(accessToken: 'test-access-token',
        refreshToken: 'test-refresh-token', expiresAt: now.add(const Duration(minutes: 15)),
        actorId: noticeId, role: role, permissions: const []);
      final c = NoticeInboxController(
        NuqlaClient(baseUri: Uri.parse('https://api.test'),
          accessToken: () async => session.accessToken,
          transport: MockClient((r) async {
            calls.add('${r.method} ${r.url.path}');
            expect(r.headers['authorization'], 'Bearer test-access-token');
            if (r.method == 'POST') {
              expect(r.url.path, '/api/v1/notifications/$noticeId/read');
              read = true;
              return http.Response('', 204);
            }
            expect(r.url.path, '/api/v1/notifications');
            return http.Response(jsonEncode(NoticePage(items: [Notice(
              id: noticeId, title: 'إشعار فعلي من الخادم',
              body: 'تفاصيل حقيقية', kind: 'support', createdAt: now,
              readAt: read ? now.add(const Duration(seconds: 1)) : null,
            )]).toJson()), 200, headers: {'content-type': 'application/json; charset=utf-8'});
          })),
        initialSession: session, sessionChanges: events.stream);
      final runtime = _InboxQualificationRuntime(c);
      addTearDown(events.close);
      addTearDown(c.dispose);
      addTearDown(runtime.dispose);
      await tester.runAsync(() async {
        await tester.pumpWidget(NuqlaNavigationApp(role: role,
          screens: nuqlaScreens, start: screen, initialScreen: screen,
          runtime: runtime));
        await Future<void>.delayed(const Duration(milliseconds: 100));
      });
      await tester.pump();
      await until(tester, () => !c.busy && (c.loaded || c.error != null));
      expect(c.error, isNull, reason: 'Generated client must decode the UTF-8 response');
      expect(c.items.single.title, 'إشعار فعلي من الخادم');
      await until(tester, () => find.text('إشعار فعلي من الخادم').evaluate().isNotEmpty);
      expect(find.text('رحلتك مكتملة'), findsNothing);
      expect(find.byKey(ValueKey('screen-$screen')), findsOneWidget);
      // Missing cards have no tap or screen-reader target. Even an old
      // action callback is consumed rather than falling through to preview.
      expect(find.byKey(const ValueKey(emptyAction)), findsNothing);
      final actualTarget = find.byKey(const ValueKey(firstAction));
      expect(find.ancestor(of: actualTarget, matching: find.byWidgetPredicate(
        (w) => w is Semantics && w.properties.label == 'إشعار فعلي من الخادم',
      )), findsOneWidget);
      final projected = runtime.actions(nuqlaScreens[screen]!)
          .singleWhere((a) => a.id == firstAction);
      expect(projected.target, isNull);
      expect(projected.notice, isNull);
      expect(projected.selection, isNull);
      final oldEmpty = nuqlaScreens[screen]!.actions
          .singleWhere((a) => a.id == emptyAction);
      expect(await runtime.activate(tester.element(actualTarget), screen, oldEmpty), isTrue);
      expect(calls.length, 1);
      expect(find.byKey(ValueKey('screen-$screen')), findsOneWidget);
      await tester.runAsync(() async {
        await tester.tap(find.byKey(const ValueKey(firstAction)));
        await tester.pump();
        await Future<void>.delayed(const Duration(milliseconds: 100));
      });
      await until(tester, () => c.items.isNotEmpty && c.items.single.readAt != null);
      expect(calls, ['GET /api/v1/notifications',
        'POST /api/v1/notifications/$noticeId/read',
        'GET /api/v1/notifications']);
      expect(find.byKey(ValueKey('screen-$screen')), findsOneWidget);
      c.suspendSession();
      await tester.pump();
      expect(find.text('إشعار فعلي من الخادم'), findsNothing);
      expect(find.text('الإشعارات غير متاحة'), findsOneWidget);
      expect(find.byKey(const ValueKey(firstAction)), findsNothing);
      final oldFirst = nuqlaScreens[screen]!.actions
          .singleWhere((a) => a.id == firstAction);
      expect(await runtime.activate(
        tester.element(find.byKey(ValueKey('screen-$screen'))), screen, oldFirst), isTrue);
      expect(calls.length, 3);
      expect(find.byKey(ValueKey('screen-$screen')), findsOneWidget);
      await tester.pumpWidget(const SizedBox());
    });
  testWidgets('production original inbox reads, acknowledges the actual ID, and clears on logout', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final session = Session(accessToken: 'live-session-token', refreshToken: 'live-refresh-token',
      expiresAt: DateTime.now().toUtc().add(const Duration(hours: 1)),
      actorId: noticeId, role: role, permissions: const []);
    final calls = <String>[];
    final readDone = Completer<void>();
    var read = false;
    final deps = AppDependencies(role: role, baseUri: Uri.parse('https://api.test'),
      vault: _Vault(session), transport: MockClient((r) async {
        calls.add('${r.method} ${r.url.path}');
        expect(r.headers['authorization'], 'Bearer live-session-token');
        if (r.url.path == '/api/v1/auth/logout') return http.Response('', 204);
        if (r.method == 'POST') {
          expect(r.url.path, '/api/v1/notifications/$noticeId/read');
          read = true;
          return http.Response('', 204);
        }
        expect(r.url.path, '/api/v1/notifications');
        if (read && !readDone.isCompleted) readDone.complete();
        return http.Response(jsonEncode(NoticePage(items: [Notice(id: noticeId,
          title: 'إشعار من مسار التشغيل', body: read ? 'تمت القراءة' : 'تفاصيل فعلية',
          kind: 'support', createdAt: now,
          readAt: read ? now.add(const Duration(seconds: 1)) : null)]).toJson()), 200,
          headers: {'content-type': 'application/json; charset=utf-8'});
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: role, screens: nuqlaScreens,
      start: 1, home: screen, dependencies: deps));
    await until(tester, () => find.text('إشعار من مسار التشغيل').evaluate().isNotEmpty);
    expect(find.byKey(ValueKey('screen-$screen')), findsOneWidget);
    expect(find.byKey(const ValueKey(emptyAction)), findsNothing);
    expect(calls, ['GET /api/v1/notifications']);
    // R58 has an unread indicator and a timestamp, not a notice body slot.
    expect(find.text('•'), findsOneWidget);
    await tester.pumpAndSettle();
    await tester.runAsync(() async {
      await tester.tap(find.byKey(const ValueKey(firstAction)));
      await tester.pump();
      await Future<void>.delayed(const Duration(milliseconds: 80));
    });
    await until(tester, () => readDone.isCompleted &&
      find.text('إشعار من مسار التشغيل').evaluate().isNotEmpty &&
      find.text('•').evaluate().isEmpty);
    expect(find.text('•'), findsNothing);
    expect(readDone.isCompleted, isTrue);
    expect(calls, ['GET /api/v1/notifications', 'POST /api/v1/notifications/$noticeId/read',
      'GET /api/v1/notifications']);
    expect(find.byKey(ValueKey('screen-$screen')), findsOneWidget);
    await tester.runAsync(() async { await deps.auth.logout(); });
    await tester.pumpAndSettle();
    expect(find.text('إشعار من مسار التشغيل'), findsNothing);
    expect(find.byKey(const ValueKey(firstAction)), findsNothing);
    expect(calls.last, 'POST /api/v1/auth/logout');
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });

}
