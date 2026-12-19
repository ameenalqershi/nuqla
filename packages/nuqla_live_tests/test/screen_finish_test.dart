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

  test('only flat raised surfaces get a shadow', () {
    BoxDecoration box(Color color, {List<BoxShadow>? shadow}) =>
        BoxDecoration(color: color, borderRadius: BorderRadius.circular(16), boxShadow: shadow);
    const card = Size(350, 65);
    expect(shadowFor(box(Colors.white), card)!.color, const Color(0x140A263D));
    expect(shadowFor(box(Colors.white), const Size(390, 339))!.offset.dy, lessThan(0), reason: 'a sheet rises upward');
    expect(shadowFor(box(const Color(0xFF00B59E)), const Size(350, 56)), isNotNull);
    expect(shadowFor(box(const Color(0xFF00B59E)), const Size(34, 80)), isNull, reason: 'a chart bar');
    expect(shadowFor(box(Colors.white, shadow: const [BoxShadow()]), card), isNull, reason: 'the design has its own');
    expect(shadowFor(box(Colors.white.withValues(alpha: 0)), card), isNull);
    expect(shadowFor(box(const Color(0xFFF4F8FA)), size), isNull, reason: 'the page itself');
    expect(shadowFor(const BoxDecoration(color: Colors.white), card), isNull);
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
      expect(pixel(informs, 44, 331), 0xFFFFFFFF);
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
      final full = await three('حسابي', '•');
      expect(same(full, await three('', ''), tile(196)), isTrue, reason: 'the second row keeps its icon');
      final message = await three('تعذر التحميل', '');
      expect(same(full, message, tile(196)), isTrue);
      expect(same(full, message, tile(120)), isFalse, reason: 'a message has an icon of its own');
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
      expect(cancel >> 24, greaterThan(cancel >> 16 & 0xFF));
      expect(confirm >> 24, lessThan(confirm >> 16 & 0xFF));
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
