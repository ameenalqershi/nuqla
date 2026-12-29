import 'dart:async';
import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/authentication/application/auth_controller.dart';
import 'package:nuqla_app/src/authentication/domain/session_repository.dart';
import 'package:nuqla_app/src/network/last_answers.dart';
import 'package:nuqla_app/src/notifications/presentation/notice_watch.dart';
import 'package:nuqla_app/src/shell/app_foreground.dart';
import 'package:nuqla_app/src/shell/quiet_refresh.dart';
import 'package:nuqla_app/src/shell/screen_shell.dart';
import 'package:nuqla_app/src/shell/session_gate.dart';

final _session = Session(accessToken: 'token', refreshToken: 'refresh', expiresAt: DateTime.utc(2030),
    actorId: '11111111-1111-4111-8111-111111111111', role: 'control', permissions: const []);

final class _Sessions implements SessionRepository {
  final _changes = StreamController<Session?>.broadcast(sync: true);
  @override
  Stream<Session?> get changes => _changes.stream;
  @override
  Future<Session?> restore() async => _session;
  @override
  dynamic noSuchMethod(Invocation invocation) => throw UnimplementedError();
}

const _every = Duration(seconds: 20);

/// One open page that reads itself, with everything the running app gives it.
final class _Page {
  _Page(this.tester);

  final WidgetTester tester;
  final auth = AuthController(_Sessions());
  final foreground = AppForeground(watched: true);
  late final ScreenShell shell;
  late final QuietRefresh refresh;
  late BuildContext context;
  int drawn = 0, reads = 0;
  String shown = 'old', stored = 'old';
  Completer<void>? answer;

  Future<void> _read() async {
    reads++;
    shown = 'loading';
    shell.redraw();
    await answer?.future;
    shown = stored;
    shell.redraw();
  }

  Future<void> open() async {
    await auth.restore();
    shell = ScreenShell(role: 'control', auth: auth, redraw: () => drawn++);
    refresh = QuietRefresh(shell, foreground, interval: _every, reads: (_, _) => [_read()]);
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: Builder(builder: (c) {
      context = c;
      return const TextField();
    }))));
    refresh.front(context, 3);
    addTearDown(() {
      refresh.dispose();
      foreground.dispose();
      shell.disposed = true;
      auth.dispose();
    });
  }
}

