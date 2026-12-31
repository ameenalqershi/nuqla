part of 'screen_finish.dart';

/// The surfaces of a screen, each drawn as the kind of glass that it is.
extension _Surfaces on _FinishingContext {
  bool _onMap(Offset place) => at.map?.contains(place) ?? false;

  /// Goes on with what stands inside a surface that is already drawn.
  void _inside(RenderDecoratedBox child, Offset offset) {
    if (child.child case final inside?) paintChild(inside, offset);
  }

  void _surface(RenderDecoratedBox child, BoxDecoration box, Offset offset) {
    final area = offset & child.size, color = box.color;
    if (child.size == _page && color == _pale && box.borderRadius != null) return _inside(child, offset); // the page
    if (!_visible(box)) return _asIs(child, offset);
    if (color == _pale && box.borderRadius == null) {
      // The ground of a map.
      if (area.width >= 390) at.map ??= area;
      final corner = Radius.circular(area.width < 390 ? 22 : 0);
      raw.drawRRect(RRect.fromRectAndRadius(area, corner), Paint()..color = glass.map.land);
      return _inside(child, offset);
    }
    if (box.gradient != null && area.width >= 390) return _head(child, offset, area);
    if (box.borderRadius == null || area.width < 60 || area.height < 28) return _small(child, box, offset);

    final texts = _ownTexts(child), full = texts.where((x) => !_blank(x.$1)).toList();
    final row = child.size == _row;
    if (row && full.isEmpty) {
      at.emptyRows.add(area);
      return;
    }
    if (color == Colors.white && area.width >= 390) {
      if (area.height == 64) return _navigation(child, offset, texts);
      _sheet(area, box.borderRadius!.resolve(TextDirection.rtl).topLeft);
      return _inside(child, offset);
    }
    final label = area.height <= 60 && full.length == 1 ? _paragraph(full.single.$1) : null;
    if (area.height <= 60 && full.isEmpty) at.blank.add(area);
    if (full.isNotEmpty && area.height <= 160 && label == null) {
      final top = full.map((x) => x.$2.top).reduce(min), bottom = full.map((x) => x.$2.bottom).reduce(max);
      for (final (text, _) in full) {
        at.moves[text] = Offset(row ? -14 : 0, (area.height - top - bottom) / 2);
      }
    }
    if (row) {
      _rowOf(area);
    } else if (_shape(area, box, label)) {
      return;
    }
    if (label != null) return _label(area, label);
    _inside(child, offset);
  }

  /// Draws a surface by its colour and size; true when its label is drawn too.
  bool _shape(Rect area, BoxDecoration box, RenderParagraph? label) {
    final color = box.color, round = box.borderRadius!.resolve(TextDirection.rtl).topLeft.x;
    RRect shape(double radius) => RRect.fromRectAndRadius(area, Radius.circular(radius));
    if (color == _teal) {
      if (label != null && _dangerous.hasMatch(label.text.toPlainText())) {
        glass.paintTinted(raw, shape(17), glass.bad);
        _label(area, label, color: glass.bad);
        return true;
      }
      if (at.accents.any((x) => x.contains(area.center))) {
        glass.paintMainOnAccent(raw, shape(17));
        if (label != null) _label(area, label, color: glass.main);
        return true;
      }
      at.accents.add(area);
      glass.paintMain(raw, shape(17));
    } else if (box.gradient != null || color == _navy) {
      if (area.height < 100) {
        // A message over the map.
        _frosted(shape(20), clear: .22);
      } else {
        at.accents.add(area);
        glass.paintHero(raw, shape(28));
      }
    } else if (color == Colors.white) {
      if (at.accents.any((x) => x.contains(area.center))) {
        glass.paintWell(raw, shape(16), color: glass.onMain.withValues(alpha: .16));
      } else if (area.height == 75 && round < 20) {
        glass.paintField(raw, shape(17));
      } else if (_onMap(area.center) && !_inSheet(area)) {
        _frosted(shape(max(round, 16)), clear: .16);
      } else {
        glass.paintCard(raw, shape(area.height <= 60 ? 16 : 22), raised: area.height > 60);
      }
    } else if (color == _peach) {
      // An offer, not a warning.
      at.offer = area;
      glass.paintOffer(raw, shape(22));
    } else if (box.border != null) {
      // The chosen one of several.
      glass.paintWell(raw, shape(20), color: glass.tint);
      raw.drawRRect(
        shape(20).deflate(.9),
        Paint()
          ..style = PaintingStyle.stroke
          ..strokeWidth = 1.8
          ..color = Glass.dot,
      );
    } else {
      glass.paintWell(raw, shape(max(round, 14)), color: glass.dressed(color!));
    }
    return false;
  }

