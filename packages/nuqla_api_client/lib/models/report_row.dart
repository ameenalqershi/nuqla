// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'metric.dart';
final class ReportRow {
  const ReportRow({required this.id, required this.label, required this.metrics});
  final String id;
  final String label;
  final List<Metric> metrics;
  factory ReportRow.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReportRow", json);
    return ReportRow(
    id: json["id"] as String,
    label: json["label"] as String,
    metrics: (json["metrics"] as List<dynamic>).map((e) => Metric.fromJson(e as Map<String, dynamic>)).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "label": label,
    "metrics": metrics.map((e) => e.toJson()).toList(growable: false),
  };
    WireValidator.requireValid("ReportRow", json);
    return json;
  }
}

