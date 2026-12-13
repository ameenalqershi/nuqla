// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'captain.dart';
import 'money.dart';
final class CaptainAdminSummary {
  const CaptainAdminSummary({required this.captain, required this.acceptanceBasisPoints, required this.payable});
  final Captain captain;
  final int acceptanceBasisPoints;
  final Money payable;
  factory CaptainAdminSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainAdminSummary", json);
    return CaptainAdminSummary(
    captain: Captain.fromJson(json["captain"] as Map<String, dynamic>),
    acceptanceBasisPoints: json["acceptanceBasisPoints"] as int,
    payable: Money.fromJson(json["payable"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "captain": captain.toJson(),
    "acceptanceBasisPoints": acceptanceBasisPoints,
    "payable": payable.toJson(),
  };
    WireValidator.requireValid("CaptainAdminSummary", json);
    return json;
  }
}

