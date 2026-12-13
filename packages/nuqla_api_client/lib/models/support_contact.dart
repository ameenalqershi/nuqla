// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class SupportContact {
  const SupportContact({this.phone, this.uri});
  final String? phone;
  final String? uri;
  factory SupportContact.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SupportContact", json);
    return SupportContact(
    phone: json["phone"] == null ? null : json["phone"] as String,
    uri: json["uri"] == null ? null : json["uri"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    if (phone != null) "phone": phone!,
    if (uri != null) "uri": uri!,
  };
    WireValidator.requireValid("SupportContact", json);
    return json;
  }
}

