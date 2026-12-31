import 'dart:math';

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';

import 'glass.dart';

/// Sets the texts of the exported screens again in the fonts of the apps, inside the same boxes.
///
/// The layout keeps the measures of the design, so nothing around a text moves; only the letters change. One
/// text is set again only when it changes, not on every frame.
class Retext {
  Retext(this.glass);
  final Glass glass;
  final _set = Expando<_Line>();

  static const _drawn = 'Tajawal';

  /// Paints [paragraph] in its box at [offset]. [color] stands for the drawn colour, and [scale] for a
  /// text that has less room than it was drawn with.
  ///
  /// Tells where the last line ends on its left, on the ground that its letters stand on.
  Offset paint(
    Canvas canvas,
    RenderParagraph paragraph,
    Offset offset, {
    required Color Function(Color) dressed,
    double? width,
    double? size,
    TextAlign? align,

    /// A title never takes the room under it.
    bool oneLine = false,
  }) {
    final drawn = paragraph.text.style?.fontSize ?? 14;
    var box = Size(width ?? paragraph.size.width, oneLine ? drawn * 1.25 : paragraph.size.height);
    if ((width == null ? _roomOf(paragraph) : null) case final room? when room > box.width) {
      // The box fits the drawn letters; the ones set here may be wider and have the whole slot.
      final side = (paragraph.parent! as RenderFittedBox).alignment.resolve(TextDirection.rtl).x;
      offset = offset.translate((box.width - room) * (side + 1) / 2, 0);
      align = side > 0
          ? TextAlign.right
          : side < 0
          ? TextAlign.left
          : TextAlign.center;
      box = Size(room, box.height);
    }
    final color = dressed(paragraph.text.style?.color ?? const Color(0xFF0B1B3B));
    final now = _Key(paragraph.text, box, color, size, align ?? paragraph.textAlign, paragraph.textDirection);
    var line = _set[paragraph];
    if (line == null || line.key != now) {
      line?.painter.dispose();
      line = _Line(now, _fit(paragraph, box, now, dressed));
      _set[paragraph] = line;
    }
    final free = box.height - line.painter.height;
    final at = offset.translate(0, free / 2 - line.lift);
    line.painter.paint(canvas, at);
    final last = line.painter.computeLineMetrics().lastOrNull;
    return last == null ? at : at + Offset(last.left, last.baseline);
  }

  /// The width that a text that shrinks to its slot could take, at the size it is drawn with.
  static double? _roomOf(RenderParagraph paragraph) => switch (paragraph.parent) {
    final RenderFittedBox slot when slot.hasSize && paragraph.maxLines == 1 =>
      slot.size.width / min(1, slot.size.width / paragraph.size.width),
    _ => null,
  };

  TextPainter _fit(RenderParagraph paragraph, Size box, _Key key, Color Function(Color) dressed) {
    final shown = paragraph.maxLines ?? 0;
    final drawnSize = key.size ?? paragraph.text.style?.fontSize ?? 14;
    // How many lines the box holds of what was drawn.
    final lines = max(1, (box.height / (drawnSize * 1.2)).round());
    late TextPainter painter;
    for (var scale = 1.0; ; scale -= .04) {
      painter = TextPainter(
        text: _dress(paragraph.text, key.size, scale, lines > 1 ? box.height / lines : null, dressed),
        textAlign: key.align,
        textDirection: key.direction,
        maxLines: shown > 0 ? shown : null,
        ellipsis: shown > 0 ? '…' : null,
        textHeightBehavior: const TextHeightBehavior(leadingDistribution: TextLeadingDistribution.even),
      )..layout(minWidth: box.width, maxWidth: max(box.width, 1));
      final fits =
          !painter.didExceedMaxLines &&
          (lines > 1 ? painter.height <= box.height + 2 : painter.computeLineMetrics().length <= 1);
      if (fits || scale <= (lines == 1 && shown == 0 ? .69 : .77)) break;
      painter.dispose();
    }
    if (shown == 0 && lines == 1 && painter.computeLineMetrics().length > 1) {
      painter
        ..maxLines = 1
        ..ellipsis = '…'
        ..layout(minWidth: box.width, maxWidth: max(box.width, 1));
    }
    return painter;
  }

  InlineSpan _dress(InlineSpan span, double? size, double scale, double? line, Color Function(Color) dressed) {
    if (span is! TextSpan) return span;
    final style = span.style;
    return TextSpan(
      text: span.text,
      style: style == null ? null : styleOf(style, dressed, size: size, scale: scale, line: line),
      children: [for (final x in span.children ?? const <InlineSpan>[]) _dress(x, size, scale, line, dressed)],
    );
  }

  /// The style that stands here for a [drawn] one.
  static TextStyle styleOf(
    TextStyle drawn,
    Color Function(Color) dressed, {
    double? size,
    double scale = 1,
    double? line,
  }) {
    final color = drawn.color == null ? null : dressed(drawn.color!);
    if ((drawn.fontFamily ?? _drawn) != _drawn) return drawn.copyWith(color: color);
    final wanted = size ?? drawn.fontSize ?? 14;
    final bold = (drawn.fontWeight ?? FontWeight.w400).value >= 600;
    final title = bold && wanted >= 18;
    final set = max(
      11.0,
      wanted *
          (title
              ? .84
              : wanted >= 15
              ? .93
              : .97) *
          scale,
    );
    return TextStyle(
      fontFamily: title ? Glass.display : Glass.text,
      fontFamilyFallback: Glass.signs,
      fontSize: set,
      fontWeight: title && wanted >= 24
          ? FontWeight.w700
          : bold
          ? FontWeight.w600
          : FontWeight.w500,
      letterSpacing: (drawn.letterSpacing ?? 0) > 0 ? drawn.letterSpacing : null,
      height: line == null ? null : line / set,
      leadingDistribution: TextLeadingDistribution.even,
      color: color,
    );
  }
}

class _Line {
  _Line(this.key, this.painter);
  final _Key key;
  final TextPainter painter;

  /// Both fonts stand a little low in their line.
  late final double lift = (painter.text?.style?.fontSize ?? 14) * .045;
}

@immutable
class _Key {
  const _Key(this.text, this.box, this.color, this.size, this.align, this.direction);
  final InlineSpan text;
  final Size box;
  final Color color;
  final double? size;
  final TextAlign align;
  final TextDirection direction;

  @override
  bool operator ==(Object other) =>
      other is _Key &&
      other.box == box &&
      other.color == color &&
      other.size == size &&
      other.align == align &&
      other.direction == direction &&
      other.text == text;

  @override
  int get hashCode => Object.hash(box, color, size, align, direction, text);
}
