import 'package:clock/clock.dart';

export 'package:clock/clock.dart' show Clock;

/// The time every part of the apps reads: the phone's own clock. The live tests set it, together
/// with the server's clock, to move time forward, so a wait of minutes or a week passes at once.
/// Nothing else sets it.
Clock appClock = const Clock();
