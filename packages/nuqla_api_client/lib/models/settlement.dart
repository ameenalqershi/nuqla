// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class Settlement {
  const Settlement({required this.id, required this.captainId, required this.gross, required this.commission, required this.net, required this.status, required this.version, required this.cashCollected, required this.periodFrom, required this.periodTo, required this.referenceNumber});
  final String id;
  final String captainId;
  final Money gross;
  final Money commission;
  final Money net;
  final String status;
  final int version;
  final Money cashCollected;
  final DateTime periodFrom;
  final DateTime periodTo;
  final String referenceNumber;
  factory Settlement.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Settlement", json);
    return Settlement(
    id: json["id"] as String,
    captainId: json["captainId"] as String,
    gross: Money.fromJson(json["gross"] as Map<String, dynamic>),
    commission: Money.fromJson(json["commission"] as Map<String, dynamic>),
    net: Money.fromJson(json["net"] as Map<String, dynamic>),
    status: json["status"] as String,
    version: json["version"] as int,
    cashCollected: Money.fromJson(json["cashCollected"] as Map<String, dynamic>),
    periodFrom: DateTime.parse(json["periodFrom"] as String),
    periodTo: DateTime.parse(json["periodTo"] as String),
    referenceNumber: json["referenceNumber"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "captainId": captainId,
    "gross": gross.toJson(),
    "commission": commission.toJson(),
    "net": net.toJson(),
    "status": status,
    "version": version,
    "cashCollected": cashCollected.toJson(),
    "periodFrom": periodFrom.toUtc().toIso8601String(),
    "periodTo": periodTo.toUtc().toIso8601String(),
    "referenceNumber": referenceNumber,
  };
    WireValidator.requireValid("Settlement", json);
    return json;
  }
}

