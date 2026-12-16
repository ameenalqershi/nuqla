// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'captain.dart';
import 'money.dart';
final class CaptainAdminSummary {
  const CaptainAdminSummary({required this.captain, this.acceptanceBasisPoints, this.payable});
  final Captain captain;
  final int? acceptanceBasisPoints;
  final Money? payable;
  factory CaptainAdminSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainAdminSummary", json);
    return CaptainAdminSummary(
    captain: Captain.fromJson(json["captain"] as Map<String, dynamic>),
    acceptanceBasisPoints: json["acceptanceBasisPoints"] == null ? null : json["acceptanceBasisPoints"] as int,
    payable: json["payable"] == null ? null : Money.fromJson(json["payable"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "captain": captain.toJson(),
    if (acceptanceBasisPoints != null) "acceptanceBasisPoints": acceptanceBasisPoints!,
    if (payable != null) "payable": payable!.toJson(),
  };
    WireValidator.requireValid("CaptainAdminSummary", json);
    return json;
  }
}

