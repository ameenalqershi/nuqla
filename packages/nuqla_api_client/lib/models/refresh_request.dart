// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class RefreshRequest {
  const RefreshRequest({required this.refreshToken});
  final String refreshToken;
  factory RefreshRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RefreshRequest", json);
    return RefreshRequest(
    refreshToken: json["refreshToken"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "refreshToken": refreshToken,
  };
    WireValidator.requireValid("RefreshRequest", json);
    return json;
  }
}

