import 'dart:math';
import 'dart:ui' show ImageFilter;

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';

import 'brand_mark.dart';
import 'car_colours.dart';
import 'glass.dart';
import 'glass_paint.dart';
import 'glass_widgets.dart';
import 'retext.dart';
import 'row_icons.dart';
import 'screen_places.dart';
import 'skin_canvas.dart';

part 'finish_parts.dart';
part 'finish_surfaces.dart';

/// Finishes an exported Figma screen while it is painted. The export is kept as it is; the glass look of the
/// apps is put on it here, once for all screens: its page, surfaces, letters and icons are drawn anew in the
/// places that the design gave them. What the export got wrong is corrected here too: dots for icons, covered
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
  late var _letters = Retext(Glass.forRole(_role));

  void update(String role, int screen, List<Rect>? touchable) {
    if (role == _role && screen == _screen && listEquals(touchable, _touchable)) return;
    if (role != _role) _letters = Retext(Glass.forRole(role));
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
    final progress = _Progress(_role, _screen, _touchable, offset, _letters);
    progress.covered.addAll(_covers());
    final finishing = _FinishingContext(layer, offset & size, progress);
    super.paint(_Unseen(OffsetLayer(), offset & size), offset);
    super.paint(finishing, offset);
    finishing.finish();
  }

  /// What the live parts beside this screen stand over.
  Iterable<Rect> _covers() sync* {
    final page = parent;
    if (page is! RenderStack) return;
    for (var part = page.childAfter(this); part != null; part = (part.parentData! as StackParentData).nextSibling) {
      if (_find<RenderCovers>(part) case final cover?) {
        yield MatrixUtils.transformRect(cover.getTransformTo(page), Offset.zero & cover.size);
      }
    }
  }

  @override
  void dispose() {
    _layer.layer = null;
    super.dispose();
  }
}

/// What is known of the screen so far. Rectangles are in the painted canvas.
class _Progress {
  _Progress(this.role, this.screen, this.touchable, this.origin, this.letters)
    : dots = [...?rowIcons['$role $screen']],
      bare = [...?bareRowIcons['$role $screen']],
      result = resultIcons['$role $screen'];

  final String role;
  final int screen;
  final List<Rect>? touchable;
  final Offset origin;
  final Retext letters;
  Glass get glass => letters.glass;

  /// Icons not used yet: for rows exported with a dot, and for rows exported with nothing.
  final List<IconData> dots;
  final List<IconData> bare;
  final IconData? result;

  final rows = <Rect>[];
  final emptyRows = <Rect>[];
  final withIcon = <Rect>{};

  /// Rows that follow each other stand in one card: the first row of each card, with the card.
  final cards = <Offset, Rect>{};

  /// The rows that have another one of their card above them.
  final followers = <Offset>{};

  /// Surfaces in the accent colour, where the letters are light.
  final accents = <Rect>[];

  /// Places of the page, not of the canvas, that live parts stand over.
  final covered = <Rect>[];

  bool isCovered(Rect here) => covered.any((x) {
    if (!x.overlaps(here)) return false;
    final both = x.intersect(here);
    return both.width * both.height > here.width * here.height * .8;
  });

  /// The top of a page that was drawn dark and is clear here.
  Rect? clearHead;

  /// Stacks that draw a car, which has colours of its own.
  final _cars = <RenderStack, CarColours?>{};
  CarColours? carOf(RenderObject child) => switch (child.parent) {
    final RenderStack stack => _cars.putIfAbsent(stack, () {
      final first = stack.firstChild;
      if (first == null || !_carSides.contains(_firstColor(first))) return null;
      return _bodyOf(stack) ?? CarColours.silver;
    }),
    _ => null,
  };

  /// The car that is drawn now.
  CarColours? car;

  /// A card with an offer.
  Rect? offer;

  /// The map of the screen, when it has one.
  Rect? map;

  /// The sheet over it.
  Rect? sheet;

  /// Low surfaces that hold no text of their own, for the label drawn over them.
  final blank = <Rect>[];

  /// How far a text moves to stand in the middle of its surface.
  final moves = <RenderObject, Offset>{};

  /// True where the title of the page is written again under its picture.
  bool get saysTwice => result != null && !const {'rider 39', 'rider 40'}.contains('$role $screen');

  bool unclipped = false;
  bool hasBack = false;

  /// Inside something that already has its own colours.
  bool plain = false;

  bool touches(Rect area) => touchable?.any((x) => x.shift(origin).contains(area.center)) ?? true;

  final _known = <RenderStack>{};

  /// Finds the rows of the page that follow each other before the first of them is drawn.
  void learn(RenderStack page) {
    if (!_known.add(page)) return;
    final found = <Rect>[];
    page.visitChildren((child) {
      if (child is! RenderBox || child.size != _row) return;
      final surface = _find<RenderDecoratedBox>(child);
      if (surface == null || !_visible(surface.decoration) || _ownTexts(surface).every((x) => _blank(x.$1))) return;
      final here = placed(role, screen, (child.parentData! as StackParentData).offset & child.size);
      if (!isCovered(here)) found.add(here.shift(origin));
    });
    found.sort((a, b) => a.top.compareTo(b.top));
    for (var i = 0; i < found.length;) {
      var last = i;
      while (last + 1 < found.length && found[last + 1].top - found[last].top < 78) {
        last++;
        followers.add(found[last].topLeft);
      }
      cards[found[i].topLeft] = Rect.fromLTRB(found[i].left, found[i].top - 3, found[i].right, found[last].bottom + 3);
      i = last + 1;
    }
  }

