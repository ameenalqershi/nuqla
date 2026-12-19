import 'dart:math';

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';

import 'row_icons.dart';
import 'screen_places.dart';

/// Finishes an exported Figma screen while it is painted. The export is kept as it is; what it got wrong is
/// corrected here once for all screens: flat surfaces, labels above the middle, dots for icons, covered
/// controls, two kinds of back arrow, and a painted copy of the phone's own status bar.
class ScreenFinish extends SingleChildRenderObjectWidget {
  const ScreenFinish({super.key, required this.role, required this.screen, this.touchable, required super.child});

  final String role;
  final int screen;

  /// The places that answer a touch, as shown; null when that is not known.
  final List<Rect>? touchable;

  @override
  RenderObject createRenderObject(BuildContext context) => _RenderFinish(role, screen, touchable);

  @override
  void updateRenderObject(BuildContext context, covariant RenderObject renderObject) =>
      (renderObject as _RenderFinish).update(role, screen, touchable);
}

class _RenderFinish extends RenderProxyBox {
  _RenderFinish(this._role, this._screen, this._touchable);

  String _role;
  int _screen;
  List<Rect>? _touchable;

  void update(String role, int screen, List<Rect>? touchable) {
    if (role == _role && screen == _screen && listEquals(touchable, _touchable)) return;
    _role = role;
    _screen = screen;
    _touchable = touchable;
    markNeedsPaint();
  }

  final _layer = LayerHandle<OffsetLayer>();

  // The screen is drawn into a layer of its own, see [paint].
  @override
  bool get alwaysNeedsCompositing => true;

  @override
  void paint(PaintingContext context, Offset offset) {
    final layer = _layer.layer ??= OffsetLayer();
    layer.removeAllChildren();
    context.addLayer(layer);
    final finishing = _FinishingContext(layer, offset & size, _Progress(_role, _screen, _touchable, offset));
    super.paint(finishing, offset);
    finishing.finish();
  }

  @override
  void dispose() {
    _layer.layer = null;
    super.dispose();
  }
}

/// What is known of the screen so far. Rectangles are in the painted canvas.
class _Progress {
  _Progress(this.role, this.screen, this.touchable, this.origin)
    : dots = [...?rowIcons['$role $screen']],
      bare = [...?bareRowIcons['$role $screen']],
      result = resultIcons['$role $screen'];

  final String role;
  final int screen;
  final List<Rect>? touchable;
  final Offset origin;

  /// Icons not used yet: for rows exported with a dot, and for rows exported with nothing.
  final List<IconData> dots;
  final List<IconData> bare;
  final IconData? result;

  final rows = <Rect>[];
  final emptyRows = <Rect>[];
  final withIcon = <Rect>{};

  /// Low surfaces that hold no text of their own, for the label drawn over them.
  final blank = <Rect>[];

  /// How far a text moves to stand in the middle of its surface.
  final moves = <RenderObject, Offset>{};
  /// True where the title of the page is written again under its picture.
  bool get saysTwice => result != null && !const {'rider 39', 'rider 40'}.contains('$role $screen');

  bool unclipped = false;
  bool hasBack = false;

  bool touches(Rect area) => touchable?.any((x) => x.shift(origin).contains(area.center)) ?? true;
}

class _FinishingContext extends PaintingContext {
  _FinishingContext(super.containerLayer, super.estimatedBounds, this.at);

  final _Progress at;

  void finish() {
    for (final row in at.rows) {
      if (!at.withIcon.contains(row) && at.bare.isNotEmpty) _tile(row, at.bare.removeAt(0));
    }
    stopRecordingIfNeeded();
  }

  @override
  PaintingContext createChildContext(ContainerLayer childLayer, Rect bounds) => _FinishingContext(childLayer, bounds, at);

