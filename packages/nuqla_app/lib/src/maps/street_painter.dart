import 'dart:math' as math;
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'street_data.dart';

/// An area with waiting riders: the busier, the redder.
final class MapZone {
  const MapZone(this.name, this.center, this.color);
  final String name;
  final GeoPoint center;
  final Color color;
}

/// What one screen shows on its map.
final class MapScene {
  const MapScene({
    this.around,
    this.self,
    this.pickup,
    this.destination,
    this.car,
    this.route = const [],
    this.zones = const [],
    this.waits = false,
    this.from,
    this.to,
    this.closest,
  });

  /// Only where to look: nothing is drawn there.
  final GeoPoint? around;
  final GeoPoint? self, pickup, destination, car;
  final List<GeoPoint> route;
  final List<MapZone> zones;

  /// The pickup beats while a captain is looked for.
  final bool waits;
  final double? closest;

  /// The names under the two pins.
  final String? from, to;

  bool same(MapScene other) {
    final mine = points, others = other.points;
    if (waits != other.waits || from != other.from || to != other.to || mine.length != others.length || zones.length != other.zones.length) return false;
    if ((car == null) != (other.car == null) || (route.isEmpty) != (other.route.isEmpty)) return false;
    for (var i = 0; i < mine.length; i++) {
      if (!at(mine[i], others[i])) return false;
    }
    for (var i = 0; i < zones.length; i++) {
      if (zones[i].name != other.zones[i].name || zones[i].color != other.zones[i].color) return false;
    }
    return true;
  }

  static bool at(GeoPoint a, GeoPoint b) => a.latitude == b.latitude && a.longitude == b.longitude;

  bool get pulses => waits || self != null;

  /// The first one decides which city is drawn.
  List<GeoPoint> get points => [
    ?self,
    ?pickup,
    ?destination,
    ?car,
    ...route,
    for (final z in zones) z.center,
    if (self == null && pickup == null && car == null && zones.isEmpty) ?around,
  ];
}

/// The middle of the picture and how many pixels one unit takes.
final class MapView {
  const MapView(this.center, this.scale);
  final Offset center;
  final double scale;

  Offset toScreen(Offset p, Size size) => (p - center) * scale + size.center(Offset.zero);
  Offset toMap(Offset p, Size size) => (p - size.center(Offset.zero)) / scale + center;

  static MapView lerp(MapView a, MapView b, double t) => MapView(
    Offset.lerp(a.center, b.center, t)!,
    math.exp(math.log(a.scale) + (math.log(b.scale) - math.log(a.scale)) * t),
  );
}

final class StreetPainter extends CustomPainter {
  StreetPainter({
    required this.data,
    required this.scene,
    required this.view,
    required this.car,
    required this.heading,
    required this.pin,
    required this.padding,
    required this.pulse,
  }) : super(repaint: pulse);

  final StreetData data;
  final MapScene scene;
  final MapView view;
  final Offset? car;
  final double heading;
  final Offset? pin;
  final EdgeInsets padding;
  final Animation<double> pulse;

  // The colours of the drawn map.
  static const land = Color(0xFFF6F2E8);
  static const _edge = Color(0xFFDCE3E6), _road = Color(0xFFFFFFFF), _main = Color(0xFFFFF3D6);
  static const _mainEdge = Color(0xFFE9D7A6), _waterTone = Color(0xFFBFE0EA), _greenTone = Color(0xFFD3E6D6);
  static const _teal = Color(0xFF00B39F), _deep = Color(0xFF00897B), _ink = Color(0xFF0B1B3B), _quiet = Color(0xFF607586);

  /// How wide each rank is, in units, and never thinner than so many pixels.
  static const _wide = [22.0, 18.0, 14.0, 10.0, 6.0], _thin = [3.0, 2.6, 2.0, 1.4, .7];

  /// Below this scale a rank is left out.
  static const _shows = [0.0, 0.0, .03, .07, .2];

