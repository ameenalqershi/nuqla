part of 'screen_finish.dart';

/// The parts of a screen that the export left out or drew poorly, and its letters.
extension _Parts on _FinishingContext {
  /// What a real screen does not show.
  bool _leftOut(RenderBox child, Rect area) {
    final here = area.shift(-at.origin);
    if (child is RenderParagraph && here.top < 40 && _statusBar.contains(child.text.toPlainText())) return true;
    if (child.size == const Size(106, 4) && here.top > 800) return true; // the phone's own home bar
    if (_isBar(child) && _measured(child)) return true;
    if (at.role == 'rider' && _oldMark(here)) return true;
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

  /// The first mark of the project, on the welcome and on the map: the mark of فائد is drawn in its place.
  bool _oldMark(Rect here) {
    Rect? place;
    if (at.screen == 1) {
      if (here.top == 326 && here.height == 22) return true;
      if (here.topLeft == const Offset(145, 129)) place = const Rect.fromLTWH(82, 168, 226, 0);
    } else if (at.screen == 2) {
      if (here.topLeft == const Offset(235, 53) && here.width == 85) return true;
      if (here.topLeft == const Offset(330, 49)) place = const Rect.fromLTWH(282, 73, 88, 0);
    }
    if (place == null) return false;
    final letters = at.screen == 1 ? glass.onMain : glass.ink;
    BrandMark.paint(raw, place.center + at.origin, place.width, letters);
    return true;
  }

  /// True for a sample bar of a chart whose live bars are drawn in its place.
  bool _measured(RenderBox bar) => switch (bar.parent) {
    final RenderStack chart => _find<RenderMeasuredBar>(chart) != null,
    _ => false,
  };

  /// What the export drew poorly, drawn anew in the same place.
  bool _redrawn(RenderBox child, Rect area) {
    final here = area.shift(-at.origin);
    if (child is! RenderConstrainedBox) return false;
    final size = child.size;

    if (here.top > 40 && here.top < 60 && here.left > 330) {
      final thin = size == const Size(23, 23), thick = _paragraph(child)?.text.toPlainText() == '›';
      if (thin || thick) {
        at.hasBack = at.touches(area);
        if (at.hasBack) {
          final center = Offset(at.origin.dx + 350, area.center.dy);
          glass.paintRound(raw, center, 20, Icons.arrow_forward_rounded, 21, frosted: _onMap(center));
        }
        return true;
      }
    }
    if (_pictures.contains(size) && at.result != null) {
      glass.paintOrb(raw, area.center, at.result!, alarming: _firstColor(child) == _coralTint);
      return true;
    }
    if (at.rows.lastOrNull case final row? when row.contains(area.center)) {
      if (size == const Size(22, 22) && area.left > row.right - 60) {
        _tile(row);
        _asIs(child, _tileOf(row).center - const Offset(11, 11));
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
      glass.paintTile(raw, tile, alarming: true);
      paintIcon(raw, Icons.location_off_outlined, tile.center, 28, glass.bad);
      return true;
    }
    // The ends of a route are circles; on most screens the export stretched them with the map.
    if (size.width > 18 && size.width < 23 && size.height < 70 && (size.height - size.width).abs() > .5) {
      final color = _firstColor(child);
      if (color == _teal || color == _coral) {
        raw.drawCircle(area.center, 11, Paint()..color = glass.solid);
        raw.drawCircle(area.center, 7.5, Paint()..color = color == _teal ? glass.map.person : glass.map.end);
        return true;
      }
    }
    return false;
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
        return Offset(0, surface.center.dy - area.center.dy);
      }
    }
    return Offset.zero;
  }

  void _text(RenderParagraph child, Offset offset) {
    final here = offset - at.origin, text = child.text.toPlainText();
    final size = child.text.style?.fontSize ?? 14;
    final heading = size >= 25 && (here.dy - 52).abs() < 2 && here.dx == 20 && child.size.width == 302;
    if (heading && at.saysTwice) return; // the same words stand under the illustration
    // The second line starts where the title starts, not under the arrow.
    final under = at.hasBack && child.size.width == 350 && here.dx == 20 && (here.dy - 90.5).abs() < 1 && size == 13;
    final ink = _stars.hasMatch(text) ? (Color _) => Glass.star : at.inkAt(offset + child.size.center(Offset.zero));
    final end = at.letters.paint(raw, child, under ? offset.translate(-48, 0) : offset, dressed: ink, oneLine: heading);
    // A title ends like the mark: with its dot.
    final title =
        heading || size >= 25 && here.dy < 70 && at.map == null && (here.dx + child.size.width - 370).abs() < 1;
    if (title && _plainEnd.hasMatch(text)) raw.drawCircle(end.translate(-7, -4.6), 3.1, Paint()..color = Glass.dot);
  }