  /// The export rounds the whole page like a picture of a phone; a real phone has its own corners.
  @override
  ClipPathLayer? pushClipPath(
    bool needsCompositing,
    Offset offset,
    Rect bounds,
    Path clipPath,
    PaintingContextCallback painter, {
    Clip clipBehavior = Clip.antiAlias,
    ClipPathLayer? oldLayer,
  }) {
    if (bounds.size == const Size(350, 190)) {
      // The one map that stands on a page like a card, but was cut square.
      clipPath = Path()..addRRect(RRect.fromRectAndRadius(bounds, const Radius.circular(20)));
    }
    if (at.unclipped || bounds.size != _page) {
      return super.pushClipPath(
        needsCompositing,
        offset,
        bounds,
        clipPath,
        painter,
        clipBehavior: clipBehavior,
        oldLayer: oldLayer,
      );
    }
    at.unclipped = true;
    pushClipRect(needsCompositing, offset, const Rect.fromLTWH(0, 0, 390, 844 + _below), painter);
    return null;
  }

  @override
  void paintChild(RenderObject child, Offset offset) {
    if (child is! RenderBox) return super.paintChild(child, offset);
    var area = offset & child.size;
    if (child.parent case final RenderStack stack when stack.size == _page) {
      final here = area.shift(-at.origin);
      if (placeOf(at.role, at.screen, here) case final place?) {
        final to = placed(at.role, at.screen, here).shift(at.origin);
        if (place.redrawn && place.isFor(here)) {
          final label = _paragraph(child);
          if (label != null && place.drawn) _control(to, place, label);
          return;
        }
        offset = to.topLeft;
        area = offset & child.size;
      }
    }
    if (_leftOut(child, area)) return;
    if (_redrawn(child, area)) return;

    offset += at.moves[child] ?? _misplaced(child, area);
    if (child is RenderDecoratedBox && child.decoration is BoxDecoration) {
      return _surface(child, child.decoration as BoxDecoration, offset);
    }
    if (child is RenderParagraph && _text(child, offset)) return;
    super.paintChild(child, offset);
  }

  /// What a real screen does not show.
  bool _leftOut(RenderBox child, Rect area) {
    final here = area.shift(-at.origin);
    if (child is RenderParagraph && here.top < 40 && _statusBar.contains(child.text.toPlainText())) return true;
    if (child.size == const Size(106, 4) && here.top > 800) return true; // the phone's own home bar
    for (final row in at.emptyRows) {
      if (!row.contains(area.center)) continue;
      if (child.size == _dot && at.dots.isNotEmpty) at.dots.removeAt(0);
      return true;
    }
    if (at.rows.lastOrNull case final row? when row.contains(area.center)) {
      if (child.size == const Size(25, 30)) return true; // the narrow tile, see [_tile]
      // An arrow promises a page; a row that only informs has none.
      if (child.size == const Size(18, 18) && area.left - row.left < 20) return !at.touches(row);
    }
    return false;
  }

  /// What the export drew poorly, drawn anew in the same place.
  bool _redrawn(RenderBox child, Rect area) {
    final here = area.shift(-at.origin);
    if (child is! RenderConstrainedBox) return false;
    final size = child.size;

    if (here.top > 40 && here.top < 60 && here.left > 330) {
      final thin = size == const Size(23, 23), thick = _paragraph(child)?.text.toPlainText() == '›';
      if (thin || thick) {
        at.hasBack = at.touches(area);
        if (at.hasBack) _round(area.center, 18, Icons.arrow_forward_rounded, 20);
        return true;
      }
    }
    if (_pictures.contains(size) && at.result != null) {
      _illustration(area.center, at.result!, _firstColor(child) == _coralTint);
      return true;
    }
    if (at.rows.lastOrNull case final row? when row.contains(area.center)) {
      if (size == const Size(22, 22) && area.left > row.right - 60) {
        _tile(row);
        super.paintChild(child, _tileOf(row).center - const Offset(11, 11));
        return true;
      }
      if (size == _dot && at.dots.isNotEmpty) {
        final icon = at.dots.removeAt(0), dot = _paragraph(child)?.text;
        // A list takes the dot away when its first row tells why there are no others; a status colours it.
        final message = dot == null || dot.toPlainText().trim().isEmpty;
        _tile(row, message ? Icons.info_outline_rounded : icon, dot?.style?.color);
        return true;
      }
    }
    if (at.role == 'rider' && at.screen == 30 && size == const Size(40, 40)) {
      final tile = Rect.fromCenter(center: Offset(at.origin.dx + 342, area.center.dy), width: 56, height: 56);
      canvas.drawRRect(RRect.fromRectAndRadius(tile, const Radius.circular(18)), Paint()..color = _coralTint);
      _icon(Icons.location_off_outlined, tile.center, 28, _red);
      return true;
    }
    // The ends of a route are circles; on most screens the export stretched them with the map.
    if (size.width > 18 && size.width < 23 && size.height < 70 && (size.height - size.width).abs() > .5) {
      final color = _firstColor(child);
      if (color == _teal || color == _coral) {
        canvas.drawShadow(Path()..addOval(Rect.fromCircle(center: area.center, radius: 11)), Colors.black, 3, false);
        canvas.drawCircle(area.center, 11, Paint()..color = Colors.white);
        canvas.drawCircle(area.center, 7.5, Paint()..color = color!);
        return true;
      }
    }
    return false;
  }

