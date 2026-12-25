import 'dart:io';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/maps/map_screens.dart';
import 'package:nuqla_app/src/maps/street_data.dart';
import 'package:nuqla_app/src/maps/street_map.dart';
import 'package:nuqla_app/src/maps/street_painter.dart';

GeoPoint at(double latitude, double longitude) => GeoPoint(latitude: latitude, longitude: longitude);

final sanaa = at(15.3540, 44.2060);
const cities = {'sanaa': (15.3540, 44.2060), 'aden': (12.8000, 45.0300), 'taiz': (13.5790, 44.0200)};

/// The map in a phone's width, inside a page that listens for swipes as the real screens do.
Future<void> show(WidgetTester tester, StreetMap map, {VoidCallback? swiped}) async {
  // The files are read by the real clock, which the test's own clock does not move.
  await tester.runAsync(() async => await StreetData.around(map.scene.points.first));
  await tester.pumpWidget(
    Directionality(
      textDirection: TextDirection.rtl,
      child: Align(
        child: GestureDetector(
          onVerticalDragEnd: (_) => swiped?.call(),
          child: SizedBox(width: 390, height: 600, child: map),
        ),
      ),
    ),
  );
  await tester.pump();
  await tester.pump(const Duration(seconds: 1));
}

void main() {
  for (final MapEntry(key: city, value: (lat, lng)) in cities.entries) {
    test('the streets of $city are read whole, with Arabic names', () {
      final data = StreetData.read(File('assets/maps/$city.map').readAsBytesSync());
      expect(data.tiles.length, greaterThan(50));
      expect(data.places, isNotEmpty);
      final names = {for (final tile in data.tiles.values) ...tile.names.map((n) => n.text)};
      expect(names.length, greaterThan(15));
      expect([...names, ...data.places.map((p) => p.text)], everyElement(matches(RegExp('[\u0600-\u06FF]'))));
      final back = data.point(data.at(at(lat, lng)));
      expect(back.latitude, closeTo(lat, 1e-6));
      expect(back.longitude, closeTo(lng, 1e-6));
      expect(data.bounds.contains(data.at(at(lat, lng))), isTrue);
    });
  }

  test('a place outside the three cities has a map without streets', () {
    expect(StreetData.around(at(14.8, 43.0)), isNull);
    final empty = StreetData.empty(at(14.8, 43.0));
    expect(empty.tiles, isEmpty);
    expect(empty.bounds.contains(empty.at(at(14.8, 43.0))), isTrue);
  });

  testWidgets('the pin stays in the middle and the street under it is chosen', (tester) async {
    var moves = 0, swipes = 0;
    GeoPoint? chosen;
    await show(
      tester,
      StreetMap(scene: MapScene(around: sanaa), moving: () => moves++, selected: (p) => chosen = p),
      swiped: () => swipes++,
    );
    await tester.tapAt(tester.getCenter(find.byType(StreetMap)));
    await tester.pump(const Duration(seconds: 1));
    expect((moves, chosen), (0, null), reason: 'a touch without a move changes nothing');

    // The map goes up and to the left, so the pin is further south and east.
    await tester.drag(find.byType(StreetMap), const Offset(-60, -120));
    await tester.pump(const Duration(seconds: 1));
    expect(moves, greaterThan(0));
    expect(chosen!.latitude, lessThan(sanaa.latitude));
    expect(chosen!.longitude, greaterThan(sanaa.longitude));
    expect(swipes, 0, reason: 'the page below keeps out of a move on the map');
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a trip is drawn with its ends, its road, its car and its note', (tester) async {
    await show(
      tester,
      StreetMap(
        note: 'بانتظار موقع السيارة',
        scene: MapScene(
          car: at(15.3400, 44.1990),
          pickup: sanaa,
          destination: at(15.3180, 44.1860),
          from: 'ميدان التحرير',
          to: 'شارع حدة',
          route: [at(15.3400, 44.1990), at(15.3300, 44.1950), at(15.3180, 44.1860)],
          zones: [MapZone('صنعاء', sanaa, Colors.teal)],
        ),
      ),
    );
    expect(tester.takeException(), isNull);
    expect(find.text('بانتظار موقع السيارة'), findsOneWidget);
    expect(find.bySemanticsLabel(RegExp('خريطة')), findsWidgets);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('both ends of a trip across the city fit a small picture with their names', (tester) async {
    final from = sanaa, to = at(15.2750, 44.1950);
    await tester.runAsync(() async => await StreetData.around(from));
    await tester.pumpWidget(
      Directionality(
        textDirection: TextDirection.rtl,
        child: Center(
          child: SizedBox(
            width: 350,
            height: 190,
            child: StreetMap(scene: MapScene(pickup: from, destination: to, from: 'ميدان التحرير', to: 'بيت بوس')),
          ),
        ),
      ),
    );
    await tester.pump();
    await tester.pump(const Duration(seconds: 1));
    final painter = tester
        .widgetList<CustomPaint>(find.byType(CustomPaint))
        .map((x) => x.painter)
        .whereType<StreetPainter>()
        .single;
    const size = Size(350, 190);
    // The head of a pin stands 42 above its point, and its name takes 28 below.
    expect(painter.view.toScreen(painter.data.at(from), size).dy, greaterThanOrEqualTo(42));
    expect(painter.view.toScreen(painter.data.at(to), size).dy, lessThanOrEqualTo(190 - 27));
    await tester.pumpWidget(const SizedBox());
  });

  test('a scene is drawn again only when something on it changed', () {
    MapScene scene({String to = 'أ', GeoPoint? car}) => MapScene(pickup: sanaa, to: to, car: car);
    expect(scene().same(scene()), isTrue);
    expect(scene().same(scene(to: 'ب')), isFalse);
    expect(scene().same(scene(car: sanaa)), isFalse);
  });

  test('without a measured place there is no scene of its own', () {
    expect(selfScene(null), isNull);
    expect(tripScene(null), isNull);
    expect(zonesScene(const []), isNull);
  });

  test('every drawn map of the three apps is bound to a real one', () {
    final sources = [
      for (final f in Directory('lib/src').listSync(recursive: true).whereType<File>())
        if (f.path.endsWith('.dart')) f.readAsStringSync(),
    ].join();
    final slots = <String>{
      for (final app in ['rider', 'captain', 'control'])
        for (final f in Directory('../../apps/$app/lib/features/design/generated').listSync().whereType<File>())
          for (final m in RegExp(r'DesignMapSlot\("([a-z0-9-]+)"').allMatches(f.readAsStringSync())) m[1]!,
    };
    expect(slots, hasLength(19));
    for (final slot in slots) {
      final family = slot.contains('-route-map-') ? '-route-map-' : slot.startsWith('rider-fare-map-') ? 'rider-fare-map-' : slot;
      expect(sources, contains(family), reason: slot);
    }
  });
}
