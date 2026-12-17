import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_app/src/geography/application/zone_desk.dart';

void main() {
  List<(double, double)>? read(String text) => readBoundary(text)?.map((p) => (p.latitude, p.longitude)).toList();

  test('points are read from lines with Latin or Arabic digits', () {
    const square = [(14.5, 44.4), (14.6, 44.4), (14.6, 44.5)];
    expect(read('14.5, 44.4\n14.6, 44.4\n14.6, 44.5'), square);
    expect(read('١٤٫٥، ٤٤٫٤\r\n(14.6 44.4)\n\n14.6,44.5,\n14.5, 44.4\n'), square);
  });

  test('GeoJSON has the longitude first and may be wrapped', () {
    const ring = '{"type":"Polygon","coordinates":[[[44.4,14.5],[44.4,14.6],[44.5,14.6],[44.4,14.5]]]}';
    expect(read(ring), [(14.5, 44.4), (14.6, 44.4), (14.6, 44.5)]);
    expect(read('{"type":"FeatureCollection","features":[{"type":"Feature","properties":{},"geometry":$ring}]}'), hasLength(3));
  });

  test('anything uncertain is refused', () {
    for (final text in ['', '14.5, 44.4\n14.6, 44.4', '14.5, 44.4\nشارع\n14.6, 44.5', '95, 44\n14, 44\n14, 45', '{"type":"Point"}', '{oops',
      '{"type":"Polygon","coordinates":[[[44,14],[44,15],[45,15]],[[44.1,14.1],[44.1,14.2],[44.2,14.2]]]}']) {
      expect(readBoundary(text), isNull, reason: text);
    }
  });

  test('the size of a tenth of a degree is close to its real one', () {
    expect(squareKilometers(readBoundary('14.5,44.4\n14.6,44.4\n14.6,44.5\n14.5,44.5')!), closeTo(119.6, 0.5));
  });
}
