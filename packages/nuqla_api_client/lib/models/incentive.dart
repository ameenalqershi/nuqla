// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class Incentive {
  const Incentive({required this.id, required this.title, required this.reward, required this.progress, required this.target, required this.expiresAt, this.tier});
  final String id;
  final String title;
  final Money reward;
  final int progress;
  final int target;
  final DateTime expiresAt;
  final String? tier;
  factory Incentive.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Incentive", json);
    return Incentive(
    id: json["id"] as String,
    title: json["title"] as String,
    reward: Money.fromJson(json["reward"] as Map<String, dynamic>),
    progress: json["progress"] as int,
    target: json["target"] as int,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    tier: json["tier"] == null ? null : json["tier"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "title": title,
    "reward": reward.toJson(),
    "progress": progress,
    "target": target,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    if (tier != null) "tier": tier!,
  };
    WireValidator.requireValid("Incentive", json);
    return json;
  }
}

