import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../device_location/google_trip_map.dart';
import 'street_map.dart';
import 'street_painter.dart';

/// The same two maps that Google draws with a key, drawn by the app without one.
Widget streetTripMap(TripMapFrame frame) => StreetMap(
  key: ValueKey(frame.tripId),
  scene: MapScene(
    car: frame.captain,
    pickup: frame.toPickup ? frame.target : null,
    destination: frame.toPickup ? null : frame.target,
    route: frame.points,
  ),
  padding: EdgeInsets.only(top: frame.top.toDouble(), bottom: frame.bottom.toDouble()),
);

/// The running trip while the captain's position is not confirmed.
Widget streetWaitingMap(Trip trip, {String note = 'بانتظار موقع السيارة'}) => StreetMap(
  key: ValueKey(trip.id),
  scene: MapScene(
    pickup: trip.status == 'inProgress' ? null : trip.pickup.point,
    destination: trip.status == 'inProgress' ? trip.destination.point : null,
  ),
  padding: const EdgeInsets.only(top: 140, bottom: 40),
  note: trip.status == 'arrived' ? null : note,
);

Widget streetPickupMap(GeoPoint anchor, GeoPoint? candidate, VoidCallback moving, ValueChanged<GeoPoint> selected) =>
    StreetMap(
      key: const ValueKey('street-pickup'),
      scene: MapScene(around: anchor),
      padding: const EdgeInsets.only(top: 185, bottom: 125),
      moving: moving,
      selected: selected,
    );
