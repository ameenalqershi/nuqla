import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/authentication/application/auth_controller.dart';
import 'package:nuqla_app/src/authentication/domain/session_repository.dart';
import 'package:nuqla_app/src/dispatch/captain_dispatch_controller.dart';
import 'package:nuqla_app/src/trips/rider_cash_booking_controller.dart';
import 'package:nuqla_app/src/trips/trip_recovery.dart';

import 'support/trip_server.dart';

/// The whole trip, run by the real rider and captain controllers against one
/// server that keeps state. Each controller is built as the apps build it:
/// with its journals and a client bound to its own session.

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

final class _Journal<T> {
  final values = <String, T>{};
  Future<T?> read(String actor) async => values[actor];
  Future<void> write(String actor, T value) async => values[actor] = value;
  Future<void> clear(String actor) async => values.remove(actor);
}

final class _Bookings extends _Journal<PendingBooking> implements BookingJournal {}
final class _Cancellations extends _Journal<PendingCancellation> implements CancellationJournal {}
final class _Commands extends _Journal<PendingCaptainCommand> implements CaptainCommandJournal {}
final class _Cash extends _Journal<PendingCashConfirmation> implements CashConfirmationJournal {}

Session _session(String actor, String role, String token) => Session(accessToken: token,
    refreshToken: 'refresh-$token', expiresAt: DateTime.now().toUtc().add(const Duration(minutes: 15)),
    actorId: actor, role: role, permissions: const []);

Future<AuthController> _signedIn(String actor, String role, String token) async {
  final auth = AuthController(_Sessions(_session(actor, role, token)));
  await auth.restore();
  addTearDown(auth.dispose);
  return auth;
}

final class _Rider {
  _Rider._(this.server, this.auth, this.app, this.bookings, this.cancellations);
  final TripServer server;
  final AuthController auth;
  final RiderCashBookingController app;
  final _Bookings bookings;
  final _Cancellations cancellations;
  bool _closed = false;

  /// The app is closed: the controller goes, the journals stay on the phone.
  void close() { if (!_closed) { _closed = true; app.dispose(); } }

  static Future<_Rider> open(TripServer server, {_Bookings? bookings, _Cancellations? cancellations}) async {
    final auth = await _signedIn(riderId, 'rider', 'rider-token');
    final b = bookings ?? _Bookings(), c = cancellations ?? _Cancellations();
    final app = RiderCashBookingController(server.clientFor('rider-token'), auth,
        journal: b, cancellationJournal: c, scopedApi: (_) => server.clientFor('rider-token'));
    final rider = _Rider._(server, auth, app, b, c);
    addTearDown(rider.close);
    expect(await app.recover(), isTrue, reason: app.error);
    return rider;
  }

  Future<void> book() async {
    expect(await app.loadCash(), isTrue, reason: app.error);
    expect(app.confirmCash(), isTrue);
    expect(await app.book(server.quote, pickup, destination), isTrue, reason: app.error);
  }

  Future<Trip> sees() async {
    expect(await app.refresh(), isTrue, reason: app.error);
    return app.trip!;
  }
}

final class _Captain {
  _Captain._(this.auth, this.app, this.commands, this.cash);
  final AuthController auth;
  final CaptainDispatchController app;
  final _Commands commands;
  final _Cash cash;
  bool _closed = false;

  /// The app is closed: the controller goes, the journals stay on the phone.
  void close() { if (!_closed) { _closed = true; app.dispose(); } }

  static Future<_Captain> open(TripServer server, {String actor = captainId, String token = 'captain-token',
      _Commands? commands, _Cash? cash}) async {
    final auth = await _signedIn(actor, 'captain', token);
    final c = commands ?? _Commands(), m = cash ?? _Cash();
    final app = CaptainDispatchController(server.clientFor(token), auth,
        scopedApi: (_) => server.clientFor(token), commandJournal: c, cashJournal: m);
    final captain = _Captain._(auth, app, c, m);
    addTearDown(captain.close);
    expect(await app.recover(), isTrue, reason: app.error);
    return captain;
  }

  Future<void> takeOffer() async {
    expect(await app.loadOffer(), isTrue, reason: app.error);
    expect(app.offer, isNotNull);
    expect(await app.accept(), isTrue, reason: app.error);
  }

