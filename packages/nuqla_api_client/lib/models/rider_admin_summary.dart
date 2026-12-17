// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'profile.dart';
import 'wallet.dart';
final class RiderAdminSummary {
  const RiderAdminSummary({required this.profile, this.wallet, required this.tripCount, required this.cancelledTripCount, required this.openTicketCount, this.rating, required this.referenceNumber});
  final Profile profile;
  final Wallet? wallet;
  final int tripCount;
  final int cancelledTripCount;
  final int openTicketCount;
  final double? rating;
  final String referenceNumber;
  factory RiderAdminSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RiderAdminSummary", json);
    return RiderAdminSummary(
    profile: Profile.fromJson(json["profile"] as Map<String, dynamic>),
    wallet: json["wallet"] == null ? null : Wallet.fromJson(json["wallet"] as Map<String, dynamic>),
    tripCount: json["tripCount"] as int,
    cancelledTripCount: json["cancelledTripCount"] as int,
    openTicketCount: json["openTicketCount"] as int,
    rating: json["rating"] == null ? null : (json["rating"] as num).toDouble(),
    referenceNumber: json["referenceNumber"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "profile": profile.toJson(),
    if (wallet != null) "wallet": wallet!.toJson(),
    "tripCount": tripCount,
    "cancelledTripCount": cancelledTripCount,
    "openTicketCount": openTicketCount,
    if (rating != null) "rating": rating!,
    "referenceNumber": referenceNumber,
  };
    WireValidator.requireValid("RiderAdminSummary", json);
    return json;
  }
}

