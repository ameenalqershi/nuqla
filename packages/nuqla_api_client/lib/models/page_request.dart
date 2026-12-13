// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class PageRequest {
  const PageRequest({this.cursor, required this.limit});
  final String? cursor;
  final int limit;
  factory PageRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PageRequest", json);
    return PageRequest(
    cursor: json["cursor"] == null ? null : json["cursor"] as String,
    limit: json["limit"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    if (cursor != null) "cursor": cursor!,
    "limit": limit,
  };
    WireValidator.requireValid("PageRequest", json);
    return json;
  }
}