  void _surface(RenderDecoratedBox child, BoxDecoration box, Offset offset) {
    final area = offset & child.size;
    if (box.borderRadius == null || !_visible(box) || area.width < 60 || area.height < 28) {
      return super.paintChild(child, offset);
    }
    final texts = _ownTexts(child);
    final row = child.size == const Size(350, 65);
    if (row) {
      if (texts.every((x) => _blank(x.$1))) {
        at.emptyRows.add(area);
        return;
      }
      at.rows.add(area);
    }
    final shape = box.borderRadius!.resolve(TextDirection.rtl).toRRect(area);
    final shadow = shadowFor(box, child.size);
    final full = texts.where((x) => !_blank(x.$1)).toList();
    final label = area.height <= 60 && full.length == 1 ? _paragraph(full.single.$1) : null;
    final button = box.color == _teal && box.gradient == null && area.width >= 100;
    final danger = button && label != null && _dangerous.hasMatch(label.text.toPlainText());
    if (shadow != null) {
      final paint = shadow.toPaint();
      if (danger) paint.color = _red.withValues(alpha: .28);
      canvas.drawRRect(shape.shift(shadow.offset), paint);
    }

    if (box.color == Colors.white && area.width >= 390 && area.bottom - at.origin.dy > 800) {
      // A sheet stands on the lower edge of the phone, however long the phone is.
      final sheet = RRect.fromLTRBAndCorners(
        area.left,
        area.top,
        area.right,
        area.bottom + _below,
        topLeft: shape.tlRadius,
        topRight: shape.trRadius,
      );
      canvas.drawRRect(sheet.shift(_sheet.offset), _sheet.toPaint());
      canvas.drawRRect(sheet, Paint()..color = Colors.white);
      if (area.height == 64) return _navigation(child, offset, texts);
      if (child.child case final inside?) super.paintChild(inside, offset);
      return;
    }
    if (area.width >= 390 && area.top == at.origin.dy && area.height < 300 && box.gradient != null) {
      final top = Rect.fromLTWH(area.left, area.top, area.width, area.height / 2);
      canvas.drawRect(top, Paint()..shader = box.gradient!.createShader(area));
    }

    if (area.height <= 60 && full.isEmpty) at.blank.add(area);
    if (full.isNotEmpty && area.height <= 160 && label == null) {
      final top = full.map((x) => x.$2.top).reduce(min), bottom = full.map((x) => x.$2.bottom).reduce(max);
      for (final (text, _) in full) {
        at.moves[text] = Offset(row ? -10 : 0, (area.height - top - bottom) / 2 + _lift * 14);
      }
    }

    if (button) {
      canvas.drawRRect(
        shape,
        Paint()
          ..shader = LinearGradient(
            begin: Alignment.topRight,
            end: Alignment.bottomLeft,
            colors: danger ? const [Color(0xFFD2574F), _red] : const [Color(0xFF00AF99), Color(0xFF008C84)],
          ).createShader(area),
      );
    }
    if (label != null) {
      // Set in the middle of the whole button, so that a longer live label is not cut to the width of the sample.
      if (!button) box.createBoxPainter(() {}).paint(canvas, offset, ImageConfiguration(size: child.size));
      return _label(area, label);
    }
    if (button && child.child != null) return super.paintChild(child.child!, offset);
    super.paintChild(child, offset);
  }

