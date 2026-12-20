import 'dart:async';

import 'package:clock/clock.dart';

import 'support/live.dart';

/// Every app in these tests reads the time through `clock`, so moving [Live.ahead] moves their time
/// together with the server's: a five-minute wait or a whole week passes at once, and nothing is waited out.
Future<void> testExecutable(FutureOr<void> Function() testMain) =>
    withClock(Clock(() => DateTime.now().add(Live.ahead)), () async => testMain());
