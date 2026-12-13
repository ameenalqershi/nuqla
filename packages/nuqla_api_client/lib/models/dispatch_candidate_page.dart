// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'dispatch_candidate.dart';
final class DispatchCandidatePage {
  const DispatchCandidatePage({required this.items, this.nextCursor});
  final List<DispatchCandidate> items;
  final String? nextCursor;
  factory DispatchCandidatePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DispatchCandidatePage", json);
    return DispatchCandidatePage(
    items: (json["items"] as List<dynamic>).map((e) => DispatchCandidate.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("DispatchCandidatePage", json);
    return json;
  }
}

