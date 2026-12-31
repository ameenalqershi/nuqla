import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart' show Glass;
import '../geography/zone_demand.dart';
import '../shell/screen_feature.dart';
import '../shell/screen_shell.dart';
import 'street_map.dart';
import 'street_painter.dart';

/// Real streets on the drawn maps that no Google map stands on: the home screens, offers,
/// the search for a captain, a finished trip, waiting riders and the fleet.
final class MapScreens extends ScreenFeature {
  const MapScreens(this.shell, this.scenes);

  final ScreenShell shell;

  /// The scene of each map. A null scene leaves only the streets.
  final Map<String, MapScene? Function()> scenes;

  /// Where to look before anything is known: the middle of Sana'a.
  static const _start = GeoPoint(latitude: 15.3540, longitude: 44.2060);

  /// What the cards of each screen cover.
  static final _covered = {
    'rider-home-map-02': const EdgeInsets.only(top: 105, bottom: 70),
    for (final n in ['04', '05', '06']) 'rider-fare-map-$n': const EdgeInsets.only(top: 80, bottom: 85),
    'rider-settings-map-30': const EdgeInsets.only(top: 110, bottom: 330),
    'rider-search-map-32': const EdgeInsets.only(top: 60, bottom: 30),
    'rider-history-map-09': EdgeInsets.zero,
    'captain-home-map-01': const EdgeInsets.only(top: 180, bottom: 30),
    'captain-offer-map-02': const EdgeInsets.only(top: 60, bottom: 60),
    'captain-demand-map-10': const EdgeInsets.only(top: 165, bottom: 205),
    'control-fleet-map-02': const EdgeInsets.only(top: 175, bottom: 205),
    'control-trip-map-04': EdgeInsets.zero,
  };

  @override
  Widget? mapSlot(BuildContext context, String key, Container original) {
    final scene = scenes[key];
    if (scene == null) return null;
    return SizedBox(
      width: original.constraints!.maxWidth,
      height: original.constraints!.maxHeight,
      child: StreetMap(
        key: ValueKey(key),
        scene: scene() ?? const MapScene(around: _start),
        padding: _covered[key] ?? EdgeInsets.zero,
      ),
    );
  }
}

MapScene? selfScene(GeoPoint? at) => at == null ? null : MapScene(self: at);

/// Both ends of a trip.
MapScene? tripScene(Trip? trip, {bool waits = false}) => trip == null
    ? null
    : endsScene(trip.pickup, trip.destination, waits: waits);

MapScene endsScene(Address from, Address to, {GeoPoint? self, bool waits = false}) => MapScene(
  self: self,
  pickup: from.point,
  destination: to.point,
  from: from.label,
  to: to.label,
  waits: waits,
);

const _tones = {'high': Color(0xFFE5342B), 'balanced': Glass.dot, 'low': Color(0xFF8E8E96)};

/// The areas of one city, because two cities do not fit one picture: the busiest, or [near] me.
MapScene? zonesScene(List<ZoneDemand>? zones, {GeoPoint? self, bool captains = false}) {
  final placed = [
    for (final z in rankedZones(zones ?? const []))
      if (z.center != null) z,
  ];
  if (placed.isEmpty) return selfScene(self);
  final first = captains
      ? placed.reduce((a, b) => b.availableCaptains > a.availableCaptains ? b : a).center!
      : self ?? placed.first.center!;
  return MapScene(
    self: self,
    closest: .06,
    zones: [
      for (final z in placed)
        if ((z.center!.latitude - first.latitude).abs() < .3 && (z.center!.longitude - first.longitude).abs() < .3)
          MapZone(
            captains ? '${z.zoneName}: ${z.availableCaptains} متاح' : z.zoneName,
            z.center!,
            _tones[z.demand] ?? _tones['low']!,
          ),
    ],
  );
}
