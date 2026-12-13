// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'address.dart';
final class SavedPlace {
  const SavedPlace({required this.id, required this.kind, required this.label, required this.address, required this.version});
  final String id;
  final String kind;
  final String label;
  final Address address;
  final int version;
  factory SavedPlace.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SavedPlace", json);
    return SavedPlace(
    id: json["id"] as String,
    kind: json["kind"] as String,
    label: json["label"] as String,
    address: Address.fromJson(json["address"] as Map<String, dynamic>),
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "kind": kind,
    "label": label,
    "address": address.toJson(),
    "version": version,
  };
    WireValidator.requireValid("SavedPlace", json);
    return json;
  }
}

