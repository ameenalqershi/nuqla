// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'audit_event.dart';
final class AuditEventPage {
  const AuditEventPage({required this.items, this.nextCursor});
  final List<AuditEvent> items;
  final String? nextCursor;
  factory AuditEventPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AuditEventPage", json);
    return AuditEventPage(
    items: (json["items"] as List<dynamic>).map((e) => AuditEvent.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("AuditEventPage", json);
    return json;
  }
}

