// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class LedgerEntry {
  const LedgerEntry({required this.id, required this.amount, required this.direction, required this.kind, required this.referenceId, required this.occurredAt, this.referenceNumber, this.description});
  final String id;
  final Money amount;
  final String direction;
  final String kind;
  final String referenceId;
  final DateTime occurredAt;
  final String? referenceNumber;
  final String? description;
  factory LedgerEntry.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("LedgerEntry", json);
    return LedgerEntry(
    id: json["id"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    direction: json["direction"] as String,
    kind: json["kind"] as String,
    referenceId: json["referenceId"] as String,
    occurredAt: DateTime.parse(json["occurredAt"] as String),
    referenceNumber: json["referenceNumber"] == null ? null : json["referenceNumber"] as String,
    description: json["description"] == null ? null : json["description"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "amount": amount.toJson(),
    "direction": direction,
    "kind": kind,
    "referenceId": referenceId,
    "occurredAt": occurredAt.toUtc().toIso8601String(),
    if (referenceNumber != null) "referenceNumber": referenceNumber!,
    if (description != null) "description": description!,
  };
    WireValidator.requireValid("LedgerEntry", json);
    return json;
  }
}

