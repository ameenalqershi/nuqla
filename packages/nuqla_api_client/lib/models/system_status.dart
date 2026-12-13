// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'service_status.dart';
final class SystemStatus {
  const SystemStatus({required this.status, required this.checkedAt, required this.services, required this.pendingJobs, this.lastIncidentSummary});
  final String status;
  final DateTime checkedAt;
  final List<ServiceStatus> services;
  final int pendingJobs;
  final String? lastIncidentSummary;
  factory SystemStatus.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SystemStatus", json);
    return SystemStatus(
    status: json["status"] as String,
    checkedAt: DateTime.parse(json["checkedAt"] as String),
    services: (json["services"] as List<dynamic>).map((e) => ServiceStatus.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    pendingJobs: json["pendingJobs"] as int,
    lastIncidentSummary: json["lastIncidentSummary"] == null ? null : json["lastIncidentSummary"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "status": status,
    "checkedAt": checkedAt.toUtc().toIso8601String(),
    "services": services.map((e) => e.toJson()).toList(growable: false),
    "pendingJobs": pendingJobs,
    if (lastIncidentSummary != null) "lastIncidentSummary": lastIncidentSummary!,
  };
    WireValidator.requireValid("SystemStatus", json);
    return json;
  }
}

