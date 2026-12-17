import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'trip_recovery.dart';

/// Refuses a trip that is not exactly this rider's, or that contradicts itself.
void checkRiderTrip(Trip result, String? riderId) {
  if (result.riderId != riderId ||
      result.rider.id != result.riderId ||
      result.version < 1 ||
      !validPayment(result) ||
      !validDiscount(result) ||
      ![
        'searching',
        'assigned',
        'arriving',
        'arrived',
        'inProgress',
        'completed',
        'cancelled',
        'noShow',
      ].contains(result.status) ||
      result.quote.amount.currency != 'YER' ||
      result.quote.amount.minorUnits < 0 ||
      (result.finalFare != null && (result.finalFare!.currency != 'YER' || result.finalFare!.minorUnits < 0)) ||
      (['assigned', 'arriving', 'arrived', 'inProgress', 'completed', 'noShow'].contains(result.status) &&
          (result.captainId == null || result.captain?.id != result.captainId))) {
    throw const FormatException('Inconsistent owned cash trip');
  }
}

/// Refuses a receipt that is not for [trip] or whose sums do not agree with it.
void checkReceipt(TripReceipt result, Trip trip) {
  final money = [result.fare, result.waitingFee, result.tip, result.discount, result.paid];
  if (result.tripId != trip.id ||
      result.paymentMethod.id != trip.paymentMethod.id ||
      money.any((m) => m.currency != 'YER' || m.minorUnits < 0) ||
      !receiptMatches(result, trip) ||
      (trip.completedAt != null && result.issuedAt.isBefore(trip.completedAt!))) {
    throw const FormatException('Invalid cash receipt');
  }
}

/// The server gave a final answer with one of [codes], so nothing was carried out.
bool refusedWith(Object e, List<String> codes) =>
    e is ApiException && e.statusCode == 409 && codes.contains(e.problem?.code);
