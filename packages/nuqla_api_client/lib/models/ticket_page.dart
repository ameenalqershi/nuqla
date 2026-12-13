// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'ticket.dart';
final class TicketPage {
  const TicketPage({required this.items, this.nextCursor});
  final List<Ticket> items;
  final String? nextCursor;
  factory TicketPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TicketPage", json);
    return TicketPage(
    items: (json["items"] as List<dynamic>).map((e) => Ticket.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("TicketPage", json);
    return json;
  }
}

