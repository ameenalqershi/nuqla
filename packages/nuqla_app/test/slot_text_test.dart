import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_app/src/shared/money_text.dart';
import 'package:nuqla_app/src/shell/slot_text.dart';

/// The size that [text] is drawn with in a box of [width], and whether it was cut.
Future<(double, bool)> drawn(WidgetTester tester, String text, double width, {double size = 20}) async {
  await tester.pumpWidget(
    Directionality(
      textDirection: TextDirection.rtl,
      child: Align(
        child: SizedBox(
          width: width,
          child: slotText(Text('١', style: TextStyle(fontSize: size, height: 1.2)), text),
        ),
      ),
    ),
  );
  final line = tester.renderObject<RenderParagraph>(find.byType(RichText));
  expect(find.text(text), findsOneWidget, reason: 'the whole text stays readable to tests and screen readers');
  expect(line.size.height, closeTo(size * 1.2, .6), reason: 'the line keeps its height');
  return (line.text.style!.fontSize!, line.didExceedMaxLines);
}

void main() {
  // The test font draws every letter as wide as it is high.
  testWidgets('a text that fits keeps the size of the design', (tester) async {
    expect(await drawn(tester, 'abcdef', 200), (20.0, false));
  });

  testWidgets('a longer text gets smaller and stays whole', (tester) async {
    final (size, cut) = await drawn(tester, 'abcdefghijkl', 200);
    expect(size, inInclusiveRange(16, 17));
    expect(cut, isFalse);
  });

  testWidgets('a text that no readable size can fit keeps its size', (tester) async {
    expect((await drawn(tester, 'abcdefghijklmnopqrst', 200)).$1, 20);
    expect((await drawn(tester, 'abcdefghijkl', 130, size: 12)).$1, 12);
  });

  test('a change has the arrow of the design', () {
    expect(changeText(1400), '↑ 14%');
    expect(changeText(-2857), '↓ 28.6%');
    expect(changeText(0), '0%');
  });
}
