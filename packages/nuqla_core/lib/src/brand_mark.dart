import 'dart:math' show pi;

import 'package:flutter/material.dart';

import 'glass.dart';
import 'glass_paint.dart';

/// The mark of فائد, "Faid" and its orange dot, as shapes: measured from the picture that the owner gave.
///
/// The picture files of the apps are drawn from the same shapes, see `docs/design/brand`.
abstract final class BrandMark {
  /// The mark in the units of that picture, from the left of the F to the right of the dot.
  static const bounds = Rect.fromLTRB(298, 434.2, 815.5, 627.9);

  static const _dot = Offset(788.8, 600.7), _point = Offset(578, 455.3);
  static final _letters = _read(
    'M298 445.5H419V478.9H337.8V522.1H410.6V555.2H337.8V625.9H298Z '
    'M505.3 541.2C505.3 534 505.9 528.1 500.5 522 C496 516.9 489 515.8 482.5 515.8C467.1 515.8 463.4 518.9 458.6 531'
    'H423.8C425 523.5 425.8 517.4 429.5 511.1C432.7 505.6 437.3 501.3 442.5 497.75C454.1 489.9 468.65 487.1 482.5 487.1'
    'C509.2 487.1 537 497.5 541.5 527C542.3 533 542.4 539 542.4 545V625.9H506.8V607.6H505.9'
    'C500.7 613.5 496.5 618.5 489.5 622C481.8 625.9 473.1 627.85 464.5 627.85C439.7 627.85 418.15 614.3 418.15 587.5'
    'C418.15 540.8 472.1 545.35 505.3 541.2Z '
    'M505.3 564.9C491 566.1 455.2 564.2 455.2 583.5C455.2 595.2 464.9 600.25 475.5 600.25'
    'C484 600.25 493.3 598 499.3 591.5C502 588.5 503.7 584.6 504.5 580.7C505 578.3 505.3 576 505.3 573.5Z '
    'M558.8 490.4H597.2V625.9H558.8Z '
    'M708 506.8V443.2H745.7V625.9H709.3V604.2H708.5C698.1 619.2 686.8 627.9 667.5 627.9'
    'C628.7 627.9 608.4 592.7 608.4 557.5C608.4 522.6 628.9 487.15 667.5 487.15C676 487.15 683.8 488.65 691.4 492.5'
    'C694.6 494.2 697.5 496 700.3 498.5C703.1 501 705.5 503.9 708 506.8Z '
    'M647.1 557.4C647.1 567 649.2 577 654.5 584.5C659.7 591.8 667.4 596.4 676.5 596.4'
    'C699.3 596.4 708 577.75 708 557.5C708 539.1 700.6 517.25 678.5 517.25C654.3 517.25 647.1 539 647.1 557.4Z',
  )..addOval(Rect.fromCircle(center: _point, radius: 21.05));

  /// The height of the mark at a [width].
  static double heightAt(double width) => width * bounds.height / bounds.width;

  /// Draws the mark [width] wide around [center].
  static void paint(Canvas canvas, Offset center, double width, Color letters) {
    canvas.save();
    canvas.translate(center.dx, center.dy);
    canvas.scale(width / bounds.width);
    canvas.translate(-bounds.center.dx, -bounds.center.dy);
    canvas.drawPath(_letters, Paint()..color = letters);
    canvas.drawCircle(_dot, 26.7, Paint()..color = Glass.dot);
    canvas.restore();
  }

  /// The few commands that the shapes are written with: M, H, V, C and Z.
  static Path _read(String shapes) {
    final path = Path()..fillType = PathFillType.evenOdd;
    var x = 0.0, y = 0.0;
    for (final part in RegExp('([MHVCZ])([^MHVCZ]*)').allMatches(shapes)) {
      final n = [for (final v in RegExp(r'[\d.]+').allMatches(part[2]!)) double.parse(v[0]!)];
      switch (part[1]) {
        case 'M':
          path.moveTo(x = n[0], y = n[1]);
        case 'H':
          path.lineTo(x = n[0], y);
        case 'V':
          path.lineTo(x, y = n[0]);
        case 'C':
          path.cubicTo(n[0], n[1], n[2], n[3], x = n[4], y = n[5]);
        case 'Z':
          path.close();
      }
    }
    return path;
  }

  /// The mark of one app: the captain's and the control room's say below it whose it is.
  static void sign(Canvas canvas, Offset center, double width, String role, Glass glass) {
    final high = heightAt(width);
    final name = switch (role) {
      'captain' => 'كابتن',
      'control' => 'الإدارة',
      _ => null,
    };
    paint(canvas, name == null ? center : center.translate(0, -high * .45), width, glass.ink);
    if (name == null) return;
    final tall = high * .5;
    final words = TextPainter(
      textDirection: TextDirection.rtl,
      text: TextSpan(
        text: name,
        style: glass.title(tall * .56, color: glass.onMain, weight: FontWeight.w700),
      ),
    )..layout();
    final pill = Rect.fromCenter(
      center: center.translate(0, high * .58),
      width: words.width + tall * 1.62,
      height: tall,
    );
    canvas.drawRRect(RRect.fromRectAndRadius(pill, Radius.circular(tall)), Paint()..color = glass.main);
    final icon = Offset(pill.right - tall * .7, pill.center.dy);
    if (role == 'captain') {
      wheel(canvas, icon, tall * .29, glass.onMain);
    } else {
      paintIcon(canvas, Icons.shield_rounded, icon, tall * .62, glass.onMain);
    }
    words.paint(canvas, Offset(pill.left + tall * .44, pill.center.dy - words.height / 2));
    words.dispose();
  }

  /// A steering wheel, which the icon font does not have.
  static void wheel(Canvas canvas, Offset center, double radius, Color color) {
    final line = Paint()
      ..color = color
      ..style = PaintingStyle.stroke
      ..strokeWidth = radius * .24;
    canvas.drawCircle(center, radius * .88, line);
    for (final turn in const [90.0, 195.0, 345.0]) {
      canvas.drawLine(center, center + Offset.fromDirection(turn * pi / 180, radius * .85), line);
    }
    canvas.drawCircle(center, radius * .3, Paint()..color = color);
  }
}
