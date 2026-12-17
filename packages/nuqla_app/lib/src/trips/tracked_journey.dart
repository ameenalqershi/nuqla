import 'package:nuqla_api_client/nuqla_api_client.dart';

/// The journey both participants follow, as tracking needs to see it.
abstract interface class TrackedJourney {
  Trip? get trackedTrip;

  /// True while a command on the trip has no known answer yet.
  bool get unresolved;
  bool get busy;
}
