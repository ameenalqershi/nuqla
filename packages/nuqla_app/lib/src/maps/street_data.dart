import 'dart:convert';
import 'dart:math' as math;
import 'dart:ui';
import 'package:flutter/services.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';

/// Main roads come first: motorways are 0 and streets between houses are 4.
final class StreetName {
  const StreetName(this.text, this.rank, this.at, this.angle, this.length);
  final String text;
  final int rank;
  final Offset at;
  final double angle, length;
}

final class PlaceName {
  const PlaceName(this.text, this.size, this.at);
  final String text;

  /// 0 for a district and 1 for a quarter.
  final int size;
  final Offset at;
}

/// One square of the city, so that only what is in view is drawn.
final class StreetTile {
  final roads = List.generate(5, (_) => Path());
  final names = <StreetName>[];
}

/// The streets of one city, made by tools/build-street-maps.py from open data.
///
/// Points on the map are in 1/100000 of a degree, east and south of the north-west corner. East is
/// narrowed by the latitude, so distances are the same in every direction.
final class StreetData {
  StreetData._(this._south, this._west, this._north, this._east) : _narrow = math.cos((_south + _north) / 2 * _degree);

  static const _degree = math.pi / 180 / 100000, tile = 800.0;
  static const _cities = {
    'sanaa': (15.24, 44.10, 15.49, 44.28),
    'aden': (12.74, 44.92, 12.92, 45.08),
    'taiz': (13.52, 43.92, 13.66, 44.12),
  };
  static final _loaded = <String, Future<StreetData>>{};

  final int _south, _west, _north, _east;
  final double _narrow;
  final tiles = <(int, int), StreetTile>{};
  final water = Path(), green = Path();
  final places = <PlaceName>[];

  Rect get bounds => Offset.zero & Size((_east - _west) * _narrow, (_north - _south).toDouble());

  /// The city around [point], or null where the app has no streets.
  static Future<StreetData>? around(GeoPoint point) {
    for (final MapEntry(:key, value: (south, west, north, east)) in _cities.entries) {
      if (point.latitude > south && point.latitude < north && point.longitude > west && point.longitude < east) {
        return _loaded[key] ??= rootBundle
            .load('packages/nuqla_app/assets/maps/$key.map')
            .then((bytes) => StreetData.read(bytes.buffer.asUint8List(bytes.offsetInBytes, bytes.lengthInBytes)));
      }
    }
    return null;
  }

  /// A map without streets, for a place outside the three cities.
  factory StreetData.empty(GeoPoint point) {
    final lat = (point.latitude * 100000).round(), lng = (point.longitude * 100000).round();
    return StreetData._(lat - 20000, lng - 20000, lat + 20000, lng + 20000);
  }

  Offset at(GeoPoint p) => Offset((p.longitude * 100000 - _west) * _narrow, _north - p.latitude * 100000);

  GeoPoint point(Offset o) =>
      GeoPoint(latitude: (_north - o.dy) / 100000, longitude: (o.dx / _narrow + _west) / 100000);

  /// How many units one metre is.
  static const metre = 100000 / 111320;

  factory StreetData.read(Uint8List bytes) {
    final r = _Reader(bytes);
    if (r.number() != 1) throw const FormatException('Unknown street map');
    final map = StreetData._(r.signed(), r.signed(), r.signed(), r.signed());
    final names = ['', for (var i = r.number(); i > 0; i--) r.text()];
    Offset next() {
      r.lat += r.signed();
      r.lng += r.signed();
      return Offset((r.lng - map._west) * map._narrow, (map._north - r.lat).toDouble());
    }

    for (var i = r.number(); i > 0; i--) {
      final path = r.number() == 0 ? map.water : map.green;
      path.addPolygon([for (var n = r.number(); n > 0; n--) next()], true);
    }
    for (var i = r.number(); i > 0; i--) {
      final rank = r.number() & 7, name = names[r.number()];
      final points = [for (var n = r.number(); n > 0; n--) next()], first = points.first;
      final tile = map.tiles.putIfAbsent((first.dx ~/ StreetData.tile, first.dy ~/ StreetData.tile), StreetTile.new);
      tile.roads[rank].addPolygon(points, false);
      if (name.isEmpty) continue;
      // The name lies along the longest straight part.
      var best = (points[0], points[1]);
      for (var k = 1; k < points.length; k++) {
        if ((points[k] - points[k - 1]).distance > (best.$2 - best.$1).distance) best = (points[k - 1], points[k]);
      }
      final way = best.$2 - best.$1;
      var angle = way.direction;
      if (angle.abs() > math.pi / 2) angle += angle > 0 ? -math.pi : math.pi;
      tile.names.add(StreetName(name, rank, best.$1 + way / 2, angle, way.distance));
    }
    for (var i = r.number(); i > 0; i--) {
      final size = r.number(), name = names[r.number()];
      r.number();
      map.places.add(PlaceName(name, size, next()));
    }
    for (final tile in map.tiles.values) {
      tile.names.sort((a, b) => a.rank != b.rank ? a.rank - b.rank : b.length.compareTo(a.length));
    }
    return map;
  }
}

final class _Reader {
  _Reader(this.bytes);
  final Uint8List bytes;
  int _at = 0, lat = 0, lng = 0;

  int number() {
    var value = 0, shift = 0;
    while (true) {
      final byte = bytes[_at++];
      value |= (byte & 127) << shift;
      if (byte < 128) return value;
      shift += 7;
    }
  }

  int signed() {
    final value = number();
    return value.isEven ? value ~/ 2 : -(value ~/ 2) - 1;
  }

  String text() {
    final length = number();
    return utf8.decode(Uint8List.sublistView(bytes, _at, _at += length));
  }
}
