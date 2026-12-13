// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'document.dart';
final class DocumentPage {
  const DocumentPage({required this.items, this.nextCursor});
  final List<Document> items;
  final String? nextCursor;
  factory DocumentPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DocumentPage", json);
    return DocumentPage(
    items: (json["items"] as List<dynamic>).map((e) => Document.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("DocumentPage", json);
    return json;
  }
}

