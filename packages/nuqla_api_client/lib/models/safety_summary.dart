// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class SafetySummary {
  const SafetySummary({required this.activeSos, required this.routeDeviationAlerts, required this.suspectedFraud});
  final int activeSos;
  final int routeDeviationAlerts;
  final int suspectedFraud;
  factory SafetySummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SafetySummary", json);
    return SafetySummary(
    activeSos: json["activeSos"] as int,
    routeDeviationAlerts: json["routeDeviationAlerts"] as int,
    suspectedFraud: json["suspectedFraud"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "activeSos": activeSos,
    "routeDeviationAlerts": routeDeviationAlerts,
    "suspectedFraud": suspectedFraud,
  };
    WireValidator.requireValid("SafetySummary", json);
    return json;
  }
}

