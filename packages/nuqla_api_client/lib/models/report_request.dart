// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class ReportRequest {
  const ReportRequest({required this.kind, required this.from, required this.to, this.zoneId, this.status, this.cityId, this.categoryId, this.paymentMethodId, this.exportFormat});
  final String kind;
  final DateTime from;
  final DateTime to;
  final String? zoneId;
  final String? status;
  final String? cityId;
  final String? categoryId;
  final String? paymentMethodId;
  final String? exportFormat;
  factory ReportRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReportRequest", json);
    return ReportRequest(
    kind: json["kind"] as String,
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
    zoneId: json["zoneId"] == null ? null : json["zoneId"] as String,
    status: json["status"] == null ? null : json["status"] as String,
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
    categoryId: json["categoryId"] == null ? null : json["categoryId"] as String,
    paymentMethodId: json["paymentMethodId"] == null ? null : json["paymentMethodId"] as String,
    exportFormat: json["exportFormat"] == null ? null : json["exportFormat"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "kind": kind,
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
    if (zoneId != null) "zoneId": zoneId!,
    if (status != null) "status": status!,
    if (cityId != null) "cityId": cityId!,
    if (categoryId != null) "categoryId": categoryId!,
    if (paymentMethodId != null) "paymentMethodId": paymentMethodId!,
    if (exportFormat != null) "exportFormat": exportFormat!,
  };
    WireValidator.requireValid("ReportRequest", json);
    return json;
  }
}

