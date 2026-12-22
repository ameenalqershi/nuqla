import 'dart:async';
import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/shared/yemen_time.dart';
import 'package:nuqla_app/src/notifications/application/notice_inbox_controller.dart';
import 'package:nuqla_app/src/notifications/presentation/notice_inbox_slots.dart';

final now = DateTime.utc(2026, 12, 14, 1, 2);
const ids = [
  '11111111-1111-4111-8111-111111111111',
  '22222222-2222-4222-8222-222222222222',
  '33333333-3333-4333-8333-333333333333',
  '44444444-4444-4444-8444-444444444444',
];
Session session(String role) => Session(accessToken: 'test-access-token',
  refreshToken: 'test-refresh-token', expiresAt: now.add(const Duration(minutes: 15)),
  actorId: ids[0], role: role, permissions: const []);
Notice notice(int i, {bool read = false}) => Notice(id: ids[i],
  title: 'Actual title $i', body: 'Actual body $i', kind: 'support',
  createdAt: now, readAt: read ? now.add(const Duration(seconds: 1)) : null);
http.Response page(List<Notice> rows) =>
  http.Response(jsonEncode(NoticePage(items: rows).toJson()), 200);

NoticeInboxController setup(MockClient client, String role) {
  final events = StreamController<Session?>.broadcast();
  final c = NoticeInboxController(NuqlaClient(baseUri: Uri.parse('https://api.test'),
    transport: client, accessToken: () async => 'test-access-token'),
    sessionChanges: events.stream, initialSession: session(role));
  addTearDown(events.close);
  addTearDown(c.dispose);
  return c;
}

void main() {
  test('R58 uses typed values and actual ID, not sample destination or clock', () async {
    final c = setup(MockClient((_) async =>
      page([notice(0), notice(1, read: true), notice(2), notice(3)])), 'rider');
    final slots = NoticeInboxSlots(c, role: 'rider');
    expect(slots.textFor('inbox-rider-1-title'), '');
    await c.load();
    expect(slots.textFor('inbox-rider-1-title'), 'Actual title 0');
    expect(slots.textFor('inbox-rider-1-time'), auditTime(now));
    expect(slots.textFor('inbox-rider-1-unread'), '•');
    expect(slots.textFor('inbox-rider-2-body'), 'Actual body 1');
    expect(slots.textFor('inbox-rider-2-unread'), '');
    const action = 'rider-58-fig-32:2614';
    expect(slots.handlesAction(action), isTrue);
    expect(slots.noticeForAction(action)!.id, ids[0]);
    expect(slots.noticeForAction(action, offset: 3)!.id, ids[3]);
    expect(slots.textFor('inbox-rider-1-title', offset: 3), 'Actual title 3');
    expect(slots.textFor('inbox-rider-2-title', offset: 3), '');
    expect(slots.noticeForAction(action, offset: 1), isNull);
    expect(slots.noticeForAction('rider-58-fig-32:2666'), isNull);
    expect(slots.textFor('unrelated'), isNull);
  });

  test('C19 clears missing rows and denies actions after session transition', () async {
    final c = setup(MockClient((_) async => page([notice(0)])), 'captain');
    final slots = NoticeInboxSlots(c, role: 'captain');
    await c.load();
    expect(slots.textFor('inbox-captain-1-body'), 'Actual body 0');
    expect(slots.textFor('inbox-captain-3-title'), '');
    const firstAction = 'captain-19-local-1-51-20-115';
    const secondAction = 'captain-19-local-2-16-20-191';
    expect(slots.noticeForAction(firstAction)!.id, ids[0]);
    expect(slots.handlesAction(secondAction), isTrue);
    expect(slots.noticeForAction(secondAction), isNull);
    c.suspendSession();
    expect(slots.textFor('inbox-captain-1-title'), 'الإشعارات غير متاحة');
    expect(slots.textFor('inbox-captain-1-body'), '');
    expect(slots.noticeForAction(firstAction), isNull);
  });

  test('loading, successful empty and failed refresh do not show fixture notices', () async {
    final pending = Completer<http.Response>();
    var calls = 0;
    final c = setup(MockClient((_) {
      calls++;
      return calls == 1 ? pending.future :
        Future.value(http.Response('offline', 503));
    }), 'rider');
    final slots = NoticeInboxSlots(c, role: 'rider');
    final load = c.load();
    expect(slots.textFor('inbox-rider-1-title'), 'جارٍ التحميل');
    expect(slots.noticeForAction('rider-58-fig-32:2614'), isNull);
    pending.complete(page([]));
    await load;
    expect(slots.textFor('inbox-rider-1-title'), 'لا توجد إشعارات');
    expect(slots.textFor('inbox-rider-2-body'), '');
    await c.load();
    expect(slots.textFor('inbox-rider-1-title'), 'تعذر تحميل الإشعارات');
    expect(slots.textFor('inbox-rider-3-title'), '');
    expect(slots.noticeForAction('rider-58-fig-32:2618'), isNull);
  });
}
