import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_control/main.dart';
import 'package:nuqla_control/navigation_registry.dart';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  const start = 38;
  testWidgets('default app launches at the real entry', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    await tester.pumpWidget(const NuqlaApp());
    await tester.pumpAndSettle();
    expect(find.byKey(ValueKey('screen-$start')), findsOneWidget);
    expect(find.byKey(const ValueKey('review-index')), findsNothing);
  });
  for (final screen in nuqlaScreens.values) {
    testWidgets(
      'screen ${screen.number}: all ${screen.actions.length} actions',
      (tester) async {
        await tester.binding.setSurfaceSize(const Size(390, 844));
        addTearDown(() => tester.binding.setSurfaceSize(null));
        for (final action in screen.actions) {
          await tester.pumpWidget(const SizedBox());
          await tester.pumpAndSettle();
          final isBack =
              action.target == null &&
              action.notice == null &&
              action.selection == null;
          final initial = isBack && screen.number != start
              ? start
              : screen.number;
          await tester.pumpWidget(
            NuqlaApp(key: UniqueKey(), initialScreen: initial),
          );
          await tester.pumpAndSettle();
          if (initial != screen.number) {
            final context = tester.element(
              find.byKey(ValueKey('screen-$initial')),
            );
            Navigator.of(context).pushNamed('/screen/${screen.number}');
            await tester.pumpAndSettle();
          }
          expect(
            tester.takeException(),
            isNull,
            reason: 'render ${screen.number}',
          );
          final button = find.byKey(ValueKey(action.id));
          expect(button, findsOneWidget, reason: action.label);
          await tester.tap(button);
          await tester.pumpAndSettle();
          final expected =
              action.selection != null ||
                  (action.notice != null && action.target == null)
              ? screen.number
              : (action.target ??
                    (initial != screen.number ? initial : screen.number));
          expect(
            find.byKey(ValueKey('screen-$expected')),
            findsOneWidget,
            reason: '${action.id} ${action.label}: expected $expected',
          );
          expect(tester.takeException(), isNull, reason: action.id);
        }
      },
    );
  }
  testWidgets('review index opens first and last screen', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    await tester.pumpWidget(const NuqlaApp(reviewMode: true));
    await tester.pumpAndSettle();
    for (final id in [nuqlaScreens.keys.first, nuqlaScreens.keys.last]) {
      await tester.tap(find.byKey(const ValueKey('review-index')));
      await tester.pumpAndSettle();
      final item = find.byKey(ValueKey('review-$id'));
      await tester.scrollUntilVisible(
        item,
        240,
        scrollable: find.byType(Scrollable).last,
      );
      // The last step of the scroll has to be laid out before the row can be pressed.
      await tester.pumpAndSettle();
      await tester.tap(item);
      await tester.pumpAndSettle();
      expect(find.byKey(ValueKey('screen-$id')), findsOneWidget);
    }
    expect(tester.takeException(), isNull);
  });
}
