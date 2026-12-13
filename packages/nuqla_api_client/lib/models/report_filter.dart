// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class ReportFilter {
  const ReportFilter({required this.from, required this.to, this.cityId, this.categoryId, this.paymentMethodId, this.status});
  final DateTime from;
  final DateTime to;
  final String? cityId;
  final String? categoryId;
  final String? paymentMethodId;
  final String? status;
  factory ReportFilter.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReportFilter", json);
    return ReportFilter(
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
    categoryId: json["categoryId"] == null ? null : json["categoryId"] as String,
    paymentMethodId: json["paymentMethodId"] == null ? null : json["paymentMethodId"] as String,
    status: json["status"] == null ? null : json["status"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
    if (cityId != null) "cityId": cityId!,
    if (categoryId != null) "categoryId": categoryId!,
    if (paymentMethodId != null) "paymentMethodId": paymentMethodId!,
    if (status != null) "status": status!,
  };
    WireValidator.requireValid("ReportFilter", json);
    return json;
  }
}

