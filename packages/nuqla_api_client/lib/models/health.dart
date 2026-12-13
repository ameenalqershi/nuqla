// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Health {
  const Health({required this.status});
  final String status;
  factory Health.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Health", json);
    return Health(
    status: json["status"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "status": status,
  };
    WireValidator.requireValid("Health", json);
    return json;
  }
}

