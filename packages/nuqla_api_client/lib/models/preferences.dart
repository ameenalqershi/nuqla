// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Preferences {
  const Preferences({required this.language, required this.pushEnabled, required this.marketingEnabled, this.autoTipBasisPoints});
  final String language;
  final bool pushEnabled;
  final bool marketingEnabled;
  final int? autoTipBasisPoints;
  factory Preferences.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Preferences", json);
    return Preferences(
    language: json["language"] as String,
    pushEnabled: json["pushEnabled"] as bool,
    marketingEnabled: json["marketingEnabled"] as bool,
    autoTipBasisPoints: json["autoTipBasisPoints"] == null ? null : json["autoTipBasisPoints"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "language": language,
    "pushEnabled": pushEnabled,
    "marketingEnabled": marketingEnabled,
    if (autoTipBasisPoints != null) "autoTipBasisPoints": autoTipBasisPoints!,
  };
    WireValidator.requireValid("Preferences", json);
    return json;
  }
}

