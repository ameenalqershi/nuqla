// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'withdrawal.dart';
final class WithdrawalPage {
  const WithdrawalPage({required this.items, this.nextCursor});
  final List<Withdrawal> items;
  final String? nextCursor;
  factory WithdrawalPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("WithdrawalPage", json);
    return WithdrawalPage(
    items: (json["items"] as List<dynamic>).map((e) => Withdrawal.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("WithdrawalPage", json);
    return json;
  }
}

