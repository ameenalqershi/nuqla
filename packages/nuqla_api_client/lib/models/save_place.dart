// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'address.dart';
final class SavePlace {
  const SavePlace({required this.label, required this.kind, required this.address});
  final String label;
  final String kind;
  final Address address;
  factory SavePlace.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SavePlace", json);
    return SavePlace(
    label: json["label"] as String,
    kind: json["kind"] as String,
    address: Address.fromJson(json["address"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "label": label,
    "kind": kind,
    "address": address.toJson(),
  };
    WireValidator.requireValid("SavePlace", json);
    return json;
  }
}