  /// How far something stands from where it belongs.
  Offset _misplaced(RenderBox child, Rect area) {
    if (child.parent is! RenderStack) return Offset.zero;
    // The export turned the cars around their corner, out of their cards.
    if (child.size == const Size(38, 58)) return const Offset(8, 43);
    if (child is! RenderConstrainedBox) return Offset.zero;
    final here = area.shift(-at.origin);
    // A status ends where everything else on its page ends.
    if (child.size == const Size(105, 32) && here.right == 350) return const Offset(20, 0);
    if (!_isText(child)) return Offset.zero;
    // A street's name under the round button.
    if (here.top == 64 && child.size.height == 13) return const Offset(-56, 0);
    // A label laid over its surface rather than in it.
    for (final surface in at.blank.reversed) {
      if (surface.contains(area.topLeft) && surface.contains(area.bottomRight)) {
        return Offset(0, surface.center.dy - area.center.dy + _lift * 16);
      }
    }
    return Offset.zero;
  }

  /// Texts that need more than a place; true when drawn.
  bool _text(RenderParagraph child, Offset offset) {
    final here = offset - at.origin, text = child.text.toPlainText();
    final size = child.text.style?.fontSize ?? 14;
    final heading = size >= 25 && (here.dy - 52).abs() < 2 && here.dx == 20 && child.size.width == 302;
    if (heading) {
      if (at.saysTwice) return true; // the same words stand under the illustration
      final line = _painter(child.text, TextAlign.right, child.textDirection)..layout();
      final width = line.width;
      line.dispose();
      if (width <= child.size.width) return false;
      final smaller = max(18.0, size * child.size.width / width - .5);
      final span = TextSpan(text: text, style: child.text.style?.copyWith(fontSize: smaller));
      _painter(span, TextAlign.right, child.textDirection)
        ..layout(minWidth: child.size.width, maxWidth: child.size.width)
        ..paint(canvas, offset.translate(0, (size - smaller) * .6))
        ..dispose();
      return true;
    }
    if (at.hasBack && child.size.width == 350 && here.dx == 20 && (here.dy - 90.5).abs() < 1 && size == 13) {
      // The second line starts where the title starts, not under the arrow.
      super.paintChild(child, offset.translate(-48, 0));
      return true;
    }
    if (_stars.hasMatch(text)) {
      final span = TextSpan(text: text, style: child.text.style?.copyWith(color: const Color(0xFFE89F0C)));
      _painter(span, child.textAlign, child.textDirection)
        ..layout(minWidth: child.size.width, maxWidth: child.size.width)
        ..paint(canvas, offset)
        ..dispose();
      return true;
    }
    return false;
  }

  void _navigation(RenderBox child, Offset offset, List<(RenderBox, Rect)> labels) {
    for (final (label, place) in labels) {
      final icon = _destinations[_paragraph(label)?.text.toPlainText()];
      final center = offset + Offset(place.center.dx, 23);
      if (icon != null) {
        if (icon == Icons.home_rounded) {
          final here = RRect.fromRectAndRadius(Rect.fromCenter(center: center, width: 54, height: 30), const Radius.circular(15));
          canvas.drawRRect(here, Paint()..color = _mint);
        }
        _icon(icon, center, 22, _dark);
      }
      super.paintChild(label, offset + place.topLeft + const Offset(0, 23));
    }
  }

  void _control(Rect area, ScreenPlace place, RenderParagraph label) {
    if (place.icon case final icon?) return _round(area.center, area.width / 2, icon, 24);
    final shape = RRect.fromRectAndRadius(area, const Radius.circular(16));
    canvas.drawRRect(shape, Paint()..color = place.danger ? _coralTint : Colors.white);
    _label(area, label, color: place.danger ? _red : null);
  }

