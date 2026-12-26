import 'dart:io';
import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart' show FontLoader;
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_app/nuqla_app.dart';
// ignore: implementation_imports
import 'package:nuqla_app/src/shell/path_screens.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'package:nuqla_core/nuqla_core.dart';
// ignore: implementation_imports
import 'package:nuqla_core/src/screen_finish.dart';
// ignore: implementation_imports
import 'package:nuqla_core/src/screen_places.dart';
import 'control_trip_original_runtime_test.dart' show controlSession, ready;
import 'original_runtime_test.dart' show MemoryVault;

/// The path of the screens under the title of every control screen.
void main() {
  // What fits a line depends on the real letters.
  setUpAll(() async {
    for (final (family, folder, name) in [
      ('Tajawal', 'assets/fonts', 'Tajawal'),
      (Glass.text, '../../packages/nuqla_core/fonts', 'NuqlaText'),
      (Glass.display, '../../packages/nuqla_core/fonts', 'Alexandria'),
    ]) {
      final font = FontLoader(family);
      for (final file in Directory(folder).listSync().whereType<File>()) {
        if (file.path.contains(name) && file.path.endsWith('.ttf')) {
          font.addFont(file.readAsBytes().then((x) => x.buffer.asByteData()));
        }
      }
      await font.load();
    }
  });

  Finder screen(int n) => find.byKey(ValueKey('screen-$n'));

  Future<void> open(WidgetTester tester, {bool signedIn = true}) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(
      role: 'control',
      baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault()..value = signedIn ? controlSession(const []) : null,
      transport: MockClient((_) async => http.Response('', 503)),
    );
    addTearDown(deps.dispose);
    await tester.pumpWidget(
      NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: 1, dependencies: deps),
    );
    await ready(tester, screen(signedIn ? 1 : 38));
  }

  NavigatorState navigator(WidgetTester tester) => tester.state<NavigatorState>(find.byType(Navigator).first);

  Future<void> go(WidgetTester tester, int number) async {
    navigator(tester).pushNamed('/screen/$number');
    await tester.pumpAndSettle();
  }

  /// What the path of the screen in front says.
  List<String> names(WidgetTester tester) => tester.widget<PathLine>(find.byType(PathLine)).names;

  Future<void> press(WidgetTester tester, String label) async {
    await tester.tap(find.bySemanticsLabel(label));
    await tester.pumpAndSettle();
  }

  testWidgets('it grows with every screen, and a step leads back to its screen', (tester) async {
    await open(tester);
    expect(find.byType(PathLine), findsNothing, reason: 'every way begins on the first screen');
    for (final number in [26, 9, 10]) {
      await go(tester, number);
    }
    expect(names(tester), ['الرئيسية', 'المزيد', 'العملاء', 'تفاصيل العميل']);
    expect(find.bySemanticsLabel('تفاصيل العميل، الشاشة الحالية'), findsOneWidget);
    await press(tester, 'العودة إلى المزيد');
    expect(screen(26), findsOneWidget);
    expect(names(tester), ['الرئيسية', 'المزيد']);
    await press(tester, 'العودة إلى الرئيسية');
    expect(screen(1), findsOneWidget);
    expect(navigator(tester).canPop(), isFalse);
  });

  testWidgets('a round trip and a page that only answered are not steps', (tester) async {
    await open(tester);
    for (final number in [26, 9, 10, 26]) {
      await go(tester, number);
    }
    expect(names(tester), ['الرئيسية', 'المزيد']);
    await go(tester, 49);
    expect(names(tester), ['الرئيسية', 'المزيد', 'تم الحفظ']);
    await go(tester, 25);
    expect(names(tester), ['الرئيسية', 'المزيد', 'الإعدادات']);
    navigator(tester).pushReplacementNamed('/screen/22');
    await tester.pumpAndSettle();
    expect(names(tester), ['الرئيسية', 'المزيد', 'التقارير']);
  });

  testWidgets('a long path keeps its ends and opens the rest from the dots', (tester) async {
    await open(tester);
    for (final number in [26, 6, 67, 7, 8, 57]) {
      await go(tester, number);
    }
    expect(tester.takeException(), isNull);
    expect(names(tester), hasLength(7));
    expect(find.bySemanticsLabel('العودة إلى المزيد'), findsNothing);
    expect(find.bySemanticsLabel('العودة إلى مراجعة التوثيق'), findsOneWidget);
    await press(tester, 'عرض المسار كاملًا');
    await tester.tap(find.widgetWithText(ListTile, 'الكباتن'));
    await tester.pumpAndSettle();
    expect(screen(6), findsOneWidget);
    expect(names(tester), ['الرئيسية', 'المزيد', 'الكباتن']);
  });

  testWidgets('large letters still fit the line', (tester) async {
    tester.platformDispatcher.textScaleFactorTestValue = 1.6;
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await open(tester);
    for (final number in [26, 6, 67, 7]) {
      await go(tester, number);
    }
    expect(tester.takeException(), isNull);
  });

  testWidgets('the sign-in screen has no path', (tester) async {
    await open(tester, signedIn: false);
    expect(find.byType(PathLine), findsNothing);
  });

  testWidgets('it names every screen and covers no text or button of the design', (tester) async {
    await open(tester);
    for (final spec in nuqlaScreens.values) {
      if (spec.number == 1 || spec.number == 38) continue;
      await go(tester, spec.number);
      expect(find.byType(PathLine), findsOneWidget, reason: 'control ${spec.number}');
      expect(names(tester), hasLength(2), reason: 'control ${spec.number}');
      // The letters stand in the middle of the line; the touch area around them is higher.
      final line = tester.getRect(find.byType(PathLine));
      final letters = Rect.fromLTRB(line.left, line.center.dy - 7, line.right, line.center.dy + 7);
      final covered = <String>[];
      for (final action in find.byWidgetPredicate((x) => x is InkWell && x.key != null).evaluate()) {
        final area = tester.getRect(find.byElementPredicate((e) => e == action));
        if (area.overlaps(letters)) covered.add('${action.widget.key} $area');
      }
      void visit(RenderObject child) {
        if (child is RenderParagraph && child.hasSize && child.text.toPlainText().trim().isNotEmpty) {
          for (final box in child.getBoxesForSelection(
            TextSelection(baseOffset: 0, extentOffset: child.text.toPlainText().length),
          )) {
            final at = placed(
              'control',
              spec.number,
              MatrixUtils.transformRect(child.getTransformTo(null), box.toRect()),
            );
            // A line box is higher than its letters.
            if (at.deflate(at.height * .2).overlaps(letters)) covered.add('${child.text.toPlainText()} $at');
          }
        }
        child.visitChildren(visit);
      }

      visit(tester.renderObject(find.byType(ScreenFinish)));
      expect(covered, isEmpty, reason: 'control ${spec.number}');
      navigator(tester).pop();
      await tester.pumpAndSettle();
    }
  });
}
