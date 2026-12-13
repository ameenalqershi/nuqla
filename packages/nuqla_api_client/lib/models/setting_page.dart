// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'setting.dart';
final class SettingPage {
  const SettingPage({required this.items, this.nextCursor});
  final List<Setting> items;
  final String? nextCursor;
  factory SettingPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SettingPage", json);
    return SettingPage(
    items: (json["items"] as List<dynamic>).map((e) => Setting.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("SettingPage", json);
    return json;
  }
}

