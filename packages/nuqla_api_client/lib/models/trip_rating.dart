// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class TripRating {
  const TripRating({required this.score, this.comment, this.tipBasisPoints});
  final int score;
  final String? comment;
  final int? tipBasisPoints;
  factory TripRating.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripRating", json);
    return TripRating(
    score: json["score"] as int,
    comment: json["comment"] == null ? null : json["comment"] as String,
    tipBasisPoints: json["tipBasisPoints"] == null ? null : json["tipBasisPoints"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "score": score,
    if (comment != null) "comment": comment!,
    if (tipBasisPoints != null) "tipBasisPoints": tipBasisPoints!,
  };
    WireValidator.requireValid("TripRating", json);
    return json;
  }
}

