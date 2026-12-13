// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'staff.dart';
final class StaffPage {
  const StaffPage({required this.items, this.nextCursor});
  final List<Staff> items;
  final String? nextCursor;
  factory StaffPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StaffPage", json);
    return StaffPage(
    items: (json["items"] as List<dynamic>).map((e) => Staff.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("StaffPage", json);
    return json;
  }
}

