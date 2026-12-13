// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class ContactTarget {
  const ContactTarget({required this.party});
  final String party;
  factory ContactTarget.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ContactTarget", json);
    return ContactTarget(
    party: json["party"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "party": party,
  };
    WireValidator.requireValid("ContactTarget", json);
    return json;
  }
}

