import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/authentication/application/auth_controller.dart';
import 'package:nuqla_app/src/authentication/domain/session_repository.dart';
import 'package:nuqla_app/src/finance/settlement_desk.dart';
import 'package:nuqla_app/src/payments/money_desk.dart';

import 'support/money_server.dart';
import 'support/trip_server.dart' show uuid;

/// The real money desks of the three apps, each bound to its own session as the
/// apps bind them, against one server that keeps every balance. The tests check
/// what moved on the server, not only what the screen shows.

final class _Sessions implements SessionRepository {
  _Sessions(this.current);
  Session? current;
  final _changes = StreamController<Session?>.broadcast(sync: true);
  @override
  Stream<Session?> get changes => _changes.stream;
  @override
  Future<Session?> restore() async => current;
  @override
  Future<void> logout() async { current = null; _changes.add(null); }
  @override
  Future<String?> accessToken() async => current?.accessToken;
  @override
  Future<OtpChallenge> requestOtp(String phone) => throw UnimplementedError();
  @override
  Future<Session> verifyOtp(String challengeId, String code) => throw UnimplementedError();
  @override
  Future<Session> adminLogin(String email, String password, String otpCode) => throw UnimplementedError();
}

const _staffPermissions = ['fin-01.listSettlements', 'fin-01.getSettlement', 'fin-01.requestSettlementApproval',
  'id-02.decideApproval', 'fin-01.decideSettlement'];

Future<AuthController> _signedIn(String token, String role, {List<String> permissions = const []}) async {
  final auth = AuthController(_Sessions(Session(accessToken: token, refreshToken: 'refresh-$token',
      expiresAt: DateTime.now().toUtc().add(const Duration(minutes: 15)), actorId: MoneyServer.tokens[token]!,
      role: role, permissions: permissions)));
  await auth.restore();
  addTearDown(auth.dispose);
  return auth;
}

Future<RiderMoney> _rider(MoneyServer server, [String token = 'rider-token']) async {
  final desk = RiderMoney(await _signedIn(token, 'rider'), (s) => server.clientFor(s.accessToken));
  addTearDown(desk.dispose);
  expect(await desk.load(), isTrue, reason: desk.error);
  return desk;
}

Future<CaptainMoney> _captain(MoneyServer server) async {
  final desk = CaptainMoney(await _signedIn('captain-token', 'captain'), (s) => server.clientFor(s.accessToken));
  addTearDown(desk.dispose);
  expect(await desk.load(), isTrue, reason: desk.error);
  return desk;
}

Future<SettlementDesk> _settlements(MoneyServer server, String token, String role, {List<String> permissions = const []}) async {
  final desk = SettlementDesk(await _signedIn(token, role, permissions: permissions), (s) => server.clientFor(s.accessToken));
  addTearDown(desk.dispose);
  return desk;
}

/// Asks the server about the payment until its answer is final, as screen 23 does.
Future<void> _untilFinal(RiderMoney desk) async {
  for (var i = 0; i < 10 && desk.payment?.status == 'pending'; i++) {
    expect(await desk.refresh(), isTrue, reason: desk.error);
  }
}

Future<void> _topUp(MoneyServer server, RiderMoney desk, int amount) async {
  expect(await desk.ask(yer(amount)), isTrue, reason: desk.error);
  expect(await desk.topUp(), isTrue, reason: desk.error);
  await _untilFinal(desk);
  expect(desk.payment!.status, 'succeeded');
  expect(await desk.load(), isTrue);
}

