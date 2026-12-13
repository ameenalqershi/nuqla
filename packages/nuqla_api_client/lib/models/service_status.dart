// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class ServiceStatus {
  const ServiceStatus({required this.serviceName, required this.status});
  final String serviceName;
  final String status;
  factory ServiceStatus.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ServiceStatus", json);
    return ServiceStatus(
    serviceName: json["serviceName"] as String,
    status: json["status"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "serviceName": serviceName,
    "status": status,
  };
    WireValidator.requireValid("ServiceStatus", json);
    return json;
  }
}