  Future<void> does(String action, {String? code}) async {
    expect(await app.transition(action, code: code), isTrue, reason: app.error);
    expect(app.error, isNull);
    expect(app.unresolved, isFalse);
  }
}

void main() {
  group('complete cash trip, both apps', () {
    test('from booking to cash collected, every step confirmed by the server', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);

      await rider.book();
      expect(rider.app.trip!.status, 'searching');
      expect(rider.app.trip!.captainId, isNull);
      expect(rider.bookings.values, isEmpty, reason: 'a confirmed booking leaves nothing pending');

      await captain.takeOffer();
      expect(captain.app.trip!.status, 'assigned');
      expect(captain.app.offer, isNull);
      var seen = await rider.sees();
      expect(seen.status, 'assigned');
      expect(seen.captain?.displayName, 'كابتن');
      expect(seen.vehicle?.plate, 'ص 1234');

      await captain.does('arrive');
      expect(captain.app.trip!.status, 'arrived');
      expect((await rider.sees()).status, 'arrived');
      expect(await rider.app.loadCode(), isTrue, reason: rider.app.error);
      final code = rider.app.code!.code;
      expect(code, server.startCode);

      await captain.does('start', code: code);
      expect(captain.app.trip!.status, 'inProgress');
      seen = await rider.sees();
      expect(seen.status, 'inProgress');
      expect(rider.app.code, isNull, reason: 'the start code is gone once the trip runs');

      await captain.does('complete');
      final done = captain.app.trip!;
      expect(done.status, 'completed');
      expect([done.finalFare!.minorUnits, done.finalFare!.currency], [165000, 'YER']);
      expect(done.paymentStatus, 'pending');
      expect(captain.app.releaseTerminal(), isFalse, reason: 'cash must be confirmed first');

      seen = await rider.sees();
      expect(seen.status, 'completed');
      expect(await rider.app.loadReceipt(), isTrue, reason: rider.app.error);
      expect(rider.app.receipt!.paid.minorUnits, 165000);
      expect(rider.app.receipt!.fare.minorUnits, seen.finalFare!.minorUnits);

      await captain.does('cash');
      expect(captain.app.cashConfirmed, isTrue);
      expect(captain.app.trip!.paymentStatus, 'succeeded');
      captain.app.finishConfirmed();
      expect(captain.app.trip, isNull);

      expect((await rider.sees()).paymentStatus, 'succeeded');
      expect(rider.app.book(server.quote, pickup, destination), completion(isTrue),
          reason: 'a finished trip does not block the next booking');

      // What reached the server: one of each change, each with its own key and the version it was based on.
      expect([server.bookings, server.assignments, server.completions, server.cashConfirmations], [1, 1, 1, 1]);
      final writes = server.calls.where((c) => c.operation != 'read').toList();
      expect(writes.map((c) => c.operation).take(6), ['book', 'accept', 'arrive', 'start', 'complete', 'cash']);
      expect(writes.take(6).map((c) => c.ifMatch), [null, '"3"', '"2"', '"3"', '"4"', '"5"']);
      expect(writes.map((c) => c.key).toSet(), hasLength(writes.length), reason: 'no key is reused for a new command');
      expect(captain.commands.values, isEmpty);
      expect(captain.cash.values, isEmpty);
    });

    test('a coupon lowers what the rider pays and what the captain collects, not the fare', () async {
      final server = TripServer(discountMinor: 20000);
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      await rider.book();
      await captain.takeOffer();
      await captain.does('arrive');
      await rider.sees();
      await rider.app.loadCode();
      await captain.does('start', code: rider.app.code!.code);
      await captain.does('complete');
      expect(tripDue(captain.app.trip!).minorUnits, 145000);
      await captain.does('cash');
      expect(captain.app.cashConfirmed, isTrue);
      await rider.sees();
      expect(await rider.app.loadReceipt(), isTrue, reason: rider.app.error);
      expect(rider.app.receipt!.fare.minorUnits, 165000);
      expect(rider.app.receipt!.discount.minorUnits, 20000);
      expect(rider.app.receipt!.paid.minorUnits, 145000);
    });
  });

  group('lost replies are retried with the same key and never doubled', () {
    for (final step in ['accept', 'arrive', 'start', 'complete', 'cash']) {
      test(step, () async {
        final server = TripServer();
        final rider = await _Rider.open(server);
        final captain = await _Captain.open(server);
        await rider.book();
        Future<bool> run() => switch (step) {
          'accept' => captain.app.accept(),
          'start' => captain.app.transition('start', code: server.startCode),
          _ => captain.app.transition(step),
        };
        Future<void> reach(String wanted) async {
          if (wanted == 'accept') { await captain.app.loadOffer(); return; }
          await captain.takeOffer();
          if (wanted == 'arrive') return;
          await captain.does('arrive');
          if (wanted == 'start') return;
          await captain.does('start', code: server.startCode);
          if (wanted == 'complete') return;
          await captain.does('complete');
        }
        await reach(step);
        server.loseReply.add(step);
        expect(await run(), isFalse);
        expect(captain.app.unresolved, isTrue, reason: 'the outcome is unknown, so the command is kept');
        expect(captain.app.error, isNotNull);
        final first = server.callsFor(step).single;
        expect(await run(), isTrue, reason: captain.app.error);
        final calls = server.callsFor(step).toList();
        expect(calls, hasLength(2));
        expect(calls[1].key, first.key, reason: 'the retry is the same command');
        expect(calls[1].ifMatch, first.ifMatch);
        expect(captain.app.unresolved, isFalse);
        expect([server.assignments, server.completions, server.cashConfirmations],
            [1, ['complete', 'cash'].contains(step) ? 1 : 0, step == 'cash' ? 1 : 0]);
        expect(captain.commands.values, isEmpty);
        expect(captain.cash.values, isEmpty);
      });
    }

    test('booking: the rider gets the one trip the server made', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      server.loseReply.add('book');
      await rider.app.loadCash();
      rider.app.confirmCash();
      expect(await rider.app.book(server.quote, pickup, destination), isFalse);
      expect(rider.app.unresolved, isTrue);
      expect(rider.bookings.values, hasLength(1), reason: 'the request is kept in case the app closes');
      expect(await rider.app.retryBooking(), isTrue, reason: rider.app.error);
      expect(server.bookings, 1);
      expect(server.callsFor('book').map((c) => c.key).toSet(), hasLength(1));
      expect(rider.app.trip!.id, server.tripId);
      expect(rider.bookings.values, isEmpty);
    });
  });

  group('the app restarts in the middle of a command', () {
    test('a completion the server made while the app was closed is found and cash is still owed', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final first = await _Captain.open(server);
      await rider.book();
      await first.takeOffer();
      await first.does('arrive');
      await first.does('start', code: server.startCode);
      server.loseReply.add('complete');
      await first.app.transition('complete');
      expect(first.commands.values, hasLength(1));
      first.close();

      final again = await _Captain.open(server, commands: first.commands, cash: first.cash);
      expect(again.app.trip!.status, 'completed');
      expect(again.app.trip!.paymentStatus, 'pending');
      expect(server.completions, 1);
      expect(again.commands.values, isEmpty);
      await again.does('cash');
      expect(again.app.cashConfirmed, isTrue);
    });

    test('a lost cash confirmation is settled after restart without collecting twice', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final first = await _Captain.open(server);
      await rider.book();
      await first.takeOffer();
      await first.does('arrive');
      await first.does('start', code: server.startCode);
      await first.does('complete');
      server.loseReply.add('cash');
      await first.app.transition('cash');
      expect(first.cash.values, hasLength(1));
      first.close();

      final again = await _Captain.open(server, commands: first.commands, cash: first.cash);
      expect(server.cashConfirmations, 1);
      expect(again.cash.values, isEmpty);
      expect(again.app.trip, isNull, reason: 'a paid trip is history, not a running trip');
    });

    test('a start whose reply was lost asks for the original code again and never stores it', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final first = await _Captain.open(server);
      await rider.book();
      await first.takeOffer();
      await first.does('arrive');
      // The server never got it: the connection dropped before the reply and nothing changed.
      server.refuseOnce['start'] = (503, 'unavailable');
      await first.app.transition('start', code: server.startCode);
      final saved = first.commands.values[captainId]!;
      expect(saved.toJson().toString(), isNot(contains(server.startCode)));
      first.close();

      final again = await _Captain.open(server, commands: first.commands, cash: first.cash);
      expect(again.app.needsOriginalStartCode, isTrue);
      expect(await again.app.transition('start', code: '12'), isFalse);
      expect(await again.app.transition('start', code: server.startCode), isTrue, reason: again.app.error);
      expect(again.app.trip!.status, 'inProgress');
      expect(server.callsFor('start').map((c) => c.key).toSet(), hasLength(1));
    });

    test('a rider who reopens the app finds the running trip', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      await rider.book();
      await captain.takeOffer();
      rider.close();
      final again = await _Rider.open(server);
      expect(again.app.trip!.status, 'assigned');
      expect(again.app.trip!.captainId, captainId);
    });
  });

  group('refusals', () {
    test('a wrong start code is refused, the trip stays at pickup and the right code works', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      await rider.book();
      await captain.takeOffer();
      await captain.does('arrive');
      expect(await captain.app.transition('start', code: 'abc'), isFalse, reason: 'six digits only');
      expect(server.callsFor('start'), isEmpty);
      await captain.app.transition('start', code: '000000');
      expect(server.startAttempts, 1);
      expect(captain.app.trip!.status, 'arrived');
      expect(captain.app.error, isNotNull);
      expect(captain.app.unresolved, isFalse);
      await captain.does('start', code: server.startCode);
      expect(captain.app.trip!.status, 'inProgress');
      final keys = server.callsFor('start').map((c) => c.key).toList();
      expect(keys.toSet(), hasLength(2), reason: 'a corrected code is a new command');
    });

    test('an offer another captain took is dropped and no trip is shown', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      final rival = await _Captain.open(server, actor: rivalId, token: 'rival-token');
      await rider.book();
      expect(await captain.app.loadOffer(), isTrue);
      await rival.takeOffer();
      expect(await captain.app.accept(), isTrue, reason: captain.app.error);
      expect(captain.app.trip, isNull);
      expect(captain.app.offer, isNull);
      // Captain 38 says what became of the offer, so no error is left behind.
      expect(captain.app.error, isNull);
      expect(captain.app.unresolved, isFalse);
      expect(captain.commands.values, isEmpty);
      expect(server.captain, rivalId);
      expect(await captain.app.loadOffer(), isTrue);
      expect(captain.app.offer, isNull);
    });

    test('an offer the rider withdrew is known to be over while it is still shown', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      await rider.book();
      await captain.app.loadOffer();
      expect(await captain.app.offerStands(), isTrue);
      expect(await rider.app.quoteCancellation('changed_mind'), isTrue, reason: rider.app.error);
      expect(await rider.app.cancel(), isTrue, reason: rider.app.error);
      expect(captain.app.offer, isNotNull);
      expect(await captain.app.offerStands(), isFalse);
      captain.app.forgetOffer();
      expect(captain.app.offer, isNull);
      expect(await captain.app.loadOffer(), isTrue);
    });

    test('a rejected offer needs a listed reason and is sent once', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      await rider.book();
      await captain.app.loadOffer();
      expect(await captain.app.reject('free text'), isFalse);
      expect(server.callsFor('reject'), isEmpty);
      server.loseReply.add('reject');
      expect(await captain.app.reject('distance_too_far'), isFalse);
      expect(await captain.app.reject('distance_too_far'), isTrue, reason: captain.app.error);
      expect(server.callsFor('reject').map((c) => c.key).toSet(), hasLength(1));
      expect(captain.app.offer, isNull);
      expect(server.status, 'searching', reason: 'a rejection leaves the trip for other captains');
    });

    test('steps cannot be skipped or taken out of order', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      await rider.book();
      await captain.takeOffer();
      for (final early in ['start', 'complete', 'cash', 'noShow']) {
        expect(await captain.app.transition(early, code: early == 'start' ? server.startCode : null), isFalse);
      }
      await captain.does('arrive');
      for (final early in ['arrive', 'complete', 'cash']) {
        expect(await captain.app.transition(early), isFalse);
      }
      expect(server.calls.where((c) => c.operation != 'read').map((c) => c.operation), ['book', 'accept', 'arrive']);
    });

    test('a trip given to another captain disappears from the first captain', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      await rider.book();
      await captain.takeOffer();
      server.captain = rivalId; // operations reassigned the trip
      expect(await captain.app.refreshTrip(), isTrue, reason: captain.app.error);
      expect(captain.app.trip, isNull, reason: 'no rider details stay with the former captain');
      expect(captain.app.error, contains('تغير إسناد الرحلة'));
      expect(await captain.app.transition('arrive'), isFalse);
    });

    test('a trip of another captain sent by mistake is refused, not shown', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      await rider.book();
      await captain.takeOffer();
      server.captain = rivalId;
      server.leakTrips = true;
      expect(await captain.app.refreshTrip(), isFalse);
      expect(captain.app.error, isNotNull);
      expect(captain.app.trip!.captainId, captainId, reason: 'the foreign copy is not adopted');
    });
  });

  group('cancellation by the rider', () {
    test('before a captain is found: free, and the offer disappears', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      await rider.book();
      expect(await rider.app.quoteCancellation('changed_mind'), isTrue, reason: rider.app.error);
      expect(rider.app.canConfirmCancellation, isTrue);
      expect(rider.app.cancellation!.fee.minorUnits, 0);
      expect(await rider.app.cancel(), isTrue, reason: rider.app.error);
      expect(rider.app.trip!.status, 'cancelled');
      expect(rider.app.trip!.cancellationReasonCode, 'changed_mind');
      expect(rider.cancellations.values, isEmpty);
      await captain.app.loadOffer();
      expect(captain.app.offer, isNull);
    });

    test('after the captain moved, the old quote is refused and nothing is cancelled', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      await rider.book();
      await captain.takeOffer();
      await rider.sees();
      expect(await rider.app.quoteCancellation('changed_mind'), isTrue);
      await captain.does('arrive');
      expect(await rider.app.cancel(), isTrue, reason: rider.app.error);
      expect(rider.app.trip!.status, 'arrived', reason: 'the trip moved on, so the old quote no longer applies');
      expect(rider.app.error, isNotNull);
      expect(server.cancellations, 0);
      expect(rider.cancellations.values, isEmpty);
    });

    test('a lost cancellation reply is resolved without a second cancel', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      await rider.book();
      await captain.takeOffer();
      await rider.sees();
      await rider.app.quoteCancellation('changed_mind');
      server.loseReply.add('cancel');
      expect(await rider.app.cancel(), isFalse);
      expect(rider.app.cancellationUnresolved, isTrue);
      expect(rider.cancellations.values, hasLength(1));
      expect(await rider.app.cancel(), isTrue, reason: rider.app.error);
      expect(rider.app.trip!.status, 'cancelled');
      expect(server.cancellations, 1);
      expect(server.callsFor('cancel').map((c) => c.key).toSet(), hasLength(1));
      expect(await captain.app.refreshTrip(), isTrue, reason: captain.app.error);
      expect(captain.app.trip!.status, 'cancelled');
      expect(captain.app.releaseTerminal(), isTrue, reason: 'the captain is free for the next trip');
    });

    test('once the trip has started it cannot be cancelled', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      await rider.book();
      await captain.takeOffer();
      await captain.does('arrive');
      await captain.does('start', code: server.startCode);
      await rider.sees();
      expect(rider.app.canRequestCancellation, isFalse);
      expect(await rider.app.quoteCancellation('changed_mind'), isFalse);
      expect(server.callsFor('cancellationQuote'), isEmpty);
    });
  });

  test('the rider did not come: the captain reports it after arriving and is released', () async {
    final server = TripServer();
    final rider = await _Rider.open(server);
    final captain = await _Captain.open(server);
    await rider.book();
    await captain.takeOffer();
    expect(await captain.app.transition('noShow'), isFalse, reason: 'only after arriving');
    await captain.does('arrive');
    await captain.does('noShow');
    expect(captain.app.trip!.status, 'noShow');
    expect(captain.app.releaseTerminal(), isTrue);
    expect((await rider.sees()).status, 'noShow');
    expect(rider.app.canRequestCancellation, isFalse);
  });

  group('signing out mid-trip', () {
    test('a captain who signs out keeps no trip data and a late reply is ignored', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      final captain = await _Captain.open(server);
      await rider.book();
      await captain.takeOffer();
      final pending = captain.app.transition('arrive');
      await captain.auth.logout();
      expect(await pending, isFalse);
      expect(captain.app.trip, isNull);
      expect(captain.app.offer, isNull);
      expect(captain.app.busy, isFalse);
      expect(await captain.app.transition('arrive'), isFalse);
    });

    test('a rider who signs out loses the trip on screen but not on the server', () async {
      final server = TripServer();
      final rider = await _Rider.open(server);
      await rider.book();
      await rider.auth.logout();
      expect(rider.app.trip, isNull);
      expect(rider.app.cash, isNull);
      expect(server.status, 'searching');
    });
  });
}
