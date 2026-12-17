import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'rider_cash_booking_controller.dart';
import 'trip_history_controller.dart';
import 'trip_recovery.dart' show tripDue;

/// The trip a participant is looking at. The original detail and receipt
/// screens serve both the current journey and one opened from the history.
final class ViewedTrip {
  ViewedTrip({this.history, this.booking});

  /// Null while the history is switched off.
  final TripHistoryController? history;

  /// The rider's own journey; a captain has none.
  final RiderCashBookingController? booking;

  /// True while a trip from the history is in front.
  bool fromHistory = false;

  Trip? get trip => fromHistory ? history?.selected : booking?.trip;
  TripReceipt? get receipt => fromHistory ? history?.receipt : booking?.receipt;

  Trip? get _finished => trip?.status == 'completed' && trip?.finalFare != null ? trip : null;

  /// The finished trip whose fare is still owed.
  UnpaidTrip? unpaid() {
    final trip = _finished;
    return trip == null || trip.paymentStatus != 'pending' ? null : (id: trip.id, due: tripDue(trip));
  }

  /// The electronically paid trip that has no tip yet.
  UnpaidTrip? tippable() {
    final trip = _finished, bill = receipt;
    if (trip == null || bill == null || bill.tip.minorUnits > 0) return null;
    return trip.paymentMethod.kind == 'cash' || trip.paymentStatus != 'succeeded'
        ? null
        : (id: trip.id, due: tripDue(trip));
  }

  /// Reads the trip and its receipt again after money moved.
  Future<void> settled() async {
    if (fromHistory) {
      if (await history!.refreshSelected()) await history!.loadReceipt();
    } else if (await booking?.refresh() == true) {
      await booking!.loadReceipt();
    }
  }
}

/// A finished trip the rider has not paid yet.
typedef UnpaidTrip = ({String id, Money due});
