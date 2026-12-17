import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/trips/trip_recovery.dart';

Money yer(int minor, [String currency = 'YER']) => Money(minorUnits: minor, currency: currency);
Trip trip({int? fare, Money? discount}) {
  final at = DateTime.utc(2026, 12, 17);
  const place = Address(id: 'a0000000-1111-4111-8111-111111111111', label: 'أ', formattedAddress: 'أ', point: GeoPoint(latitude: 15, longitude: 44));
  return Trip(id: 'b0000000-1111-4111-8111-111111111111', referenceNumber: 'NU', riderId: 'r', rider: const TripParty(id: 'r', displayName: 'ر'),
    paymentMethod: const PaymentMethod(id: 'm', kind: 'cash', label: 'نقداً', enabled: true), timeline: const [], bookedAt: at, status: fare == null ? 'searching' : 'completed',
    pickup: place, destination: place, quote: FareQuote(id: 'q', categoryId: 'c', categoryName: 'ف', seats: 4, amount: yer(80000), distanceMeters: 1, durationSeconds: 1,
      pickupEtaMinSeconds: 1, pickupEtaMaxSeconds: 1, available: true, expiresAt: at, tariffVersion: 1),
    paymentStatus: 'pending', version: 1, updatedAt: at, finalFare: fare == null ? null : yer(fare), discount: discount);
}

void main() {
  test('the rider owes the fare less the discount, never less than nothing', () {
    expect(tripDue(trip()).minorUnits, 80000);
    expect(tripDue(trip(discount: yer(20000))).minorUnits, 60000);
    expect(tripDue(trip(fare: 90000, discount: yer(20000))).minorUnits, 70000);
    expect(tripDue(trip(fare: 15000, discount: yer(20000))).minorUnits, 0);
  });
  test('a receipt must agree with the trip on the fare, the discount and the payment', () {
    final done = trip(fare: 90000, discount: yer(20000));
    TripReceipt receipt(int discount, int paid) => TripReceipt(tripId: done.id, receiptNumber: 'R', fare: yer(90000), waitingFee: yer(0), tip: yer(0),
        discount: yer(discount), paid: yer(paid), paymentMethod: done.paymentMethod, issuedAt: done.bookedAt);
    expect(receiptMatches(receipt(20000, 70000), done), isTrue);
    expect(receiptMatches(receipt(0, 90000), done), isFalse);
    expect(receiptMatches(receipt(0, 70000), done), isFalse);
    expect(validDiscount(trip(discount: yer(-1))), isFalse);
    expect(validDiscount(trip(discount: yer(1, 'USD'))), isFalse);
  });
}
