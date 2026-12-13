// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Metric {
  const Metric({required this.key, required this.value, required this.unit});
  final String key;
  final double value;
  final String unit;
  factory Metric.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Metric", json);
    return Metric(
    key: json["key"] as String,
    value: (json["value"] as num).toDouble(),
    unit: json["unit"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "key": key,
    "value": value,
    "unit": unit,
  };
    WireValidator.requireValid("Metric", json);
    return json;
  }
}

