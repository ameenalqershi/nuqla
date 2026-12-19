import 'dart:typed_data';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_captain/navigation_registry.dart' as captain;
import 'package:nuqla_control/navigation_registry.dart' as control;
import 'package:nuqla_core/nuqla_core.dart';
import 'package:nuqla_core/src/row_icons.dart';
import 'package:nuqla_core/src/screen_finish.dart';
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
}

class _Still extends DesignRuntime {
  @override
  Widget value(String key, Text original) => original;
  @override
  Future<bool> activate(BuildContext context, int screen, ScreenAction action) async => false;
}
