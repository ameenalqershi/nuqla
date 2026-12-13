// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'profile.dart';
final class ProfilePage {
  const ProfilePage({required this.items, this.nextCursor});
  final List<Profile> items;
  final String? nextCursor;
  factory ProfilePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ProfilePage", json);
    return ProfilePage(
    items: (json["items"] as List<dynamic>).map((e) => Profile.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ProfilePage", json);
    return json;
  }
}