  void _label(Rect area, RenderParagraph label, {Color? color}) {
    final style = color == null ? label.text.style : label.text.style?.copyWith(color: color, fontSize: 16);
    final text = _painter(TextSpan(text: label.text.toPlainText(), style: style), TextAlign.center, label.textDirection)
      ..layout(maxWidth: area.width - 16);
    text.paint(canvas, area.center - text.size.center(Offset(0, -_lift * (style?.fontSize ?? 14))));
    text.dispose();
  }

  void _round(Offset center, double radius, IconData icon, double size) => paintRoundButton(canvas, center, radius, icon, size);

  Rect _tileOf(Rect row) => Rect.fromCenter(center: Offset(row.right - 31, row.center.dy), width: 38, height: 38);

  void _tile(Rect row, [IconData? icon, Color? ink]) {
    at.withIcon.add(row);
    final danger = alarmingIcons.contains(icon), tile = _tileOf(row);
    canvas.drawRRect(
      RRect.fromRectAndRadius(tile, const Radius.circular(12)),
      Paint()..color = danger ? _coralTint : _mint,
    );
    if (icon != null) _icon(icon, tile.center, 20, danger ? _red : ink ?? _dark);
  }

  void _illustration(Offset center, IconData icon, bool alarming) {
    final tint = alarming ? _coralTint : _mint, ink = alarming ? _red : _dark, spark = alarming ? _coral : _teal;
    canvas.drawCircle(center, 88, Paint()..color = tint.withValues(alpha: .45));
    canvas.drawCircle(center, 66, Paint()..color = tint);
    for (final (x, y, r, a) in const [(-84.0, -38.0, 5.0, .9), (78.0, -56.0, 7.0, .35), (90.0, 30.0, 4.0, .9), (-70.0, 58.0, 8.0, .3)]) {
      canvas.drawCircle(center + Offset(x, y), r, Paint()..color = spark.withValues(alpha: a));
    }
    final depth = BoxShadow(color: ink.withValues(alpha: .18), blurRadius: 18, offset: const Offset(0, 8));
    canvas.drawCircle(center + depth.offset, 44, depth.toPaint());
    canvas.drawCircle(center, 44, Paint()..color = Colors.white);
    _icon(icon, center, 44, ink);
  }

  void _icon(IconData icon, Offset center, double size, Color color) => paintIcon(canvas, icon, center, size, color);
}

/// A white round button, as the design has over its maps.
void paintRoundButton(Canvas canvas, Offset center, double radius, IconData icon, double size) {
  canvas.drawCircle(center + _card.offset, radius, _card.toPaint());
  canvas.drawCircle(center, radius, Paint()..color = Colors.white);
  paintIcon(canvas, icon, center, size, _dark);
}

void paintIcon(Canvas canvas, IconData icon, Offset center, double size, Color color) {
  final glyph = TextPainter(
    textDirection: TextDirection.ltr,
    text: TextSpan(
      text: String.fromCharCode(icon.codePoint),
      style: TextStyle(fontFamily: icon.fontFamily, package: icon.fontPackage, fontSize: size, height: 1, color: color),
    ),
  )..layout();
  glyph.paint(canvas, center - glyph.size.center(Offset.zero));
  glyph.dispose();
}

TextPainter _painter(InlineSpan text, TextAlign align, TextDirection direction) =>
    TextPainter(text: text, textAlign: align, textDirection: direction, maxLines: 1, ellipsis: '…', textHeightBehavior: _even);

/// The text boxes that stand directly on a surface, with their places in it.
List<(RenderBox, Rect)> _ownTexts(RenderBox surface) {
  RenderObject? inner = surface;
  while (inner != null && inner is! RenderStack) {
    RenderObject? next;
    inner.visitChildren((x) => next ??= x);
    inner = next;
  }
  final texts = <(RenderBox, Rect)>[];
  inner?.visitChildren((x) {
    if (x is RenderBox && _isText(x)) texts.add((x, (x.parentData! as StackParentData).offset & x.size));
  });
  return texts;
}

