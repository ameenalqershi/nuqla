import 'package:nuqla_api_client/nuqla_api_client.dart';

const demandLevels = {'high': 'طلب مرتفع', 'balanced': 'طلب متوسط', 'low': 'طلب منخفض'};

/// Busiest first; the names decide between equals so that rows do not jump.
List<ZoneDemand> rankedZones(List<ZoneDemand> zones) {
  final order = demandLevels.keys.toList();
  return [...zones]..sort((a, b) {
    for (final difference in [order.indexOf(a.demand) - order.indexOf(b.demand), b.pendingTrips - a.pendingTrips]) {
      if (difference != 0) return difference;
    }
    return a.zoneName.compareTo(b.zoneName);
  });
}
