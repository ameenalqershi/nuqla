// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'fare_quote.dart';
import 'route_geometry.dart';
final class FareOptions {
  const FareOptions({required this.quotes, this.route});
  final List<FareQuote> quotes;
  final RouteGeometry? route;
  factory FareOptions.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FareOptions", json);
    return FareOptions(
    quotes: (json["quotes"] as List<dynamic>).map((e) => FareQuote.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    route: json["route"] == null ? null : RouteGeometry.fromJson(json["route"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "quotes": quotes.map((e) => e.toJson()).toList(growable: false),
    if (route != null) "route": route!.toJson(),
  };
    WireValidator.requireValid("FareOptions", json);
    return json;
  }
}