  /// Rows that follow each other share one card, with a line between them.
  void _rowOf(Rect area) {
    at.rows.add(area);
    final card = at.cards[area.topLeft] ?? (at.followers.contains(area.topLeft) ? null : area);
    if (card != null) return glass.paintCard(raw, RRect.fromRectAndRadius(card, const Radius.circular(22)));
    raw.drawRect(
      Rect.fromLTRB(area.left + 16, area.top - 6, area.right - 66, area.top - 5),
      Paint()..color = glass.line,
    );
  }

  /// The coloured top of a page, or a page that is all colour.
  void _head(RenderDecoratedBox child, Offset offset, Rect area) {
    // The control room's first page keeps its numbers on clear glass, under a plain title.
    if (at.role == 'control') {
      at.clearHead = area;
    } else {
      final full = area.height > 700;
      final shape = RRect.fromRectAndCorners(
        full ? Rect.fromLTWH(area.left, area.top, area.width, area.height + _below) : area,
        bottomLeft: Radius.circular(full ? 0 : 34),
        bottomRight: Radius.circular(full ? 0 : 34),
      );
      at.accents.add(shape.outerRect);
      glass.paintHero(raw, shape, raised: false);
    }
    _inside(child, offset);
  }

  void _small(RenderDecoratedBox child, BoxDecoration box, Offset offset) {
    final area = offset & child.size;
    if (box.color == Colors.white && area.width == area.height && area.width > 40) {
      // The round button of the way back is drawn with its arrow.
      final back = _paragraph(child)?.text.toPlainText() == '›';
      if (!back) _frosted(RRect.fromRectAndRadius(area, Radius.circular(area.width * .35)), clear: .10);
      return _inside(child, offset);
    }
    if (_isBarColor(box.color) && area.width > 34 && area.width < 34.6) {
      final bar = RRect.fromRectAndCorners(
        Rect.fromCenter(center: area.center, width: 26, height: area.height),
        topLeft: const Radius.circular(8),
        topRight: const Radius.circular(8),
        bottomLeft: const Radius.circular(3),
        bottomRight: const Radius.circular(3),
      );
      raw.drawRRect(bar, Paint()..shader = glass.bar(best: box.color == _teal).createShader(area));
      return;
    }
    _place = area.center;
    _asIs(child, offset);
  }

  bool _isBarColor(Color? color) => color == _teal || color == const Color(0xFFA7E5DD);

  bool _inSheet(Rect area) => at.sheet != null && area.top >= at.sheet!.top;

  /// A sheet stands on the lower edge of the phone, however long the phone is.
  void _sheet(Rect area, Radius corner) {
    at.sheet = area;
    final shape = RRect.fromLTRBAndCorners(
      area.left - 1,
      area.top,
      area.right + 1,
      area.bottom + _below,
      topLeft: const Radius.circular(32),
      topRight: const Radius.circular(32),
    );
    _frosted(shape, clear: glass.dark ? .12 : .20);
  }

  /// Glass that blurs what is behind it, where there is a map behind it.
  void _frosted(RRect shape, {required double clear}) {
    final behind = at.map?.intersect(shape.outerRect);
    if (behind != null && behind.width > 0 && behind.height > 0) {
      pushClipRRect(true, Offset.zero, behind, shape, (context, _) {
        context.pushLayer(
          BackdropFilterLayer(filter: ImageFilter.blur(sigmaX: 12, sigmaY: 12)),
          (_, _) {},
          Offset.zero,
        );
      });
    }
    glass.paintPane(raw, shape, clear: clear);
  }
}
