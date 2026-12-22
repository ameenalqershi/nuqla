// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'daily_earnings.dart';
import 'money.dart';
final class OperationsDashboard {
  const OperationsDashboard({this.cityId, required this.cityName, required this.generatedAt, required this.todayTrips, this.tripChangeBasisPoints, required this.todayRevenue, this.revenueChangeBasisPoints, required this.availableCaptains, required this.pendingTrips, required this.openAlerts, required this.pendingCaptainReviews, required this.daily});
  final String? cityId;
  final String cityName;
  final DateTime generatedAt;
  final int todayTrips;
  final int? tripChangeBasisPoints;
  final Money todayRevenue;
  final int? revenueChangeBasisPoints;
  final int availableCaptains;
  final int pendingTrips;
  final int openAlerts;
  final int pendingCaptainReviews;
  final List<DailyEarnings> daily;
  factory OperationsDashboard.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("OperationsDashboard", json);
    return OperationsDashboard(
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
    cityName: json["cityName"] as String,
    generatedAt: DateTime.parse(json["generatedAt"] as String),
    todayTrips: json["todayTrips"] as int,
    tripChangeBasisPoints: json["tripChangeBasisPoints"] == null ? null : json["tripChangeBasisPoints"] as int,
    todayRevenue: Money.fromJson(json["todayRevenue"] as Map<String, dynamic>),
    revenueChangeBasisPoints: json["revenueChangeBasisPoints"] == null ? null : json["revenueChangeBasisPoints"] as int,
    availableCaptains: json["availableCaptains"] as int,
    pendingTrips: json["pendingTrips"] as int,
    openAlerts: json["openAlerts"] as int,
    pendingCaptainReviews: json["pendingCaptainReviews"] as int,
    daily: (json["daily"] as List<dynamic>).map((e) => DailyEarnings.fromJson(e as Map<String, dynamic>)).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    if (cityId != null) "cityId": cityId!,
    "cityName": cityName,
    "generatedAt": generatedAt.toUtc().toIso8601String(),
    "todayTrips": todayTrips,
    if (tripChangeBasisPoints != null) "tripChangeBasisPoints": tripChangeBasisPoints!,
    "todayRevenue": todayRevenue.toJson(),
    if (revenueChangeBasisPoints != null) "revenueChangeBasisPoints": revenueChangeBasisPoints!,
    "availableCaptains": availableCaptains,
    "pendingTrips": pendingTrips,
    "openAlerts": openAlerts,
    "pendingCaptainReviews": pendingCaptainReviews,
    "daily": daily.map((e) => e.toJson()).toList(growable: false),
  };
    WireValidator.requireValid("OperationsDashboard", json);
    return json;
  }
}