  static const _halo = Shadow(color: Color(0xFFFFFFFF), blurRadius: 3);
  static final _texts = <(String, double, Color, bool), TextPainter>{};

  static TextPainter _text(String text, double size, Color color, {bool strong = false}) {
    if (_texts.length > 600) _texts.clear();
    return _texts[(text, size, color, strong)] ??= TextPainter(
      text: TextSpan(
        text: text,
        style: TextStyle(
          fontFamily: 'Tajawal',
          fontSize: size,
          height: 1.2,
          color: color,
          fontWeight: strong ? FontWeight.w700 : FontWeight.w500,
          shadows: const [_halo, _halo, _halo],
        ),
      ),
      textDirection: TextDirection.rtl,
      maxLines: 1,
    )..layout();
  }

  @override
  void paint(Canvas canvas, Size size) {
    canvas.drawRect(Offset.zero & size, Paint()..color = land);
    final seen = Rect.fromPoints(view.toMap(Offset.zero, size), view.toMap(size.bottomRight(Offset.zero), size));
    final tiles = _tiles(seen);
    canvas.save();
    canvas.translate(size.width / 2, size.height / 2);
    canvas.scale(view.scale);
    canvas.translate(-view.center.dx, -view.center.dy);
    canvas.drawPath(data.green, Paint()..color = _greenTone);
    canvas.drawPath(data.water, Paint()..color = _waterTone);
    _roads(canvas, tiles);
    _route(canvas);
    canvas.restore();
    final credit = _creditAt(size), taken = [credit & _credit.size];
    _markers(canvas, size, taken);
    _names(canvas, size, tiles, taken);
    _credit.paint(canvas, credit);
  }

  List<StreetTile> _tiles(Rect seen) {
    // A road belongs to the square it starts in, so its neighbours are looked at too.
    int cell(double v) => (v / StreetData.tile).floor();
    return [
      for (var x = cell(seen.left) - 1; x <= cell(seen.right) + 1; x++)
        for (var y = cell(seen.top) - 1; y <= cell(seen.bottom) + 1; y++) ?data.tiles[(x, y)],
    ];
  }

  void _roads(Canvas canvas, List<StreetTile> tiles) {
    Paint line(double width, Color color) => Paint()
      ..style = PaintingStyle.stroke
      ..strokeCap = StrokeCap.round
      ..strokeJoin = StrokeJoin.round
      ..strokeWidth = width
      ..color = color;
    for (final edge in const [true, false]) {
      for (var rank = 4; rank >= 0; rank--) {
        if (view.scale < _shows[rank]) continue;
        final width = math.max(_wide[rank], _thin[rank] / view.scale), main = rank < 2;
        if (edge && rank == 4 && view.scale < .45) continue;
        final paint = edge
            ? line(width + 1.6 / view.scale, main ? _mainEdge : _edge)
            : line(width, main ? _main : rank == 4 && view.scale < .45 ? const Color(0xFFFFFDF8) : _road);
        for (final tile in tiles) {
          canvas.drawPath(tile.roads[rank], paint);
        }
      }
    }
  }

  void _route(Canvas canvas) {
    if (scene.route.length < 2) return;
    // The car glides to its new place, so the line always begins under it.
    final path = Path()..addPolygon([?car, for (final p in scene.route) data.at(p)], false);
    for (final (width, color) in const [(9.0, Color(0xFFFFFFFF)), (6.0, _deep)]) {
      canvas.drawPath(
        path,
        Paint()
          ..style = PaintingStyle.stroke
          ..strokeCap = StrokeCap.round
          ..strokeJoin = StrokeJoin.round
          ..strokeWidth = width / view.scale
          ..color = color,
      );
    }
  }

  Offset? _at(GeoPoint? p, Size size) => p == null ? null : view.toScreen(data.at(p), size);