/// True for a box made only for a text or an input, not for another surface that holds one.
bool _isText(RenderBox box) {
  if (box is! RenderConstrainedBox) return false;
  final inside = box.child;
  return inside != null && inside is! RenderDecoratedBox && inside is! RenderStack && (_paragraph(box) ?? _input(box)) != null;
}

RenderParagraph? _paragraph(RenderObject from) => _find<RenderParagraph>(from);
RenderEditable? _input(RenderObject from) => _find<RenderEditable>(from);

T? _find<T extends RenderObject>(RenderObject from) {
  if (from is T) return from;
  T? found;
  from.visitChildren((x) => found ??= _find<T>(x));
  return found;
}

bool _blank(RenderBox text) => _input(text) == null && (_paragraph(text)?.text.toPlainText().trim().isEmpty ?? true);

bool _visible(BoxDecoration box) => box.gradient != null || (box.color?.a ?? 0) > .9;

Color? _firstColor(RenderObject from) {
  final box = _find<RenderDecoratedBox>(from);
  if (box == null) return null;
  final color = switch (box.decoration) {
    BoxDecoration(:final color) => color,
    ShapeDecoration(:final color) => color,
    _ => null,
  };
  return color ?? (box.child == null ? null : _firstColor(box.child!));
}

const _page = Size(390, 844);

/// The box of the dot that the export left for a row's icon.
const _dot = Size(25, 24);

/// The tiles that held one large character in place of a picture.
const _pictures = [Size(134, 134), Size(200, 160), Size(116, 116)];

/// Room under the page for a phone that is longer than the design.
const _below = 240.0;

/// The middle of Tajawal's letters is this much of the font size above the middle of their line.
const _lift = .16;
const _even = TextHeightBehavior(leadingDistribution: TextLeadingDistribution.even);

const _teal = Color(0xFF00B59E);
const _dark = Color(0xFF006F79);
const _mint = Color(0xFFE6FAF7);
const _coral = Color(0xFFFF7A6B);
const _coralTint = Color(0xFFFFEAE5);
const _red = Color(0xFFB8423A);

final _stars = RegExp(r'^[★☆\s]+$');

/// Buttons that end, refuse or remove something; the design drew them like any other.
final _dangerous = RegExp(r'^(إلغاء الطلب|تأكيد الإلغاء|تأكيد الرفض|طلب حذف الحساب)$');

const _destinations = {
  'الرئيسية': Icons.home_rounded,
  'العمليات': Icons.route_outlined,
  'التقارير': Icons.bar_chart_rounded,
  'المزيد': Icons.grid_view_outlined,
};

/// The designer's sample of a phone's status bar; a phone shows its own, with the true time.
const _statusBar = {'10:27', '▮▮  ◉  85%'};

/// The depth of a surface that was exported flat; null for one that is not raised or has its own shadow.
BoxShadow? shadowFor(BoxDecoration box, Size size) {
  if (box.borderRadius == null || box.boxShadow != null || box.shape != BoxShape.rectangle) return null;
  if (size.shortestSide < 30 || size.width < 60 || size.height > 600) return null;
  final color = box.color;
  if (box.gradient != null || color == const Color(0xFF0B1B3B)) return _panel;
  if (color == const Color(0xFF00B59E)) return size.width < 100 ? null : _button;
  if (color != Colors.white) return null;
  return size.width >= 390 ? _sheet : _card;
}

/// The design's own card shadow, which it gave to only some of its cards.
const _card = BoxShadow(color: Color(0x140A263D), blurRadius: 12, offset: Offset(0, 4));
const _sheet = BoxShadow(color: Color(0x1F0A263D), blurRadius: 20, offset: Offset(0, -4));
const _panel = BoxShadow(color: Color(0x380B1B3B), blurRadius: 18, offset: Offset(0, 8));
const _button = BoxShadow(color: Color(0x4700B59E), blurRadius: 16, offset: Offset(0, 6));