void main() {
  group('rider wallet', () {
    test('a top-up is credited only when the provider says so, and exactly once', () async {
      final server = MoneyServer();
      final desk = await _rider(server);
      expect(desk.provider!.id, providerId, reason: 'a switched-off provider is never chosen');
      expect(desk.balance!.minorUnits, 0);
      expect(desk.sandbox, isTrue, reason: 'trial money is labelled as such');

      expect(await desk.ask(yer(10000)), isTrue, reason: desk.error);
      expect(desk.quote!.total.minorUnits, 10000);
      expect(await desk.topUp(), isTrue, reason: desk.error);
      expect(desk.payment!.status, 'pending');
      expect(desk.quote, isNull, reason: 'a quote is paid once');
      expect(server.available[riderId], 0, reason: 'nothing is credited before the provider answers');

      await _untilFinal(desk);
      expect(desk.payment!.status, 'succeeded');
      expect(server.available[riderId], 10000);
      expect(await desk.refresh(), isTrue);
      expect(server.available[riderId], 10000, reason: 'asking again never credits again');
      expect(await desk.load(), isTrue);
      expect(desk.balance!.minorUnits, 10000);
    });

    test('a refused top-up credits nothing', () async {
      final server = MoneyServer()..providerAnswer = 'failed';
      final desk = await _rider(server);
      await desk.ask(yer(10000));
      await desk.topUp();
      await _untilFinal(desk);
      expect(desk.payment!.status, 'failed');
      expect(desk.payment!.failureCode, isNotNull);
      expect(server.available[riderId], 0);
    });

    test('the screen keeps asking on its own until the answer is final', () async {
      final server = MoneyServer();
      final desk = await _rider(server);
      await desk.ask(yer(3000));
      await desk.topUp();
      final done = Completer<void>();
      desk.watch(const Duration(milliseconds: 5), done.complete);
      await done.future.timeout(const Duration(seconds: 5));
      expect(desk.payment!.status, 'succeeded');
      expect(server.available[riderId], 3000);
    });

    test('a lost top-up reply is sent again as the same request, so one payment is made', () async {
      final server = MoneyServer();
      final desk = await _rider(server);
      await desk.ask(yer(10000));
      server.loseReply.add('/wallet/top-ups');
      expect(await desk.topUp(), isFalse);
      expect(desk.error, isNotNull);
      expect(desk.quote, isNotNull, reason: 'the reviewed quote stays until its outcome is known');
      expect(await desk.topUp(), isTrue, reason: desk.error);
      final sent = server.writes('/wallet/top-ups').toList();
      expect(sent, hasLength(2));
      expect(sent[1].key, sent[0].key);
      expect(server.payments.values.where((p) => p['kind'] == 'topUp'), hasLength(1));
      await _untilFinal(desk);
      expect(server.available[riderId], 10000);
    });

    test('a transfer moves money once, even when its reply is lost', () async {
      final server = MoneyServer();
      final desk = await _rider(server);
      await _topUp(server, desk, 10000);
      expect(await desk.askTransfer('+967770000044', yer(4000), 'عشاء'), isTrue, reason: desk.error);
      expect(desk.transfer!.maskedRecipient, '•••• 044', reason: 'the recipient is only hinted at');
      server.loseReply.add('/wallet/transfers');
      expect(await desk.send(), isFalse);
      expect(await desk.send(), isTrue, reason: desk.error);
      expect(desk.transfer, isNull);
      expect(server.available[riderId], 6000);
      expect(server.available[friendId], 4000);
      expect(server.writes('/wallet/transfers').map((c) => c.key).toSet(), hasLength(1));
    });

    test('a transfer larger than the balance is refused and nothing moves', () async {
      final server = MoneyServer();
      final desk = await _rider(server);
      await _topUp(server, desk, 1000);
      await desk.askTransfer('+967770000044', yer(4000), null);
      expect(await desk.send(), isFalse);
      expect(desk.error, isNotNull);
      expect([server.available[riderId], server.available[friendId]], [1000, 0]);
      expect(await desk.askTransfer('+967770000999', yer(10), null), isFalse, reason: 'an unknown number gets no quote');
    });

    test('paying a finished trip from the wallet: refused without money, then paid once', () async {
      final server = MoneyServer();
      final desk = await _rider(server);
      desk.trip = (id: uuid(800), due: yer(12000));
      expect(await desk.pay(walletMethodId), isFalse);
      expect(desk.error, isNotNull);
      expect(server.paidTrips, isEmpty);

      await _topUp(server, desk, 15000);
      desk.trip = (id: uuid(800), due: yer(12000));
      expect(await desk.pay(walletMethodId), isTrue, reason: desk.error);
      expect(desk.payment!.status, 'succeeded');
      expect(server.available[riderId], 3000);
      expect(server.paidTrips, {uuid(800)});

      expect(await desk.pay(walletMethodId), isFalse, reason: 'a paid trip is never paid again');
      expect(server.available[riderId], 3000);
    });

    test('paying a trip through the provider waits for its answer', () async {
      final server = MoneyServer();
      final desk = await _rider(server);
      desk.trip = (id: uuid(800), due: yer(12000));
      expect(await desk.pay(providerId), isTrue, reason: desk.error);
      expect(desk.payment!.status, 'pending');
      expect(server.paidTrips, isEmpty);
      await _untilFinal(desk);
      expect(server.paidTrips, {uuid(800)});
    });

    test('signing out leaves no balance, quote or payment on screen', () async {
      final server = MoneyServer();
      final desk = await _rider(server);
      await _topUp(server, desk, 2000);
      await desk.ask(yer(500));
      await desk.auth.logout();
      expect([desk.balance, desk.quote, desk.payment, desk.provider], [null, null, null, null]);
      expect(await desk.load(), isFalse);
    });
  });

  group('captain withdrawals', () {
    test('a withdrawal to a new account holds the amount at once', () async {
      final server = MoneyServer();
      final desk = await _captain(server);
      expect(desk.balance!.minorUnits, 50000);
      expect(desk.account, isNull);
      expect(desk.provider!.id, providerId);
      expect(await desk.request(yer(20000), '+967771234567'), isTrue, reason: desk.error);
      expect(desk.account!.maskedAccount, '•••• 567');
      expect(desk.selected!.status, 'pending');
      expect([server.available[captainId], server.held[captainId]], [30000, 20000]);
      expect(await desk.load(), isTrue);
      expect(desk.balance!.minorUnits, 30000);
      expect(desk.account!.id, server.payoutAccounts.values.single.id, reason: 'the saved account is offered next time');
    });

    test('a lost withdrawal reply makes one withdrawal, not two', () async {
      final server = MoneyServer();
      final desk = await _captain(server);
      server.loseReply.add('/withdrawals');
      expect(await desk.request(yer(20000), '+967771234567'), isFalse);
      expect(await desk.request(yer(20000), '+967771234567'), isTrue, reason: desk.error);
      expect(server.withdrawals, hasLength(1));
      expect(server.payoutAccounts, hasLength(1), reason: 'the account was saved once');
      expect(server.writes('/withdrawals').map((c) => c.key).toSet(), hasLength(1));
      expect([server.available[captainId], server.held[captainId]], [30000, 20000]);
    });

    test('more than the balance is refused and nothing is held', () async {
      final server = MoneyServer();
      final desk = await _captain(server);
      expect(await desk.request(yer(60000), '+967771234567'), isFalse);
      expect(desk.error, isNotNull);
      expect([server.available[captainId], server.held[captainId]], [50000, 0]);
      expect(await desk.request(yer(50000), null), isTrue, reason: 'the whole balance can be withdrawn');
    });

    test('a refused withdrawal gives the money back; a paid one takes it out', () async {
      final server = MoneyServer();
      final desk = await _captain(server);
      await desk.request(yer(20000), '+967771234567');
      final first = desk.selected!.id;
      server.finishWithdrawal(first, paid: false);
      expect([server.available[captainId], server.held[captainId]], [50000, 0]);
      await desk.request(yer(10000), null);
      server.finishWithdrawal(desk.selected!.id, paid: true);
      expect([server.available[captainId], server.held[captainId]], [40000, 0]);
      expect(await desk.list(), isTrue);
      expect(desk.rows.map((w) => w.status), unorderedEquals(['rejected', 'succeeded']));
      expect(await desk.open(desk.rows.firstWhere((w) => w.id == first)), isTrue);
      expect(desk.selected!.reasonCode, 'account_mismatch');
    });
  });

  group('weekly cash settlement', () {
    test('one staff member proposes, a different one approves, then the payment is recorded once', () async {
      final server = MoneyServer();
      final clerk = await _settlements(server, 'clerk-token', 'control', permissions: _staffPermissions);
      final reviewer = await _settlements(server, 'reviewer-token', 'control', permissions: _staffPermissions);

      expect(await clerk.load('pending'), isTrue, reason: clerk.error);
      expect(await clerk.open(clerk.rows.single), isTrue);
      expect(clerk.selected!.due!.minorUnits, 45000, reason: 'commission less the discounts the company bore');
      expect(clerk.step, SettlementStep.request);
      expect(await clerk.collect('office', 'REF-1'), isFalse, reason: 'nothing is collected before approval');
      expect(await clerk.request(), isTrue, reason: clerk.error);
      expect(clerk.step, SettlementStep.waiting, reason: 'the proposer cannot approve their own proposal');
      expect(await clerk.decide(approve: true), isFalse);
      expect(server.writes('/decision'), isEmpty);

      await reviewer.load('pending');
      await reviewer.open(reviewer.rows.single);
      expect(reviewer.step, SettlementStep.decide);
      expect(await reviewer.decide(approve: true), isTrue, reason: reviewer.error);
      expect(reviewer.selected!.status, 'approved');

      expect(await clerk.refresh(), isTrue);
      expect(clerk.step, SettlementStep.collect);
      expect(await clerk.collect('transfer', 'TRX-2026-0042'), isTrue, reason: clerk.error);
      expect(clerk.selected!.status, 'paid');
      expect(clerk.selected!.externalReference, 'TRX-2026-0042');
      expect(clerk.step, SettlementStep.done);
      expect(server.collections, 1);
      expect(await clerk.collect('transfer', 'TRX-2026-0042'), isFalse);
    });

    test('a rejected proposal goes back to be proposed again', () async {
      final server = MoneyServer();
      final clerk = await _settlements(server, 'clerk-token', 'control', permissions: _staffPermissions);
      final reviewer = await _settlements(server, 'reviewer-token', 'control', permissions: _staffPermissions);
      await clerk.load('pending');
      await clerk.open(clerk.rows.single);
      await clerk.request();
      await reviewer.load('pending');
      await reviewer.open(reviewer.rows.single);
      expect(await reviewer.decide(approve: false), isTrue, reason: reviewer.error);
      await clerk.refresh();
      expect(clerk.selected!.status, 'pending');
      expect(clerk.step, SettlementStep.request);
    });

    test('a lost reply when recording the payment is settled by reading the server, not by paying twice', () async {
      final server = MoneyServer();
      final clerk = await _settlements(server, 'clerk-token', 'control', permissions: _staffPermissions);
      final reviewer = await _settlements(server, 'reviewer-token', 'control', permissions: _staffPermissions);
      await clerk.load('pending');
      await clerk.open(clerk.rows.single);
      await clerk.request();
      await reviewer.load('pending');
      await reviewer.open(reviewer.rows.single);
      await reviewer.decide(approve: true);
      await clerk.refresh();
      server.loseReply.add('/settlements/${server.settlement.id}/decision');
      expect(await clerk.collect('office', 'REC-77'), isFalse);
      expect(clerk.error, isNotNull);
      expect(clerk.selected!.status, 'paid', reason: 'the screen read what the server did');
      expect(clerk.step, SettlementStep.done);
      expect(server.collections, 1);
    });

    test('someone who changed the settlement first wins; the screen shows the newer state', () async {
      final server = MoneyServer();
      final clerk = await _settlements(server, 'clerk-token', 'control', permissions: _staffPermissions);
      await clerk.load('pending');
      await clerk.open(clerk.rows.single);
      final stale = clerk.selected!;
      server.settlement = Settlement(id: stale.id, captainId: stale.captainId, gross: stale.gross, commission: stale.commission,
          net: stale.net, status: 'pending', version: stale.version + 1, cashCollected: stale.cashCollected,
          periodFrom: stale.periodFrom, periodTo: stale.periodTo, referenceNumber: stale.referenceNumber, due: stale.due);
      expect(await clerk.request(), isFalse);
      expect(clerk.error, isNotNull);
      expect(clerk.selected!.version, stale.version + 1);
      expect(await clerk.request(), isTrue, reason: 'a fresh try on the newer version works');
    });

    test('a captain reads only their own settlements and cannot approve anything', () async {
      final server = MoneyServer();
      final captain = await _settlements(server, 'captain-token', 'captain');
      expect(captain.canList, isTrue);
      expect(await captain.loadAll(), isTrue, reason: captain.error);
      expect(captain.rows.single.captainId, captainId);
      await captain.open(captain.rows.single);
      expect(captain.step, SettlementStep.none);
      expect(await captain.request(), isFalse);

      server.leakOtherCaptainSettlement = true;
      expect(await captain.loadAll(), isFalse);
      expect(captain.rows, isEmpty, reason: "another captain's settlement is never shown");
    });

    test('staff without the finance permissions see nothing', () async {
      final server = MoneyServer();
      final clerk = await _settlements(server, 'clerk-token', 'control', permissions: const ['trp-01.listTrips']);
      expect(clerk.canList, isFalse);
      expect(await clerk.load('pending'), isFalse);
      expect(server.calls, isEmpty);
    });
  });
}