  void _markers(Canvas canvas, Size size, List<Rect> taken) {
    for (final zone in scene.zones) {
      final at = _at(zone.center, size)!, radius = (1200 * StreetData.metre * view.scale).clamp(26.0, 90.0);
      canvas.drawCircle(at, radius, Paint()..color = zone.color.withValues(alpha: .28));
      final name = _text(zone.name, 13, _ink, strong: true);
      name.paint(canvas, at - name.size.center(Offset.zero));
      taken.add(Rect.fromCenter(center: at, width: name.width + 16, height: name.height + 34));
    }
    void beat(Offset at) {
      canvas.drawCircle(at, 14 + 26 * pulse.value, Paint()..color = _teal.withValues(alpha: .3 * (1 - pulse.value)));
    }

    if (_at(scene.self, size) case final at?) {
      beat(at);
      canvas.drawCircle(at, 11, Paint()..color = Colors.white);
      canvas.drawCircle(at, 7.5, Paint()..color = _teal);
      taken.add(Rect.fromCircle(center: at, radius: 14));
    }
    final start = _at(scene.pickup, size), end = _at(scene.destination, size);
    if (start != null && end != null && scene.route.isEmpty) _link(canvas, start, end);
    if (end != null) _pinAt(canvas, at: end, color: _ink, taken: taken, name: scene.to, size: size);
    if (start != null) {
      if (scene.waits) beat(start);
      _pinAt(canvas, at: start, color: _teal, taken: taken, name: scene.from, size: size);
    }
    if (car case final where?) {
      final at = view.toScreen(where, size);
      _carAt(canvas, at);
      taken.add(Rect.fromCircle(center: at, radius: 18));
    }
    if (pin case final at?) _pinAt(canvas, at: at, color: _teal, taken: taken, size: size);
  }

  /// Which way the trip goes, before a road is known.
  void _link(Canvas canvas, Offset a, Offset b) {
    final way = b - a, length = way.distance;
    if (length < 1) return;
    final paint = Paint()
      ..strokeWidth = 2.5
      ..strokeCap = StrokeCap.round
      ..color = _deep.withValues(alpha: .7);
    for (var d = 0.0; d < length; d += 11) {
      canvas.drawLine(a + way * (d / length), a + way * (math.min(d + 5, length) / length), paint);
    }
  }

  /// A pin whose point is at [at].
  void _pinAt(
    Canvas canvas, {
    required Offset at,
    required Color color,
    required List<Rect> taken,
    required Size size,
    String? name,
  }) {
    final head = at - const Offset(0, 26);
    canvas.drawOval(Rect.fromCenter(center: at, width: 14, height: 5), Paint()..color = const Color(0x33000000));
    final body = Path()
      ..moveTo(at.dx, at.dy)
      ..quadraticBezierTo(at.dx - 13, at.dy - 14, head.dx - 13, head.dy)
      ..arcToPoint(head + const Offset(13, 0), radius: const Radius.circular(13))
      ..quadraticBezierTo(at.dx + 13, at.dy - 14, at.dx, at.dy)
      ..close();
    canvas.drawPath(body, Paint()..color = color);
    canvas.drawPath(
      body,
      Paint()
        ..style = PaintingStyle.stroke
        ..strokeWidth = 1.5
        ..color = Colors.white,
    );
    canvas.drawCircle(head, 5, Paint()..color = Colors.white);
    taken.add(Rect.fromLTRB(at.dx - 15, at.dy - 42, at.dx + 15, at.dy + 4));
    if (name == null || name.isEmpty) return;
    final label = _text(name, 12.5, _ink, strong: true);
    final left = (at.dx - label.width / 2).clamp(8.0, math.max(8.0, size.width - label.width - 8)).toDouble();
    final box = Offset(left, at.dy + 5) & label.size;
    canvas.drawRRect(
      RRect.fromRectAndRadius(box.inflate(4), const Radius.circular(8)),
      Paint()..color = const Color(0xCCFFFFFF),
    );
    label.paint(canvas, box.topLeft);
    taken.add(box.inflate(6));
  }

