// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class SupportSummary {
  const SupportSummary({required this.closedThisWeek});
  final int closedThisWeek;
  factory SupportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SupportSummary", json);
    return SupportSummary(
    closedThisWeek: json["closedThisWeek"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "closedThisWeek": closedThisWeek,
  };
    WireValidator.requireValid("SupportSummary", json);
    return json;
  }
}

