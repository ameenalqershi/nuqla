// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'address.dart';
final class AddressPage {
  const AddressPage({required this.items, this.nextCursor});
  final List<Address> items;
  final String? nextCursor;
  factory AddressPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AddressPage", json);
    return AddressPage(
    items: (json["items"] as List<dynamic>).map((e) => Address.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("AddressPage", json);
    return json;
  }
}

