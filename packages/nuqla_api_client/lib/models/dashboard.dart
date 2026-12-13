// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'metric.dart';
final class Dashboard {
  const Dashboard({required this.metrics, required this.generatedAt});
  final List<Metric> metrics;
  final DateTime generatedAt;
  factory Dashboard.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Dashboard", json);
    return Dashboard(
    metrics: (json["metrics"] as List<dynamic>).map((e) => Metric.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    generatedAt: DateTime.parse(json["generatedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "metrics": metrics.map((e) => e.toJson()).toList(growable: false),
    "generatedAt": generatedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("Dashboard", json);
    return json;
  }
}

