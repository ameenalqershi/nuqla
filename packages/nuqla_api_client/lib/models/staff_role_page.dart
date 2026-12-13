// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'staff_role.dart';
final class StaffRolePage {
  const StaffRolePage({required this.items, this.nextCursor});
  final List<StaffRole> items;
  final String? nextCursor;
  factory StaffRolePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StaffRolePage", json);
    return StaffRolePage(
    items: (json["items"] as List<dynamic>).map((e) => StaffRole.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("StaffRolePage", json);
    return json;
  }
}

