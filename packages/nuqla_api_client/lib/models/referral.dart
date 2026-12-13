// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Referral {
  const Referral({required this.code, required this.shareUrl});
  final String code;
  final String shareUrl;
  factory Referral.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Referral", json);
    return Referral(
    code: json["code"] as String,
    shareUrl: json["shareUrl"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "code": code,
    "shareUrl": shareUrl,
  };
    WireValidator.requireValid("Referral", json);
    return json;
  }
}