  /// The colour of letters that stand around [place].
  Color Function(Color) inkAt(Offset place) {
    final lit = accents.any((x) => x.contains(place));
    if (offer?.contains(place) ?? false) return (_) => glass.dark ? glass.accent : glass.ink;
    return (drawn) => switch (drawn.toARGB32()) {
      0xFFFFFFFF => lit ? glass.onMain : glass.ink,
      0xFF7FECE0 => lit ? glass.onMain.withValues(alpha: .82) : glass.accent,
      _ => lit ? glass.onMain : glass.dressed(drawn),
    };
  }
}

/// Paints everything once without drawing it. Flutter tells a page to draw itself again only for parts that were
/// painted before, and the finish draws many parts itself in place of painting them.
class _Unseen extends PaintingContext {
  _Unseen(super.containerLayer, super.estimatedBounds);

  static final _nothing = NoCanvas();

  @override
  Canvas get canvas => _nothing;

  @override
  PaintingContext createChildContext(ContainerLayer childLayer, Rect bounds) => _Unseen(childLayer, bounds);
}

class _FinishingContext extends PaintingContext {
  _FinishingContext(super.containerLayer, super.estimatedBounds, this.at);

  final _Progress at;
  Glass get glass => at.glass;

  SkinCanvas? _skin;

  /// Where the child that is drawn now stands.
  Offset _place = Offset.zero;

  Color _shade(Color drawn) {
    if (at.accents.any((x) => x.contains(_place))) return glass.lit(drawn);
    if (drawn == Colors.white && (at.clearHead?.contains(_place) ?? false)) return glass.ink;
    // The end of a drawn route. A colour read back from a brush is rounded, so its bytes are compared.
    if (drawn.toARGB32() == _coral.toARGB32() && _onMap(_place)) return glass.map.end;
    return glass.shaped(drawn);
  }

  /// The canvas for what is already in the right colours.
  Canvas get raw => super.canvas;

  /// What the export draws itself goes through here and comes out in the colours of the app.
  @override
  Canvas get canvas {
    final now = raw;
    if (at.car case final car?) {
      return SkinCanvas(now, (drawn) => car.part(drawn, glass), shine: car.shine(glass));
    }
    if (at.plain) return now;
    if (!identical(_skin?.raw, now)) _skin = SkinCanvas(now, _shade);
    return _skin!;
  }

  void finish() {
    for (final row in at.rows) {
      if (!at.withIcon.contains(row) && at.bare.isNotEmpty) _tile(row, at.bare.removeAt(0));
    }
    if (_signIns.contains('${at.role} ${at.screen}')) {
      BrandMark.sign(raw, at.origin + const Offset(195, 512), 136, at.role, glass);
    }
    stopRecordingIfNeeded();
  }

  @override
  PaintingContext createChildContext(ContainerLayer childLayer, Rect bounds) =>
      _FinishingContext(childLayer, bounds, at);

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
      clipPath = Path()..addRRect(RRect.fromRectAndRadius(bounds, const Radius.circular(22)));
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
    if (at.plain || child is! RenderBox) return super.paintChild(child, offset);
    var area = offset & child.size;
    if (child.parent case final RenderStack stack when stack.size == _page) {
      at.learn(stack);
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
      if (area.height < 600 && at.isCovered(area.shift(-at.origin))) return;
    }
    if (at.carOf(child) case final car?) {
      at
        ..plain = true
        ..car = car;
      super.paintChild(child, offset);
      at
        ..plain = false
        ..car = null;
      return;
    }
    if (child is RenderAsDrawn) {
      if (area.width >= 390) at.map ??= area;
      at.plain = true;
      if (area.width < 390) {
        // A map that stands on the page like a card.
        final card = RRect.fromRectAndRadius(Offset.zero & child.size, const Radius.circular(22));
        pushClipRRect(true, offset, card.outerRect, card, (inner, at) => inner.paintChild(child, at));
      } else {
        super.paintChild(child, offset);
      }
      at.plain = false;
      return;
    }
    if (_leftOut(child, area)) return;
    if (_redrawn(child, area)) return;

    offset += at.moves[child] ?? _misplaced(child, area);
    if (child is RenderDecoratedBox && child.decoration is BoxDecoration) {
      return _surface(child, child.decoration as BoxDecoration, offset);
    }
    if (child is RenderParagraph) return _text(child, offset);
    if (child is RenderDecoratedBox) _place = area.center;
    super.paintChild(child, offset);
  }

  /// Draws [child] with nothing changed but its colours.
  void _asIs(RenderObject child, Offset offset) => super.paintChild(child, offset);
}
