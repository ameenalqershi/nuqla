// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'daily_earnings.dart';
import 'money.dart';
final class Earnings {
  const Earnings({required this.gross, required this.commission, required this.net, required this.trips, required this.onlineMinutes, this.netChangeBasisPoints, this.tripsChangeBasisPoints, required this.daily, required this.from, required this.to});
  final Money gross;
  final Money commission;
  final Money net;
  final int trips;
  final int onlineMinutes;
  final int? netChangeBasisPoints;
  final int? tripsChangeBasisPoints;
  final List<DailyEarnings> daily;
  final DateTime from;
  final DateTime to;
  factory Earnings.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Earnings", json);
    return Earnings(
    gross: Money.fromJson(json["gross"] as Map<String, dynamic>),
    commission: Money.fromJson(json["commission"] as Map<String, dynamic>),
    net: Money.fromJson(json["net"] as Map<String, dynamic>),
    trips: json["trips"] as int,
    onlineMinutes: json["onlineMinutes"] as int,
    netChangeBasisPoints: json["netChangeBasisPoints"] == null ? null : json["netChangeBasisPoints"] as int,
    tripsChangeBasisPoints: json["tripsChangeBasisPoints"] == null ? null : json["tripsChangeBasisPoints"] as int,
    daily: (json["daily"] as List<dynamic>).map((e) => DailyEarnings.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "gross": gross.toJson(),
    "commission": commission.toJson(),
    "net": net.toJson(),
    "trips": trips,
    "onlineMinutes": onlineMinutes,
    if (netChangeBasisPoints != null) "netChangeBasisPoints": netChangeBasisPoints!,
    if (tripsChangeBasisPoints != null) "tripsChangeBasisPoints": tripsChangeBasisPoints!,
    "daily": daily.map((e) => e.toJson()).toList(growable: false),
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("Earnings", json);
    return json;
  }
}

