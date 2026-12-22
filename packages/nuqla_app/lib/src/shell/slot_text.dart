import 'dart:math' as math;

import 'package:flutter/material.dart';

/// Live text in the place and style of an original slot.
///
/// Sample amounts were Latin; a real one ends with the Arabic currency, which
/// left-to-right text would put before the number.
Widget slotText(Text original, String text) => FittedText(
  text,
  style: original.style,
  textDirection: text.contains('ر.ي') ? TextDirection.rtl : original.textDirection,
  textAlign: original.textAlign ?? (original.textDirection == TextDirection.ltr ? TextAlign.left : null),
  textHeightBehavior: original.textHeightBehavior,
);

/// One line that gets a little smaller when that keeps it whole: a long name or a large
/// amount keeps its last letters, and stays where the design put it.
final class FittedText extends Text {
  const FittedText(
    super.data, {
    super.key,
    super.style,
    super.textDirection,
    super.textAlign,
    super.textHeightBehavior,
  }) : super(maxLines: 1, overflow: TextOverflow.ellipsis);

  /// Smaller than either is harder to read than a cut word.
  static const smallestScale = .72, smallestSize = 13.0;

  @override
  Widget build(BuildContext context) => LayoutBuilder(
    builder: (context, room) {
      final scale = room.hasBoundedWidth ? _scale(context, room.maxWidth) : 1.0;
      if (scale == 1) return super.build(context);
      final set = DefaultTextStyle.of(context).style.merge(style);
      return Text(
        data!,
        style: set.copyWith(
          fontSize: (set.fontSize ?? 14) * scale,
          height: set.height == null ? null : set.height! / scale,
        ),
        textDirection: textDirection,
        textAlign: textAlign,
        textHeightBehavior: textHeightBehavior,
        maxLines: 1,
        overflow: TextOverflow.ellipsis,
      ).build(context);
    },
  );

  double _scale(BuildContext context, double room) {
    final set = DefaultTextStyle.of(context).style.merge(style);
    final least = math.max(smallestScale, smallestSize / (set.fontSize ?? 14));
    if (least >= 1) return 1;
    final painter = TextPainter(
      text: TextSpan(text: data, style: set),
      textDirection: textDirection ?? Directionality.of(context),
      textScaler: MediaQuery.textScalerOf(context),
      maxLines: 1,
    )..layout();
    final width = painter.width;
    painter.dispose();
    if (width <= room) return 1;
    // A hair less than the exact fit, so that rounding never cuts it again. A text that would be cut
    // even at its smallest keeps its size; the label of a button is then given the whole button.
    final scale = room / width * .995;
    return scale < least ? 1 : scale;
  }
}
