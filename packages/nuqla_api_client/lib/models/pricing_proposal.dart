// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'pricing_rule_input.dart';
final class PricingProposal {
  const PricingProposal({required this.id, required this.requesterId, this.requesterName, required this.input, required this.expiresAt});
  final String id;
  final String requesterId;
  final String? requesterName;
  final PricingRuleInput input;
  final DateTime expiresAt;
  factory PricingProposal.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PricingProposal", json);
    return PricingProposal(
    id: json["id"] as String,
    requesterId: json["requesterId"] as String,
    requesterName: json["requesterName"] == null ? null : json["requesterName"] as String,
    input: PricingRuleInput.fromJson(json["input"] as Map<String, dynamic>),
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "requesterId": requesterId,
    if (requesterName != null) "requesterName": requesterName!,
    "input": input.toJson(),
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("PricingProposal", json);
    return json;
  }
}

