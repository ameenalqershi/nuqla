import 'package:flutter/material.dart';

import 'glass.dart';

/// Draws the glass itself; every surface of the apps comes from here.
extension GlassPaint on Glass {
  static const _soft = MaskFilter.blur(BlurStyle.normal, 11);

  /// The page: one colour with four wide lights in it.
  void paintBackdrop(Canvas canvas, Size size) {
    canvas.drawRect(Offset.zero & size, Paint()..color = backdrop);
    void light(double x, double y, double w, double h, Color color, double reach) {
      final area = Rect.fromCenter(
        center: Offset(size.width * x, size.height * y),
        width: size.width * w * 2,
        height: size.height * h * 2,
      );
      canvas.save();
      canvas.translate(area.center.dx, area.center.dy);
      canvas.scale(area.width / 2, area.height / 2);
      canvas.drawCircle(
        Offset.zero,
        1,
        Paint()
          ..shader = RadialGradient(
            colors: [
              color,
              color.withValues(alpha: color.a * .42),
              color.withValues(alpha: 0),
            ],
            stops: [0, reach * .55, reach],
          ).createShader(Rect.fromCircle(center: Offset.zero, radius: 1)),
      );
      canvas.restore();
    }

    light(.94, .04, .85, .44, blobs[0], .95);
    light(.02, .36, .90, .46, blobs[2], .95);
    light(.86, .78, .95, .48, blobs[1], .95);
    light(.08, 1.0, .80, .38, blobs[0], .95);
  }

  /// The shadow falls only beside the glass, never through it.
  void _cast(Canvas canvas, RRect shape, Color color, {double drop = 11, double inset = 9}) {
    canvas.save();
    canvas.clipPath(
      Path()
        ..fillType = PathFillType.evenOdd
        ..addRect(shape.outerRect.inflate(60))
        ..addRRect(shape),
    );
    canvas.drawRRect(
      shape.deflate(inset).shift(Offset(0, drop)),
      Paint()
        ..color = color
        ..maskFilter = _soft,
    );
    canvas.restore();
  }

  void _edges(Canvas canvas, RRect shape, Color color) {
    canvas.drawRRect(
      shape.deflate(.5),
      Paint()
        ..style = PaintingStyle.stroke
        ..strokeWidth = 1
        ..shader = LinearGradient(
          begin: Alignment.topCenter,
          end: Alignment.bottomCenter,
          colors: [
            color.withValues(alpha: (color.a * 1.5).clamp(0, 1)),
            color.withValues(alpha: color.a * .72),
          ],
        ).createShader(shape.outerRect),
    );
  }

  /// Clear glass: a card on the page.
  void paintCard(Canvas canvas, RRect shape, {double more = 1, bool raised = true}) {
    if (raised && !dark) _cast(canvas, shape, cast);
    canvas.drawRRect(shape, Paint()..shader = sheen(more).createShader(shape.outerRect));
    _edges(canvas, shape, edge);
  }

  /// Frosted glass, over a map or a page that moves.
  void paintPane(Canvas canvas, RRect shape, {double clear = .16, bool raised = true}) {
    if (raised) _cast(canvas, shape, dark ? cast : cast.withValues(alpha: .34), drop: 9, inset: 5);
    canvas.drawRRect(shape, Paint()..color = solid.withValues(alpha: 1 - clear));
    if (dark) canvas.drawRRect(shape, Paint()..shader = sheen(.55).createShader(shape.outerRect));
    _edges(canvas, shape, edge);
  }

  /// A place to write in.
  void paintField(Canvas canvas, RRect shape, {bool lit = false}) {
    canvas.drawRRect(shape, Paint()..color = fill.withValues(alpha: (strength * (dark ? .8 : 1.15)).clamp(0, 1)));
    canvas.drawRRect(
      shape.deflate(lit ? 1 : .5),
      Paint()
        ..style = PaintingStyle.stroke
        ..strokeWidth = lit ? 2 : 1
        ..color = lit ? Glass.dot : ink.withValues(alpha: dark ? .17 : .13),
    );
  }

  /// A quiet button, or anything set into the glass.
  void paintWell(Canvas canvas, RRect shape, {Color? color}) => canvas.drawRRect(shape, Paint()..color = color ?? well);

  /// A button that ends or removes something, or a message that asks for care.
  void paintTinted(Canvas canvas, RRect shape, Color tone) {
    canvas.drawRRect(shape, Paint()..color = tone.withValues(alpha: dark ? .16 : .12));
    _edges(canvas, shape, tone.withValues(alpha: .26));
  }

  /// A card with an offer: the one thing on a page that is all orange.
  void paintOffer(Canvas canvas, RRect shape) {
    if (dark) {
      paintCard(canvas, shape);
      return paintTinted(canvas, shape, Glass.dot);
    }
    _cast(canvas, shape, Glass.dot.withValues(alpha: .34), drop: 10, inset: 12);
    const warm = LinearGradient(
      begin: Alignment.topRight,
      end: Alignment.bottomLeft,
      colors: [Color(0xFFFF8F40), Glass.dot],
    );
    canvas.drawRRect(shape, Paint()..shader = warm.createShader(shape.outerRect));
    _shine(canvas, shape);
  }

