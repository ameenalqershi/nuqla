// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class CaptainReportSummary {
  const CaptainReportSummary({required this.activeCaptains, required this.averageAcceptanceBasisPoints, required this.averageCancellationBasisPoints, required this.averageRating, required this.averageOnlineMinutes});
  final int activeCaptains;
  final int averageAcceptanceBasisPoints;
  final int averageCancellationBasisPoints;
  final double averageRating;
  final double averageOnlineMinutes;
  factory CaptainReportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainReportSummary", json);
    return CaptainReportSummary(
    activeCaptains: json["activeCaptains"] as int,
    averageAcceptanceBasisPoints: json["averageAcceptanceBasisPoints"] as int,
    averageCancellationBasisPoints: json["averageCancellationBasisPoints"] as int,
    averageRating: (json["averageRating"] as num).toDouble(),
    averageOnlineMinutes: (json["averageOnlineMinutes"] as num).toDouble(),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "activeCaptains": activeCaptains,
    "averageAcceptanceBasisPoints": averageAcceptanceBasisPoints,
    "averageCancellationBasisPoints": averageCancellationBasisPoints,
    "averageRating": averageRating,
    "averageOnlineMinutes": averageOnlineMinutes,
  };
    WireValidator.requireValid("CaptainReportSummary", json);
    return json;
  }
}

