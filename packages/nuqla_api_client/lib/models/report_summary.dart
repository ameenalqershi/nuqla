// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'metric.dart';
final class ReportSummary {
  const ReportSummary({required this.kind, required this.metrics, required this.series, required this.from, required this.to});
  final String kind;
  final List<Metric> metrics;
  final List<Metric> series;
  final DateTime from;
  final DateTime to;
  factory ReportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReportSummary", json);
    return ReportSummary(
    kind: json["kind"] as String,
    metrics: (json["metrics"] as List<dynamic>).map((e) => Metric.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    series: (json["series"] as List<dynamic>).map((e) => Metric.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "kind": kind,
    "metrics": metrics.map((e) => e.toJson()).toList(growable: false),
    "series": series.map((e) => e.toJson()).toList(growable: false),
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ReportSummary", json);
    return json;
  }
}

