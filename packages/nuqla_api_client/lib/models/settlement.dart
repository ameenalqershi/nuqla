// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'approval.dart';
import 'collection_channel.dart';
import 'money.dart';
final class Settlement {
  const Settlement({required this.id, required this.captainId, required this.gross, required this.commission, required this.net, required this.status, required this.version, required this.cashCollected, required this.periodFrom, required this.periodTo, required this.referenceNumber, this.captainName, this.collectionMethod, this.externalReference, this.paidAt, this.pendingApproval, this.collectionChannels, this.discount, this.bonus, this.due, this.dueTo});
  final String id;
  final String captainId;
  final Money gross;
  final Money commission;
  final Money net;
  final String status;
  final int version;
  final Money cashCollected;
  final DateTime periodFrom;
  final DateTime periodTo;
  final String referenceNumber;
  final String? captainName;
  final String? collectionMethod;
  final String? externalReference;
  final DateTime? paidAt;
  final Approval? pendingApproval;
  final List<CollectionChannel>? collectionChannels;
  final Money? discount;
  final Money? bonus;
  final Money? due;
  final String? dueTo;
  factory Settlement.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Settlement", json);
    return Settlement(
    id: json["id"] as String,
    captainId: json["captainId"] as String,
    gross: Money.fromJson(json["gross"] as Map<String, dynamic>),
    commission: Money.fromJson(json["commission"] as Map<String, dynamic>),
    net: Money.fromJson(json["net"] as Map<String, dynamic>),
    status: json["status"] as String,
    version: json["version"] as int,
    cashCollected: Money.fromJson(json["cashCollected"] as Map<String, dynamic>),
    periodFrom: DateTime.parse(json["periodFrom"] as String),
    periodTo: DateTime.parse(json["periodTo"] as String),
    referenceNumber: json["referenceNumber"] as String,
    captainName: json["captainName"] == null ? null : json["captainName"] as String,
    collectionMethod: json["collectionMethod"] == null ? null : json["collectionMethod"] as String,
    externalReference: json["externalReference"] == null ? null : json["externalReference"] as String,
    paidAt: json["paidAt"] == null ? null : DateTime.parse(json["paidAt"] as String),
    pendingApproval: json["pendingApproval"] == null ? null : Approval.fromJson(json["pendingApproval"] as Map<String, dynamic>),
    collectionChannels: json["collectionChannels"] == null ? null : (json["collectionChannels"] as List<dynamic>).map((e) => CollectionChannel.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    discount: json["discount"] == null ? null : Money.fromJson(json["discount"] as Map<String, dynamic>),
    bonus: json["bonus"] == null ? null : Money.fromJson(json["bonus"] as Map<String, dynamic>),
    due: json["due"] == null ? null : Money.fromJson(json["due"] as Map<String, dynamic>),
    dueTo: json["dueTo"] == null ? null : json["dueTo"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "captainId": captainId,
    "gross": gross.toJson(),
    "commission": commission.toJson(),
    "net": net.toJson(),
    "status": status,
    "version": version,
    "cashCollected": cashCollected.toJson(),
    "periodFrom": periodFrom.toUtc().toIso8601String(),
    "periodTo": periodTo.toUtc().toIso8601String(),
    "referenceNumber": referenceNumber,
    if (captainName != null) "captainName": captainName!,
    if (collectionMethod != null) "collectionMethod": collectionMethod!,
    if (externalReference != null) "externalReference": externalReference!,
    if (paidAt != null) "paidAt": paidAt!.toUtc().toIso8601String(),
    if (pendingApproval != null) "pendingApproval": pendingApproval!.toJson(),
    if (collectionChannels != null) "collectionChannels": collectionChannels!.map((e) => e.toJson()).toList(growable: false),
    if (discount != null) "discount": discount!.toJson(),
    if (bonus != null) "bonus": bonus!.toJson(),
    if (due != null) "due": due!.toJson(),
    if (dueTo != null) "dueTo": dueTo!,
  };
    WireValidator.requireValid("Settlement", json);
    return json;
  }
}

