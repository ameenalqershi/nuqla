// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'report_row.dart';
final class ReportRowPage {
  const ReportRowPage({required this.items, this.nextCursor});
  final List<ReportRow> items;
  final String? nextCursor;
  factory ReportRowPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReportRowPage", json);
    return ReportRowPage(
    items: (json["items"] as List<dynamic>).map((e) => ReportRow.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ReportRowPage", json);
    return json;
  }
}

