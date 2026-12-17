import 'package:flutter/material.dart';

/// Sample values were short and Latin; real ones are Arabic and may be longer, so they shrink inside the same box.
Widget fittedText(Text original, String shown) {
  final lines = (original.data?.length ?? 0) > 45;
  final text = Text(
    shown,
    style: original.style,
    textAlign: original.textAlign,
    textHeightBehavior: original.textHeightBehavior,
    textDirection: shown.contains(RegExp('[؀-ۿ]')) ? TextDirection.rtl : original.textDirection,
    maxLines: lines ? 3 : 1,
  );
  if (lines) return text;
  return FittedBox(
    fit: BoxFit.scaleDown,
    alignment: switch (original.textAlign) {
      TextAlign.center => Alignment.center,
      TextAlign.left => Alignment.centerLeft,
      _ => Alignment.centerRight,
    },
    child: text,
  );
}
