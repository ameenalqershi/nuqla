// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'incident.dart';
final class IncidentPage {
  const IncidentPage({required this.items, this.nextCursor});
  final List<Incident> items;
  final String? nextCursor;
  factory IncidentPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("IncidentPage", json);
    return IncidentPage(
    items: (json["items"] as List<dynamic>).map((e) => Incident.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("IncidentPage", json);
    return json;
  }
}

