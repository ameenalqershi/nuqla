// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class CollectionChannel {
  const CollectionChannel({required this.method, required this.name, this.beneficiary, this.account, this.address, this.hours});
  final String method;
  final String name;
  final String? beneficiary;
  final String? account;
  final String? address;
  final String? hours;
  factory CollectionChannel.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CollectionChannel", json);
    return CollectionChannel(
    method: json["method"] as String,
    name: json["name"] as String,
    beneficiary: json["beneficiary"] == null ? null : json["beneficiary"] as String,
    account: json["account"] == null ? null : json["account"] as String,
    address: json["address"] == null ? null : json["address"] as String,
    hours: json["hours"] == null ? null : json["hours"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "method": method,
    "name": name,
    if (beneficiary != null) "beneficiary": beneficiary!,
    if (account != null) "account": account!,
    if (address != null) "address": address!,
    if (hours != null) "hours": hours!,
  };
    WireValidator.requireValid("CollectionChannel", json);
    return json;
  }
}