  /// The one main button of a screen.
  void paintMain(Canvas canvas, RRect shape) {
    _cast(canvas, shape, _under(.36), drop: 10, inset: 11);
    canvas.drawRRect(shape, Paint()..shader = glow.createShader(shape.outerRect));
    _shine(canvas, shape);
  }

  /// The main button of a page that is all in the main colour.
  void paintMainOnAccent(Canvas canvas, RRect shape) {
    _cast(canvas, shape, const Color(0x59000000), drop: 10, inset: 11);
    canvas.drawRRect(shape, Paint()..color = onMain);
  }

  void _shine(Canvas canvas, RRect shape) => canvas.drawRRect(
    shape.deflate(.5),
    Paint()
      ..style = PaintingStyle.stroke
      ..strokeWidth = 1
      ..shader = const LinearGradient(
        begin: Alignment.topCenter,
        end: Alignment.bottomCenter,
        colors: [Color(0x80FFFFFF), Color(0x14FFFFFF)],
      ).createShader(shape.outerRect),
  );

  /// The shadow of something in the main colour; white casts a dark one.
  Color _under(double alpha) => main.computeLuminance() > .7 ? const Color(0x66000000) : main.withValues(alpha: alpha);

  /// The card that carries the one number a screen is about.
  void paintHero(Canvas canvas, RRect shape, {bool raised = true}) {
    if (raised) _cast(canvas, shape, _under(.34), drop: 14, inset: 14);
    canvas.drawRRect(shape, Paint()..shader = hero.createShader(shape.outerRect));
    canvas.save();
    canvas.clipRRect(shape);
    // The dot of the mark, so close that only a part of it is seen, and its glow on the card.
    final area = shape.outerRect, far = area.height > 700;
    final center = area.topLeft + (far ? const Offset(24, 40) : const Offset(14, 4)), radius = far ? 96.0 : 48.0;
    final glowing = Rect.fromCircle(center: center, radius: radius * 3.4);
    canvas.drawRect(
      glowing,
      Paint()
        ..shader = RadialGradient(
          colors: [onHero.withValues(alpha: .30), onHero.withValues(alpha: 0)],
        ).createShader(glowing),
    );
    canvas.drawCircle(center, radius, Paint()..color = onHero);
    canvas.restore();
    if (raised) _shine(canvas, shape);
  }

  /// The small tile behind the icon of a row.
  void paintTile(Canvas canvas, Rect tile, {bool alarming = false, Color? tone}) => canvas.drawRRect(
    RRect.fromRectAndRadius(tile, Radius.circular(tile.width * .34)),
    Paint()
      ..color = tone != null
          ? tone.withValues(alpha: dark ? .16 : .12)
          : alarming
          ? alarm
          : tint,
  );

  /// A round control over a map, or the way back.
  void paintRound(Canvas canvas, Offset center, double radius, IconData icon, double size, {bool frosted = true}) {
    final shape = RRect.fromRectAndRadius(
      Rect.fromCircle(center: center, radius: radius),
      Radius.circular(radius * .70),
    );
    frosted ? paintPane(canvas, shape, clear: .10) : paintCard(canvas, shape);
    paintIcon(canvas, icon, center, size, ink);
  }

  /// The picture of a screen that tells how something ended.
  void paintOrb(Canvas canvas, Offset center, IconData icon, {required bool alarming}) {
    final tone = alarming ? bad : main, shine = alarming ? bad : Glass.dot;
    Paint halo(double radius, double alpha) => Paint()
      ..shader = RadialGradient(
        colors: [
          shine.withValues(alpha: alpha),
          shine.withValues(alpha: 0),
        ],
      ).createShader(Rect.fromCircle(center: center, radius: radius));
    canvas.drawCircle(center, 112, halo(112, dark ? .34 : .30));
    for (final (radius, more) in const [(82.0, .55), (62.0, .9)]) {
      final ring = RRect.fromRectAndRadius(Rect.fromCircle(center: center, radius: radius), Radius.circular(radius));
      paintCard(canvas, ring, more: more, raised: false);
    }
    final core = RRect.fromRectAndRadius(Rect.fromCircle(center: center, radius: 42), const Radius.circular(42));
    _cast(canvas, core, tone.withValues(alpha: .4), drop: 12, inset: 8);
    final light = alarming
        ? Color.lerp(tone, dark ? Colors.white : const Color(0xFFFF6A52), dark ? .18 : .42)!
        : mainLit;
    canvas.drawRRect(
      core,
      Paint()
        ..shader = LinearGradient(
          begin: Alignment.topCenter,
          end: Alignment.bottomCenter,
          colors: [light, tone],
        ).createShader(core.outerRect),
    );
    _shine(canvas, core);
    paintIcon(canvas, icon, center, 40, alarming ? (dark ? const Color(0xFF2B0502) : Colors.white) : onMain);
  }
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
