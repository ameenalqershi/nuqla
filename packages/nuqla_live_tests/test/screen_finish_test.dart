import 'dart:io';
import 'dart:typed_data';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart' show FontLoader;
import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_captain/navigation_registry.dart' as captain;
import 'package:nuqla_control/navigation_registry.dart' as control;
import 'package:nuqla_core/nuqla_core.dart';
import 'package:nuqla_core/src/row_icons.dart';
import 'package:nuqla_core/src/screen_finish.dart';
import 'package:nuqla_core/src/screen_places.dart';
import 'package:nuqla_rider/navigation_registry.dart' as rider;

import 'support/live.dart';

/// Needs no server: compares each exported screen with the same screen as the apps show it.
void main() {
  const size = Size(390, 844);
  final apps = {'rider': rider.nuqlaScreens, 'captain': captain.nuqlaScreens, 'control': control.nuqlaScreens};

  Future<ByteData> draw(WidgetTester tester, Widget screen) async {
    final key = GlobalKey();
    await tester.pumpWidget(MaterialApp(home: Material(child: RepaintBoundary(key: key, child: screen))));
    return (await tester.runAsync(() async {
      final image = await (key.currentContext!.findRenderObject()! as RenderRepaintBoundary).toImage();
      final bytes = await image.toByteData(format: ui.ImageByteFormat.rawRgba);
      image.dispose();
      return bytes!;
    }))!;
  }

  bool same(ByteData a, ByteData b, Rect area) {
    for (var y = area.top.round(); y < area.bottom; y++) {
      for (var x = area.left.round(); x < area.right; x++) {
        if (a.getUint32((y * 390 + x) * 4) != b.getUint32((y * 390 + x) * 4)) return false;
      }
    }
    return true;
  }

  for (final MapEntry(key: role, value: screens) in apps.entries) {
    testWidgets('$role: every screen keeps its content and gets depth, icons and no painted clock', (tester) async {
      await tester.runAsync(loadFonts);
      await tester.binding.setSurfaceSize(size);
      addTearDown(() => tester.binding.setSurfaceSize(null));
      var deeper = 0;
      for (final screen in screens.values) {
        final at = '$role ${screen.number}';
        final before = await draw(tester, screen.builder());
        final texts = [
          for (final e in find.byType(Text).evaluate())
            ((e.widget as Text).data, tester.getRect(find.byElementPredicate((x) => x == e))),
        ];
        final after = await draw(tester, ScreenFinish(role: role, screen: screen.number, child: screen.builder()));
        expect(tester.takeException(), isNull, reason: at);
        expect(texts.where((t) => t.$1 == '•'), hasLength(rowIcons[at]?.length ?? 0), reason: at);
        for (final (text, area) in texts) {
          final onScreen = area.intersect(Offset.zero & size);
          if (onScreen.isEmpty) continue;
          if (text == '•' || text == '10:27' && area.top < 40) {
            expect(same(before, after, onScreen), isFalse, reason: '$at still shows "$text" at $area');
          }
        }
        if (!same(before, after, const Rect.fromLTRB(0, 40, 390, 844))) deeper++;
      }
      // The few others hold nothing that rises: a splash, or only text.
      expect(deeper, greaterThan(screens.length * .9));
    });
  }

  test('every colour of letters can be read on every ground of its app', () {
    double light(Color c) => c.computeLuminance();
    double contrast(Color a, Color b) {
      final (one, two) = (light(Color.alphaBlend(a, b)), light(b));
      return (one > two ? one + .05 : two + .05) / (one > two ? two + .05 : one + .05);
    }

    for (final role in apps.keys) {
      final glass = Glass.forRole(role);
      for (final (name, letters) in [('ink', glass.ink), ('quiet', glass.quiet), ('accent', glass.accent)]) {
        expect(contrast(letters, glass.solid), greaterThan(4.5), reason: '$role $name');
        expect(contrast(letters, glass.map.land), greaterThan(4.5), reason: '$role $name on the map');
      }
      for (final (name, letters) in [('warn', glass.warn), ('bad', glass.bad)]) {
        expect(contrast(letters, glass.solid), greaterThan(4.5), reason: '$role $name');
      }
      for (final colour in [...glass.glow.colors, ...glass.hero.colors]) {
        expect(contrast(glass.onMain, colour), greaterThan(4.5), reason: '$role main button $colour');
      }
      expect(contrast(glass.onAccent, glass.accent), greaterThan(4.5), reason: '$role chosen label');
      expect(contrast(glass.accent, Color.alphaBlend(glass.tint, glass.solid)), greaterThan(4.5), reason: '$role chip');
      // What is not a letter but has to be seen: the bar of the best day, and the ends of a route.
      expect(contrast(Glass.dot, glass.solid), greaterThan(2.6), reason: '$role dot');
      expect(contrast(glass.map.end, glass.map.land), greaterThan(7), reason: '$role end of a route');
    }
  });

  testWidgets('the mark of فائد stands where the first one was drawn, and on the pages that ask who is there', (
    tester,
  ) async {
    await tester.runAsync(loadFonts);
    await tester.binding.setSurfaceSize(size);
    addTearDown(() => tester.binding.setSurfaceSize(null));
    // The dot and the F of the mark, in the colours of each page.
    for (final (role, screen, dot, letter, ink) in [
      ('rider', 1, const Offset(296, 197), const Offset(90, 180), 0xFFFFFFFF),
      ('rider', 2, const Offset(365, 84), const Offset(285, 75), 0xFF0B0B0C),
      ('rider', 11, const Offset(256, 531), const Offset(132, 520), 0xFF0B0B0C),
      ('captain', 44, const Offset(256, 508), const Offset(132, 495), 0xFFF7F7F8),
      ('control', 38, const Offset(256, 508), const Offset(132, 495), 0xFFF7F7F8),
    ]) {
      final page = await draw(tester, ScreenFinish(role: role, screen: screen, child: apps[role]![screen]!.builder()));
      Color at(Offset p) {
        final x = page.getUint32((p.dy.round() * 390 + p.dx.round()) * 4);
        return Color(x >> 8 | (x & 0xFF) << 24);
      }

      expect(at(dot), Glass.dot, reason: '$role $screen dot');
      expect(at(letter), Color(ink), reason: '$role $screen letter');
    }
  });

  testWidgets('the end of a drawn route has the colour of the map, not of an alarm', (tester) async {
    await tester.binding.setSurfaceSize(size);
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final end = Glass.forRole('rider').map.end;
    for (final number in [32, 33, 34, 36]) {
      final screen = apps['rider']![number]!;
      final drawn = await draw(tester, ScreenFinish(role: 'rider', screen: number, child: screen.builder()));
      final at = (310 * 390 + 305) * 4;
      final pin = Color.fromARGB(255, drawn.getUint8(at), drawn.getUint8(at + 1), drawn.getUint8(at + 2));
      expect(pin, end.withValues(alpha: 1), reason: 'rider $number');
    }
  });

  testWidgets('what changes after the screen was drawn is drawn again', (tester) async {
    await tester.runAsync(loadFonts);
    await tester.binding.setSurfaceSize(size);
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final key = GlobalKey(), words = ValueNotifier('1'), map = ValueNotifier(Colors.black);
    Widget word(double left, Color color) => Positioned(
      left: left,
      top: 12,
      child: SizedBox(
        width: 200,
        height: 24,
        child: ValueListenableBuilder(
          valueListenable: words,
          builder: (_, now, _) => Text(
            now,
            textDirection: TextDirection.ltr,
            style: TextStyle(fontFamily: 'Tajawal', fontSize: 18, color: color),
          ),
        ),
      ),
    );
    Widget surface(double top, Color color) => Positioned(
      left: 20,
      top: top,
      child: Container(
        width: 350,
        height: 56,
        decoration: BoxDecoration(color: color, borderRadius: BorderRadius.circular(16)),
        child: Stack(children: [word(75, color == Colors.white ? Colors.black : Colors.white)]),
      ),
    );
    await tester.pumpWidget(
      MaterialApp(
        home: RepaintBoundary(
          key: key,
          child: ScreenFinish(
            role: 'rider',
            screen: 3,
            child: Container(
              width: 390,
              height: 844,
              decoration: BoxDecoration(color: const Color(0xFFF4F8FA), borderRadius: BorderRadius.circular(30)),
              child: Stack(
                children: [
                  Positioned(
                    left: 0,
                    top: 0,
                    child: AsDrawn(
                      child: ValueListenableBuilder(
                        valueListenable: map,
                        builder: (_, now, _) => Container(width: 390, height: 200, color: now),
                      ),
                    ),
                  ),
                  surface(300, const Color(0xFF00B59E)),
                  surface(400, Colors.white),
                  Positioned(left: 0, top: 500, child: SizedBox(width: 390, height: 50, child: Stack(children: [word(75, Colors.black)]))),
                ],
              ),
            ),
          ),
        ),
      ),
    );
    Future<ByteData> now() async => (await tester.runAsync(() async {
      final image = await (key.currentContext!.findRenderObject()! as RenderRepaintBoundary).toImage();
      final bytes = await image.toByteData(format: ui.ImageByteFormat.rawRgba);
      image.dispose();
      return bytes!;
    }))!;
    final before = await now();
    words.value = '88888888';
    await tester.pump();
    final after = await now();
    for (final top in [300.0, 400.0, 500.0]) {
      expect(same(before, after, Rect.fromLTWH(20, top, 350, 50)), isFalse, reason: '$top');
    }
    map.value = Colors.red;
    await tester.pump();
    expect((await now()).getUint32((100 * 390 + 100) * 4), isNot(0x000000FF));
  });

  testWidgets('a press is seen under the finger and does what it did', (tester) async {
    await tester.binding.setSurfaceSize(size);
    addTearDown(() => tester.binding.setSurfaceSize(null));
    await tester.pumpWidget(
      NuqlaNavigationApp(role: 'rider', screens: rider.nuqlaScreens, start: 2, initialScreen: 31, runtime: _Still()),
    );
    await tester.pumpAndSettle();
    final row = find.byKey(const ValueKey('rider-31-fig-19:1990'));
    final ink = tester.renderObject(find.ancestor(of: row, matching: find.byType(Material)).first);
    expect(ink, isNot(paints..circle()));
    final finger = await tester.startGesture(tester.getCenter(row));
    await tester.pump(const Duration(milliseconds: 150));
    await tester.pump(const Duration(milliseconds: 50));
    expect(ink, paints..circle());
    await finger.up();
    await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('screen-26')), findsOneWidget);
  });

  for (final MapEntry(key: role, value: screens) in apps.entries) {
    test('$role: no control covers another one', () {
      for (final screen in screens.values) {
        final shown = [for (final a in screen.actions) (a, placed(role, screen.number, a.rect))];
        for (final (i, (a, here)) in shown.indexed) {
          expect(here.top >= 0 && here.bottom <= 844 && here.left >= 0 && here.right <= 390, isTrue, reason: '${a.id} $here');
          for (final (b, there) in shown.skip(i + 1)) {
            final both = here.intersect(there);
            // A touch area may reach a little over its button, and one place may stand for the same thing twice.
            if (both.width <= 1 || both.height <= 13 || a.target == b.target) continue;
            fail('$role ${screen.number}: ${a.label} $here covers ${b.label} $there');
          }
        }
      }
    });
  }

  testWidgets('a control that was moved answers where it is drawn, not where it was', (tester) async {
    await tester.binding.setSurfaceSize(size);
    addTearDown(() => tester.binding.setSurfaceSize(null));
    for (final (role, screens, from, old, now, to) in [
      ('rider', rider.nuqlaScreens, 2, const Offset(270, 76), const Offset(160, 76), 30),
      ('captain', captain.nuqlaScreens, 2, const Offset(60, 630), const Offset(60, 366), 52),
      ('captain', captain.nuqlaScreens, 4, const Offset(60, 684), const Offset(60, 575), 31),
      ('control', control.nuqlaScreens, 3, const Offset(30, 117), const Offset(60, 60), 62),
      ('control', control.nuqlaScreens, 8, const Offset(60, 684), const Offset(300, 716), 57),
    ]) {
      Future<void> open() async {
        await tester.pumpWidget(
          NuqlaNavigationApp(key: UniqueKey(), role: role, screens: screens, start: 1, initialScreen: from, runtime: _Still()),
        );
        await tester.pumpAndSettle();
      }

      await open();
      await tester.tapAt(old);
      await tester.pumpAndSettle();
      expect(find.byKey(ValueKey('screen-$to')), findsNothing, reason: '$role $from');
      await open();
      await tester.tapAt(now);
      await tester.pumpAndSettle();
      expect(find.byKey(ValueKey('screen-$to')), findsOneWidget, reason: '$role $from');
    }
  });

  group('drawing', () {
    Future<ByteData> page(WidgetTester tester, List<Widget> parts, {List<Rect>? touchable}) async {
      await tester.runAsync(loadFonts);
      await tester.binding.setSurfaceSize(size);
      addTearDown(() => tester.binding.setSurfaceSize(null));
      return draw(
        tester,
        ScreenFinish(
          role: 'rider',
          screen: 3,
          touchable: touchable,
          child: SizedBox.fromSize(size: size, child: Stack(textDirection: TextDirection.ltr, children: parts)),
        ),
      );
    }

    int pixel(ByteData image, int x, int y) => image.getUint32((y * 390 + x) * 4);
    Widget text(double left, double top, double width, double height, String words, double size, Color color) => Positioned(
      left: left,
      top: top,
      child: SizedBox(
        width: width,
        height: height,
        child: Text(
          words,
          textDirection: TextDirection.rtl,
          textAlign: TextAlign.center,
          style: TextStyle(fontFamily: 'Tajawal', fontSize: size, height: 1.22, fontWeight: FontWeight.w700, color: color),
        ),
      ),
    );
    Widget surface(double top, double width, double height, Color color, List<Widget> inside, {bool row = false}) => Positioned(
      left: 20,
      top: top,
      child: Container(
        width: width,
        height: height,
        decoration: BoxDecoration(
          color: color,
          borderRadius: BorderRadius.circular(16),
          border: row ? Border.all(color: const Color(0xFFE0E9ED)) : null,
        ),
        child: Stack(textDirection: TextDirection.ltr, children: inside),
      ),
    );

    testWidgets('a label stands in the middle of its button, and a longer one is not cut', (tester) async {
      (int, int, int, int) ink(ByteData image) {
        var (left, top, right, bottom) = (390, 844, 0, 0);
        for (var y = 302; y < 354; y++) {
          for (var x = 40; x < 350; x++) {
            if (pixel(image, x, y) >> 8 & 0xFF < 235 || pixel(image, x, y) >> 24 < 235) continue;
            if (x < left) left = x;
            if (x > right) right = x;
            if (y < top) top = y;
            if (y > bottom) bottom = y;
          }
        }
        return (left, top, right, bottom);
      }

      Widget button(String words) =>
          surface(300, 350, 56, const Color(0xFF00B59E), [text(165.5, 17, 19, 22, words, 18, Colors.white)]);
      final (left, top, right, bottom) = ink(await page(tester, [button('دخول')]));
      expect((left + right) / 2, closeTo(195, 2));
      expect((top + bottom) / 2, closeTo(328, 3.5));
      final long = ink(await page(tester, [button('تحديث حالة الرحلة')]));
      expect(long.$3 - long.$1, greaterThan(100), reason: 'the sample was 19 wide');
    });

    testWidgets('a row without data is not drawn; an arrow is drawn only on a row that opens something', (tester) async {
      Widget row(String words) => surface(300, 350, 65, Colors.white, [
        text(56, 12, 246, 21, words, 17, const Color(0xFF0B1B3B)),
        const Positioned(
          left: 15,
          top: 22,
          child: SizedBox(width: 18, height: 18, child: ColoredBox(color: Colors.black)),
        ),
      ], row: true);
      const card = Rect.fromLTWH(20, 300, 350, 65);
      const page0 = [Positioned.fill(child: ColoredBox(color: Color(0xFFF4F8FA)))];
      final empty = await page(tester, [...page0, row('')], touchable: [card]);
      expect(same(empty, await page(tester, page0), Offset.zero & size), isTrue);
      final opens = await page(tester, [...page0, row('رحلة')], touchable: [card]);
      expect(pixel(opens, 44, 331), 0x000000FF);
      final informs = await page(tester, [...page0, row('رحلة')], touchable: []);
            expect(pixel(informs, 44, 331) & 0xFF, lessThan(200), reason: 'only clear glass is there');
    });

    testWidgets('each row keeps its own icon when another row is empty or only tells something', (tester) async {
      Widget row(double top, String words) => surface(top, 350, 65, Colors.white, [
        text(56, 12, 246, 21, words, 17, const Color(0xFF0B1B3B)),
      ], row: true);
      Widget dot(double top, String mark, [Color color = const Color(0xFF006F79)]) =>
          text(326, top + 20, 25, 24, mark, 20, color);
      Rect tile(double top) => Rect.fromLTWH(320, top + 13, 38, 38);
      Future<ByteData> three(String first, String mark, [Color color = const Color(0xFF006F79)]) async {
        final screen = [row(120, first), dot(120, mark), row(196, 'رحلاتي'), dot(196, '•', color)];
        await tester.binding.setSurfaceSize(size);
        return draw(
          tester,
          ScreenFinish(
            role: 'rider',
            screen: 31,
            child: SizedBox.fromSize(size: size, child: Stack(textDirection: TextDirection.ltr, children: screen)),
          ),
        );
      }

      await tester.runAsync(loadFonts);
      await tester.runAsync(() async {
        // Without their font all icons look the same here.
        final cache = File(Platform.resolvedExecutable).parent.parent.parent.path;
        final icons = await File('$cache/material_fonts/MaterialIcons-Regular.otf').readAsBytes();
        await (FontLoader('MaterialIcons')..addFont(Future.value(ByteData.sublistView(icons)))).load();
      });
      addTearDown(() => tester.binding.setSurfaceSize(null));
      // Where the letters and lines of an icon are: orange has no blue, and the tile under it has.
      // The glass under them shines a little differently in each card.
      bool alike(ByteData a, ByteData b, Rect area) {
        bool drawn(ByteData image, int x, int y) => (pixel(image, x, y) >> 8 & 0xFF) < 120;
        var others = 0;
        for (var y = area.top.round(); y < area.bottom; y++) {
          for (var x = area.left.round(); x < area.right; x++) {
            if (drawn(a, x, y) != drawn(b, x, y)) others++;
          }
        }
        return others < 12;
      }

      final full = await three('حسابي', '•');
      expect(alike(full, await three('', ''), tile(196)), isTrue, reason: 'the second row keeps its icon');
      final message = await three('تعذر التحميل', '');
      expect(alike(full, message, tile(196)), isTrue);
      expect(alike(full, message, tile(120)), isFalse, reason: 'a message has an icon of its own');
      expect(same(message, await three('', ''), tile(120)), isFalse);
      expect(same(full, await three('حسابي', '•', const Color(0xFFD64545)), tile(196)), isFalse, reason: 'a status');
    });

    testWidgets('a button that cancels is red', (tester) async {
      Future<int> middle(String words) async => pixel(
        await page(tester, [surface(300, 350, 56, const Color(0xFF00B59E), [text(127, 17, 96, 22, words, 18, Colors.white)])]),
        60,
        328,
      );
      final cancel = await middle('إلغاء الطلب'), confirm = await middle('تأكيد الحجز');
      int red(int pixel) => (pixel >> 24) - (pixel >> 16 & 0xFF);
      expect(red(cancel), greaterThan(15));
      expect(red(confirm), lessThan(5));
    });
  });

  testWidgets('a page with live data starts behind the clock of the phone', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 900));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    for (final (padding, top) in [(30.0, 0.0), (60.0, 60.0)]) {
      await tester.pumpWidget(
        MediaQuery(
          data: MediaQueryData(size: const Size(390, 900), padding: EdgeInsets.only(top: padding)),
          child: NuqlaNavigationApp(
            key: UniqueKey(),
            role: 'rider',
            screens: rider.nuqlaScreens,
            start: 2,
            runtime: _Still(),
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(tester.getTopLeft(find.byType(ScreenFinish)).dy, closeTo(top, .5));
    }
  });
}

class _Still extends DesignRuntime {
  @override
  Widget value(String key, Text original) => original;
  @override
  Future<bool> activate(BuildContext context, int screen, ScreenAction action) async => false;
}