void main() {
  testWidgets('an open page is read again by itself, and drawn once, when all of it arrived', (tester) async {
    final page = _Page(tester)..answer = Completer<void>();
    await page.open();
    page.stored = 'new';
    await tester.pump(_every);
    expect(page.reads, 1);
    expect(page.drawn, 0, reason: 'the loading step was drawn');
    page.answer!.complete();
    await tester.pump();
    expect((page.drawn, page.shown), (1, 'new'));
    // It goes on for as long as the page is open.
    await tester.pump(_every);
    expect(page.reads, 2);
    page.refresh.dispose();
  });

  testWidgets('typing and a press come before a refresh', (tester) async {
    final page = _Page(tester);
    await page.open();
    await tester.tap(find.byType(TextField));
    await tester.pump();
    await tester.pump(_every);
    expect(page.reads, 0);
    FocusManager.instance.primaryFocus!.unfocus();
    await tester.pump();
    final press = Completer<bool>();
    final answered = page.shell.pressed(() => press.future);
    await tester.pump(_every);
    expect(page.reads, 0);
    press.complete(true);
    await answered;
    await tester.pump(_every);
    expect(page.reads, 1);
    page.refresh.dispose();
  });

  testWidgets('a press that opened a page and waits for it to close does not stop that page', (tester) async {
    final page = _Page(tester);
    await page.open();
    final closed = Completer<bool>();
    unawaited(page.shell.pressed(() {
      page.refresh.front(page.context, 4);
      return closed.future;
    }));
    await tester.pump(_every);
    expect(page.reads, 1);
    closed.complete(true);
    page.refresh.dispose();
  });

  testWidgets('nothing is read behind another app, and the page is read soon after the return', (tester) async {
    final page = _Page(tester);
    await page.open();
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    await tester.pump(_every * 3);
    expect(page.reads, 0);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pump(const Duration(seconds: 1));
    expect(page.reads, 1);
    page.refresh.dispose();
  });

  group('the last answers', () {
    final list = Uri.parse('https://api.test/v1/list');
    test('a refresh keeps what was read when the network fails; a read that a person asked for fails openly', () async {
      var failure = 0;
      final client = LastAnswers(MockClient((r) async => switch (failure) {
        0 => http.Response('{"n":1}', 200, headers: {'content-type': 'application/json'}),
        1 => http.Response('{}', 503),
        2 => throw http.ClientException('no network'),
        _ => http.Response('{}', 404),
      }));
      Future<http.Response> quiet() => LastAnswers.quietly(() => client.get(list));
      expect((await client.get(list)).body, '{"n":1}');
      for (failure = 1; failure < 3; failure++) {
        expect((await quiet()).body, '{"n":1}');
      }
      failure = 1;
      expect((await client.get(list)).statusCode, 503);
      failure = 2;
      await expectLater(client.get(list), throwsA(isA<http.ClientException>()));
      // What the server says is gone is gone, also for a refresh.
      failure = 3;
      expect((await quiet()).statusCode, 404);
      // Another person never sees it.
      client.forget();
      failure = 1;
      expect((await quiet()).statusCode, 503);
    });

    test('a change is never answered from what was kept', () async {
      var down = false;
      final client = LastAnswers(MockClient((r) async => down
          ? http.Response('{}', 503) : http.Response('{}', 200, headers: {'content-type': 'application/json'})));
      await client.get(list);
      down = true;
      expect((await LastAnswers.quietly(() => client.post(list))).statusCode, 503);
    });
  });

  testWidgets('a new notice is said once, an old one never, and new rights are fetched', (tester) async {
    final page = _Page(tester);
    await page.open();
    page.refresh.dispose();
    final notices = <Map<String, Object?>>[];
    void arrives(int minute, String title, {String kind = 'support'}) => notices.insert(0, {
      'id': '00000000-0000-4000-8000-0000000000${10 + minute}', 'kind': kind, 'title': title, 'body': 'النص',
      'createdAt': DateTime.utc(2026, 12, 28, 9, minute).toIso8601String(),
    });
    var access = 0;
    final api = NuqlaClient(baseUri: Uri.parse('https://api.test'), accessToken: () async => 'token', transport: MockClient((r) async => http.Response.bytes(
        utf8.encode(jsonEncode({'items': notices})), 200, headers: {'content-type': 'application/json'})));
    final gate = SessionGate(page.shell);
    final watch = NoticeWatch(page.shell, (_) => api, gate, inbox: 60, journey: const {33}, onAccess: () async => access++);
    gate.start();
    Future<void> look(int screen) async {
      ScaffoldMessenger.of(page.context).clearSnackBars();
      await watch.refresh(page.context, screen);
      await tester.pump();
    }

    arrives(1, 'قديم');
    // The first page looks at once, so nothing that arrives after it is taken for old.
    page.shell.refreshEvery = const Duration(seconds: 20);
    watch.enter(page.context, 1);
    await tester.pump();
    expect(find.textContaining('قديم'), findsNothing);
    arrives(2, 'رد جديد');
    await look(1);
    // The page says something of its own at the same moment: the notice is still read first.
    page.shell.notice(page.context, 'حُفظ التغيير');
    await tester.pump();
    expect(find.text('رد جديد: النص'), findsOneWidget);
    await look(1);
    expect(find.text('رد جديد: النص'), findsNothing);
    // The journey shows its own steps, and the inbox its own rows.
    arrives(3, 'وصل الكابتن', kind: 'trip');
    await look(33);
    arrives(4, 'في الصندوق');
    await look(60);
    expect(find.byType(SnackBar), findsNothing);
    arrives(5, 'تغيّرت صلاحياتك', kind: 'access');
    await look(1);
    expect(access, 1);
    expect(find.textContaining('تغيّرت صلاحياتك'), findsOneWidget);

    // The news opens another page by itself while the notice is on its way: it is said there.
    ScaffoldMessenger.of(page.context).clearSnackBars();
    arrives(6, 'تم اعتماد حسابك');
    final late = watch.refresh(page.context, 1);
    unawaited(Navigator.of(page.context).pushReplacement(PageRouteBuilder<void>(pageBuilder: (_, _, _) => Scaffold(body: Builder(builder: (c) {
      watch.enter(c, 16);
      return const SizedBox();
    })))));
    await tester.pump();
    await late;
    await tester.pump();
    // Twice while the old page slides away under the new one.
    expect(find.text('تم اعتماد حسابك: النص'), findsWidgets);
  });
}
