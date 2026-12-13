// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'payment_intent.dart';
final class RatingReceipt {
  const RatingReceipt({required this.tripId, required this.score, this.tipPayment});
  final String tripId;
  final int score;
  final PaymentIntent? tipPayment;
  factory RatingReceipt.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RatingReceipt", json);
    return RatingReceipt(
    tripId: json["tripId"] as String,
    score: json["score"] as int,
    tipPayment: json["tipPayment"] == null ? null : PaymentIntent.fromJson(json["tipPayment"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "score": score,
    if (tipPayment != null) "tipPayment": tipPayment!.toJson(),
  };
    WireValidator.requireValid("RatingReceipt", json);
    return json;
  }
}

