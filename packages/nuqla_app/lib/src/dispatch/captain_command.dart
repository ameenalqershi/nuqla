import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../trips/trip_recovery.dart';

/// One order of the captain, sent with the same key and revision until its
/// outcome is known.
final class CaptainCommand {
  const CaptainCommand(this.kind, this.id, this.version, this.key, {this.reason, this.tripId, this.code});
  final String kind, id, key;
  final int version;
  final String? reason, tripId, code;

  bool get aboutOffer => isAboutOffer(kind);
  String get revision => '"$version"';
}

const rejectionReasons = {'distance_too_far', 'unavailable', 'other'};

bool isAboutOffer(String kind) => kind == 'accept' || kind == 'reject';
bool validStartCode(String? code) => RegExp(r'^[0-9]{6}$').hasMatch(code ?? '');

/// The state a trip must have once [kind] was carried out.
String stateAfter(String kind) => switch (kind) {
  'accept' => 'assigned',
  'arrive' => 'arrived',
  'start' => 'inProgress',
  'complete' => 'completed',
  'noShow' => 'noShow',
  _ => '',
};

/// The order was refused before anything changed, so it may be corrected. After
/// a lost answer the caller keeps it instead: the server may have carried it out.
bool isDefinitiveRefusal(Object error) {
  if (error is! ApiException) return false;
  if (const {400, 403, 404, 412}.contains(error.statusCode)) return true;
  const codes = {
    'offer_expired',
    'offer_already_taken',
    'captain_unavailable',
    'start_code_invalid',
    'start_code_expired',
    'state_conflict',
  };
  return error.statusCode == 409 && codes.contains(error.problem?.code);
}

/// Refuses a trip that is not exactly this captain's, or that contradicts itself.
void checkOwnedTrip(Trip result, String? captainId) {
  if (result.captainId != captainId ||
      result.captain?.id != result.captainId ||
      result.rider.id != result.riderId ||
      result.version < 1 ||
      !validPayment(result) ||
      result.quote.amount.currency != 'YER' ||
      result.quote.amount.minorUnits < 0 ||
      result.vehicle == null ||
      !['assigned', 'arriving', 'arrived', 'inProgress', 'completed', 'cancelled', 'noShow'].contains(result.status) ||
      !validDiscount(result) ||
      (result.status == 'completed' &&
          (result.finalFare == null || result.finalFare!.currency != 'YER' || result.finalFare!.minorUnits < 0))) {
    throw const FormatException('Inconsistent owned trip');
  }
}
