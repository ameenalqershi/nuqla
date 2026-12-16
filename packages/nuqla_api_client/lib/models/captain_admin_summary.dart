// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'captain.dart';
import 'money.dart';
final class CaptainAdminSummary {
  const CaptainAdminSummary({required this.captain, this.acceptanceBasisPoints, this.payable, this.nationalNumber});
  final Captain captain;
  final int? acceptanceBasisPoints;
  final Money? payable;
  final String? nationalNumber;
  factory CaptainAdminSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainAdminSummary", json);
    return CaptainAdminSummary(
    captain: Captain.fromJson(json["captain"] as Map<String, dynamic>),
    acceptanceBasisPoints: json["acceptanceBasisPoints"] == null ? null : json["acceptanceBasisPoints"] as int,
    payable: json["payable"] == null ? null : Money.fromJson(json["payable"] as Map<String, dynamic>),
    nationalNumber: json["nationalNumber"] == null ? null : json["nationalNumber"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "captain": captain.toJson(),
    if (acceptanceBasisPoints != null) "acceptanceBasisPoints": acceptanceBasisPoints!,
    if (payable != null) "payable": payable!.toJson(),
    if (nationalNumber != null) "nationalNumber": nationalNumber!,
  };
    WireValidator.requireValid("CaptainAdminSummary", json);
    return json;
  }
}

