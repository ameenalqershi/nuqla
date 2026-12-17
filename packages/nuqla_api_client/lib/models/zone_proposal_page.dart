// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'zone_proposal.dart';
final class ZoneProposalPage {
  const ZoneProposalPage({required this.items, this.nextCursor});
  final List<ZoneProposal> items;
  final String? nextCursor;
  factory ZoneProposalPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ZoneProposalPage", json);
    return ZoneProposalPage(
    items: (json["items"] as List<dynamic>).map((e) => ZoneProposal.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ZoneProposalPage", json);
    return json;
  }
}

