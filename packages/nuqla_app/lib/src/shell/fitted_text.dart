import 'package:flutter/material.dart';

final _arabic = RegExp('[\u0600-\u06FF]');

/// Sample values were short and Latin; real ones are Arabic and may be longer, so they shrink inside the same box.
Widget fittedText(Text original, String shown) {
  if ((original.data?.length ?? 0) <= 45) return fittedLine(original, shown);
  return _styled(original, shown, lines: 3);
}

/// One line that shrinks inside the original box. It keeps the side of the
/// original text unless [alignment] names another one.
Widget fittedLine(Text original, String shown, {Alignment? alignment, TextDirection? direction}) => FittedBox(
  fit: BoxFit.scaleDown,
  alignment:
      alignment ??
      switch (original.textAlign) {
        TextAlign.center => Alignment.center,
        TextAlign.left => Alignment.centerLeft,
        _ => Alignment.centerRight,
      },
  child: _styled(original, shown, lines: 1, direction: direction),
);

Widget _styled(Text original, String shown, {required int lines, TextDirection? direction}) => Text(
  shown,
  style: original.style,
  textAlign: original.textAlign,
  textHeightBehavior: original.textHeightBehavior,
  textDirection: direction ?? (shown.contains(_arabic) ? TextDirection.rtl : original.textDirection),
  maxLines: lines,
);
