// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class ReceivedRating {
  const ReceivedRating({required this.id, required this.tripId, required this.score, this.comment, required this.createdAt});
  final String id;
  final String tripId;
  final int score;
  final String? comment;
  final DateTime createdAt;
  factory ReceivedRating.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReceivedRating", json);
    return ReceivedRating(
    id: json["id"] as String,
    tripId: json["tripId"] as String,
    score: json["score"] as int,
    comment: json["comment"] == null ? null : json["comment"] as String,
    createdAt: DateTime.parse(json["createdAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "tripId": tripId,
    "score": score,
    if (comment != null) "comment": comment!,
    "createdAt": createdAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ReceivedRating", json);
    return json;
  }
}

