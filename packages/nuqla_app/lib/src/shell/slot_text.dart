import 'package:flutter/material.dart';

/// Live text in the place and style of an original slot.
///
/// Sample amounts were Latin; a real one ends with the Arabic currency, which
/// left-to-right text would put before the number.
Widget slotText(Text original, String text) => Text(
  text,
  style: original.style,
  textDirection: text.contains('ر.ي') ? TextDirection.rtl : original.textDirection,
  textAlign: original.textAlign ?? (original.textDirection == TextDirection.ltr ? TextAlign.left : null),
  textHeightBehavior: original.textHeightBehavior,
  maxLines: 1,
  overflow: TextOverflow.ellipsis,
);
