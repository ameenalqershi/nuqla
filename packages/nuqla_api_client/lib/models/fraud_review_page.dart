// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'fraud_review.dart';
final class FraudReviewPage {
  const FraudReviewPage({required this.items, this.nextCursor});
  final List<FraudReview> items;
  final String? nextCursor;
  factory FraudReviewPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FraudReviewPage", json);
    return FraudReviewPage(
    items: (json["items"] as List<dynamic>).map((e) => FraudReview.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("FraudReviewPage", json);
    return json;
  }
}