  void _carAt(Canvas canvas, Offset at) {
    canvas.save();
    canvas.translate(at.dx, at.dy);
    canvas.rotate(heading);
    RRect part(double l, double t, double r, double b, double c) =>
        RRect.fromLTRBR(l, t, r, b, Radius.circular(c));
    canvas.drawRRect(part(-17, -9, 17, 10, 7), Paint()..color = const Color(0x40000000));
    canvas.drawRRect(part(-17, -9.5, 17, 9.5, 7), Paint()..color = Colors.white);
    canvas.drawRRect(part(-15.5, -8, 15.5, 8, 6), Paint()..color = _teal);
    canvas.drawRRect(part(-9, -6.5, -4, 6.5, 2), Paint()..color = const Color(0xFF17324A));
    canvas.drawRRect(part(3, -6.5, 8.5, 6.5, 2.5), Paint()..color = const Color(0xFF17324A));
    canvas.drawRRect(part(-3.5, -6, 2.5, 6, 2), Paint()..color = _deep);
    canvas.restore();
  }

  void _names(Canvas canvas, Size size, List<StreetTile> tiles, List<Rect> taken) {
    final frame = padding.deflateRect(Offset.zero & size).inflate(4);
    bool free(Rect r, [double apart = 6]) {
      if (!frame.contains(r.topLeft) || !frame.contains(r.bottomRight) || taken.any(r.overlaps)) return false;
      taken.add(r.inflate(apart));
      return true;
    }

    for (final place in data.places) {
      if (place.size == 0 ? view.scale > .6 : view.scale < .16 || view.scale > 1) continue;
      final at = view.toScreen(place.at, size);
      if (!frame.contains(at)) continue;
      final name = _text(place.text, place.size == 0 && view.scale > .1 ? 13 : 11.5, _quiet, strong: place.size == 0);
      final box = Rect.fromCenter(center: at, width: name.width, height: name.height);
      // Far away only a few districts are named.
      if (free(box, view.scale < .25 ? 26 : 12)) name.paint(canvas, box.topLeft);
    }
    final said = <String, List<Offset>>{};
    var left = 16;
    for (var rank = 0; rank < 5; rank++) {
      if (view.scale < const [.05, .07, .12, .25, .7][rank]) return;
      for (final tile in tiles) {
        for (final street in tile.names) {
          if (street.rank != rank) continue;
          final at = view.toScreen(street.at, size);
          if (!frame.contains(at) || (said[street.text] ?? const []).any((o) => (o - at).distance < 230)) continue;
          final name = _text(street.text, rank < 2 ? 12 : 11, rank < 2 ? const Color(0xFF6B5A24) : _quiet);
          if (street.length * view.scale < name.width * .45) continue;
          final wide = (name.width * math.cos(street.angle)).abs() + (name.height * math.sin(street.angle)).abs();
          final high = (name.width * math.sin(street.angle)).abs() + (name.height * math.cos(street.angle)).abs();
          if (!free(Rect.fromCenter(center: at, width: wide, height: high))) continue;
          (said[street.text] ??= []).add(at);
          canvas.save();
          canvas.translate(at.dx, at.dy);
          canvas.rotate(street.angle);
          name.paint(canvas, -name.size.center(Offset.zero));
          canvas.restore();
          if (--left == 0) return;
        }
      }
    }
  }

  /// The licence of the street data asks for this on every map.
  static final _credit = _text('\u200E© OpenStreetMap', 9, _quiet);
  Offset _creditAt(Size size) => Offset(padding.left + 6, size.height - padding.bottom - _credit.height - 3);

  @override
  bool shouldRepaint(StreetPainter old) =>
      !old.scene.same(scene) ||
      old.view.center != view.center ||
      old.view.scale != view.scale ||
      old.car != car ||
      old.heading != heading ||
      old.pin != pin ||
      !identical(old.data, data);
}
