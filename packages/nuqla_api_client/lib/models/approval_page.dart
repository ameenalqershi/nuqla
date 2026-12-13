// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'approval.dart';
final class ApprovalPage {
  const ApprovalPage({required this.items, this.nextCursor});
  final List<Approval> items;
  final String? nextCursor;
  factory ApprovalPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ApprovalPage", json);
    return ApprovalPage(
    items: (json["items"] as List<dynamic>).map((e) => Approval.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ApprovalPage", json);
    return json;
  }
}

