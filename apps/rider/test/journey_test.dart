import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_rider/main.dart';
import 'package:nuqla_rider/navigation_registry.dart';

const journeys = <String, List<int>>{
  "booking and rating": [
    1,
    11,
    12,
    2,
    3,
    29,
    4,
    5,
    32,
    33,
    34,
    35,
    36,
    37,
    9,
    56,
  ],
  "wallet top-up pending": [1, 11, 12, 2, 31, 7, 17, 18, 23, 45, 24, 60, 7],
  "cancel booking": [2, 3, 29, 4, 32, 38, 50, 2],
  "support": [2, 31, 41, 54, 59],
  "saved places": [2, 31, 21, 16, 20, 21],
  "wallet transfer preview": [2, 31, 7, 53, 55, 7],
};
Future<void> go(WidgetTester t, int from, int to) async {
  expect(find.byKey(ValueKey('screen-$from')), findsOneWidget);
  final a = nuqlaScreens[from]!.actions.firstWhere((a) => a.target == to);
  await t.tap(find.byKey(ValueKey(a.id)));
  await t.pumpAndSettle();
  expect(
    find.byKey(ValueKey('screen-$to')),
    findsOneWidget,
    reason: '$from → $to',
  );
  expect(t.takeException(), isNull);
}

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  for (final e in journeys.entries) {
    testWidgets('journey: ${e.key}', (t) async {
      await t.binding.setSurfaceSize(const Size(390, 844));
      addTearDown(() => t.binding.setSurfaceSize(null));
      await t.pumpWidget(NuqlaApp(initialScreen: e.value.first));
      await t.pumpAndSettle();
      for (var i = 0; i < e.value.length - 1; i++) {
        await go(t, e.value[i], e.value[i + 1]);
      }
    });
  }
  testWidgets('all review index entries are actually tappable', (t) async {
    await t.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => t.binding.setSurfaceSize(null));
    await t.pumpWidget(const NuqlaApp(reviewMode: true));
    await t.pumpAndSettle();
    for (final id in nuqlaScreens.keys) {
      await t.tap(find.byKey(const ValueKey('review-index')));
      await t.pumpAndSettle();
      final item = find.byKey(ValueKey('review-$id'));
      await t.scrollUntilVisible(
        item,
        450,
        scrollable: find.byType(Scrollable).last,
      );
      await t.ensureVisible(item);
      await t.pumpAndSettle();
      await t.tap(item);
      await t.pumpAndSettle();
      expect(
        find.byKey(ValueKey('screen-$id')),
        findsOneWidget,
        reason: 'review entry $id',
      );
      expect(t.takeException(), isNull);
    }
  });
  for (final size in [const Size(360, 800), const Size(430, 932)]) {
    testWidgets(
      'all screens and action bounds at ${size.width}x${size.height}',
      (t) async {
        await t.binding.setSurfaceSize(size);
        addTearDown(() => t.binding.setSurfaceSize(null));
        for (final s in nuqlaScreens.values) {
          await t.pumpWidget(const SizedBox());
          await t.pumpAndSettle();
          await t.pumpWidget(
            NuqlaApp(key: UniqueKey(), initialScreen: s.number),
          );
          await t.pumpAndSettle();
          expect(find.byKey(ValueKey('screen-${s.number}')), findsOneWidget);
          for (final a in s.actions) {
            final rect = t.getRect(find.byKey(ValueKey(a.id)));
            expect(rect.left, greaterThanOrEqualTo(-0.01), reason: a.id);
            expect(rect.top, greaterThanOrEqualTo(-0.01), reason: a.id);
            expect(
              rect.right,
              lessThanOrEqualTo(size.width + .01),
              reason: a.id,
            );
            expect(
              rect.bottom,
              lessThanOrEqualTo(size.height + .01),
              reason: a.id,
            );
          }
          expect(t.takeException(), isNull, reason: 'screen ${s.number}');
        }
      },
    );
  }
  testWidgets('platform back returns to previous screen', (t) async {
    await t.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => t.binding.setSurfaceSize(null));
    final sequence = journeys.values.first;
    await t.pumpWidget(NuqlaApp(initialScreen: sequence.first));
    await t.pumpAndSettle();
    await go(t, sequence[0], sequence[1]);
    await t.binding.handlePopRoute();
    await t.pumpAndSettle();
    expect(find.byKey(ValueKey('screen-${sequence.first}')), findsOneWidget);
  });
  testWidgets('selection and notice actions are accessible', (t) async {
    await t.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => t.binding.setSurfaceSize(null));
    for (final s in nuqlaScreens.values.where(
      (s) => s.actions.any((a) => a.selection != null || a.notice != null),
    )) {
      await t.pumpWidget(const SizedBox());
      await t.pumpAndSettle();
      await t.pumpWidget(NuqlaApp(key: UniqueKey(), initialScreen: s.number));
      await t.pumpAndSettle();
      for (final a in s.actions.where((a) => a.selection != null)) {
        await t.tap(find.byKey(ValueKey(a.id)));
        await t.pumpAndSettle();
        final decoration =
            t
                    .widget<DecoratedBox>(
                      find
                          .descendant(
                            of: find.byKey(ValueKey(a.id)),
                            matching: find.byType(DecoratedBox),
                          )
                          .first,
                    )
                    .decoration
                as BoxDecoration;
        expect(decoration.border, isNotNull, reason: a.id);
        for (final other in s.actions.where(
          (b) => b.selection == a.selection && b.id != a.id,
        )) {
          final otherDecoration =
              t
                      .widget<DecoratedBox>(
                        find
                            .descendant(
                              of: find.byKey(ValueKey(other.id)),
                              matching: find.byType(DecoratedBox),
                            )
                            .first,
                      )
                      .decoration
                  as BoxDecoration;
          expect(otherDecoration.border, isNull, reason: other.id);
        }
      }
      for (final a in s.actions.where(
        (a) => a.notice != null && a.target == null,
      )) {
        await t.tap(find.byKey(ValueKey(a.id)));
        await t.pump(const Duration(milliseconds: 300));
        expect(find.text(a.notice!), findsOneWidget);
        await t.pump(const Duration(seconds: 5));
        await t.pumpAndSettle();
      }
      expect(t.takeException(), isNull);
    }
  });
}