  void _navigation(RenderBox child, Offset offset, List<(RenderBox, Rect)> labels) {
    final bar = Rect.fromLTWH(offset.dx + 12, offset.dy - 2, 366, 68);
    _frosted(RRect.fromRectAndRadius(bar, const Radius.circular(25)), clear: .22);
    for (final (label, place) in labels) {
      final words = _paragraph(label), icon = _destinations[words?.text.toPlainText()];
      if (words == null || icon == null) continue;
      final home = icon == Icons.home_rounded, middle = offset.dx + 12 + (place.center.dx - 0) * 366 / 390;
      if (home) {
        final here = Rect.fromCenter(center: Offset(middle, bar.center.dy), width: 82, height: 56);
        raw.drawRRect(RRect.fromRectAndRadius(here, const Radius.circular(19)), Paint()..color = glass.tint);
      }
      final color = home ? glass.accent : glass.quiet;
      paintIcon(raw, icon, Offset(middle, bar.top + 25), 23, color);
      at.letters.paint(
        raw,
        words,
        Offset(middle - place.width / 2, bar.top + 48 - words.size.height / 2),
        width: place.width,
        size: 12,
        dressed: (_) => color,
      );
    }
  }

  void _control(Rect area, ScreenPlace place, RenderParagraph label) {
    if (place.icon case final icon?) return glass.paintRound(raw, area.center, area.width / 2, icon, 23);
    final shape = RRect.fromRectAndRadius(area, const Radius.circular(15));
    if (place.danger) {
      glass.paintTinted(raw, shape, glass.bad);
    } else {
      glass.paintCard(raw, shape, raised: false);
    }
    _label(area, label, size: place.danger ? 16 : null, color: place.danger ? glass.bad : null);
  }

  void _label(Rect area, RenderParagraph label, {Color? color, double? size}) => at.letters.paint(
    raw,
    label,
    Offset(area.left + 8, area.center.dy - label.size.height / 2),
    width: area.width - 16,
    align: TextAlign.center,
    size: size,
    dressed: color == null ? at.inkAt(area.center) : (_) => color,
  );

  Rect _tileOf(Rect row) => Rect.fromCenter(center: Offset(row.right - 34, row.center.dy), width: 40, height: 40);

  void _tile(Rect row, [IconData? icon, Color? ink]) {
    at.withIcon.add(row);
    final alarming = alarmingIcons.contains(icon), tile = _tileOf(row);
    final tone = ink == null || ink == _dark || ink == _teal ? null : glass.dressed(ink);
    glass.paintTile(raw, tile, alarming: alarming, tone: tone);
    if (icon != null) paintIcon(raw, icon, tile.center, 21, alarming ? glass.bad : tone ?? glass.accent);
  }
}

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
  return inside != null &&
      inside is! RenderDecoratedBox &&
      inside is! RenderStack &&
      (_paragraph(box) ?? _input(box)) != null;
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

bool _visible(Decoration box) => box is BoxDecoration && (box.gradient != null || (box.color?.a ?? 0) > .9);

/// The colours of the car that is drawn in [from].
CarColours? _bodyOf(RenderObject from) {
  if (from case RenderDecoratedBox(:final ShapeDecoration decoration)) {
    if (CarColours.of(decoration.color) case final car?) return car;
  }
  CarColours? found;
  from.visitChildren((x) => found ??= _bodyOf(x));
  return found;
}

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

/// The bars of the charts are all this wide.
bool _isBar(RenderBox box) =>
    box.size.width > 34 && box.size.width < 34.6 && box is RenderConstrainedBox && _firstColor(box) != null;

const _page = Size(390, 844);
const _row = Size(350, 65);

/// The box of the dot that the export left for a row's icon.
const _dot = Size(25, 24);

/// The tiles that held one large character in place of a picture.
const _pictures = [Size(134, 134), Size(200, 160), Size(116, 116)];

/// Room under the page for a phone that is longer than the design.
const _below = 240.0;

// The colours of the export that tell what a surface is.
const _teal = Color(0xFF00B59E);
const _dark = Color(0xFF006F79);
const _navy = Color(0xFF0B1B3B);
const _pale = Color(0xFFF4F8FA);
const _coral = Color(0xFFFF7A6B);
const _coralTint = Color(0xFFFFEAE5);
const _peach = Color(0xFFFFE4DF);

/// The pages that ask who is there, and have room for the mark.
const _signIns = {'rider 11', 'captain 44', 'control 38'};

/// The dark sides of the drawn cars.
const _carSides = [Color(0xFF1D3442), Color(0xFF102D4A)];

/// Words that end with a letter, where a dot can follow.
final _plainEnd = RegExp(r'[\u0621-\u064A\u064B]$');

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
