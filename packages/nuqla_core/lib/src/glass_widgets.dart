import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';

import 'glass.dart';
import 'glass_paint.dart';

/// The coloured page behind a screen, edge to edge.
class GlassBackdrop extends StatelessWidget {
  const GlassBackdrop({super.key, required this.child});
  final Widget child;

  @override
  Widget build(BuildContext context) => Stack(
    fit: StackFit.expand,
    children: [
      // Still while the page over it changes.
      RepaintBoundary(child: CustomPaint(painter: _Backdrop(Glass.of(context)))),
      child,
    ],
  );
}

class _Backdrop extends CustomPainter {
  const _Backdrop(this.glass);
  final Glass glass;
  @override
  void paint(Canvas canvas, Size size) => glass.paintBackdrop(canvas, size);
  @override
  bool shouldRepaint(_Backdrop old) => old.glass != glass;
}

/// The kinds of surface that a widget can stand on.
enum GlassKind { card, pane, field, well, tint, main }

/// A surface of the glass look for any box: `DecoratedBox(decoration: GlassBox(glass))`.
class GlassBox extends Decoration {
  const GlassBox(this.glass, {this.kind = GlassKind.card, this.radius = 22, this.raised = true});
  final Glass glass;
  final GlassKind kind;
  final double radius;
  final bool raised;

  @override
  EdgeInsetsGeometry get padding => EdgeInsets.zero;

  @override
  Path getClipPath(Rect rect, TextDirection textDirection) =>
      Path()..addRRect(RRect.fromRectAndRadius(rect, Radius.circular(radius)));

  @override
  bool hitTest(Size size, Offset position, {TextDirection? textDirection}) =>
      RRect.fromRectAndRadius(Offset.zero & size, Radius.circular(radius)).contains(position);

  @override
  BoxPainter createBoxPainter([VoidCallback? onChanged]) => _GlassBoxPainter(this);

  @override
  bool operator ==(Object other) =>
      other is GlassBox &&
      other.glass == glass &&
      other.kind == kind &&
      other.radius == radius &&
      other.raised == raised;

  @override
  int get hashCode => Object.hash(glass, kind, radius, raised);
}

class _GlassBoxPainter extends BoxPainter {
  _GlassBoxPainter(this.box);
  final GlassBox box;

  @override
  void paint(Canvas canvas, Offset offset, ImageConfiguration configuration) {
    final shape = RRect.fromRectAndRadius(offset & configuration.size!, Radius.circular(box.radius));
    final glass = box.glass;
    switch (box.kind) {
      case GlassKind.card:
        glass.paintCard(canvas, shape, raised: box.raised);
      case GlassKind.pane:
        glass.paintPane(canvas, shape, raised: box.raised);
      case GlassKind.field:
        glass.paintField(canvas, shape);
      case GlassKind.well:
        glass.paintWell(canvas, shape);
      case GlassKind.tint:
        glass.paintWell(canvas, shape, color: glass.tint);
      case GlassKind.main:
        glass.paintMain(canvas, shape);
    }
  }
}

/// Holds something that already has the colours it should have, such as a live map, so that the look of the
/// screen around it leaves it alone.
class AsDrawn extends SingleChildRenderObjectWidget {
  const AsDrawn({super.key, required super.child});
  @override
  RenderObject createRenderObject(BuildContext context) => RenderAsDrawn();
}

class RenderAsDrawn extends RenderProxyBox {
  // A map moves all the time; the glass around it stands still.
  @override
  bool get isRepaintBoundary => true;
}

/// A measured bar of a chart. The sample bars drawn beside it are left out.
class MeasuredBar extends SingleChildRenderObjectWidget {
  const MeasuredBar({super.key, required super.child});
  @override
  RenderObject createRenderObject(BuildContext context) => RenderMeasuredBar();
}

class RenderMeasuredBar extends RenderProxyBox {}

/// Stands over a part of a drawn screen in place of what the design has there, which is then not drawn: glass
/// is clear, and would show it.
class Covers extends SingleChildRenderObjectWidget {
  const Covers({super.key, required super.child});
  @override
  RenderObject createRenderObject(BuildContext context) => RenderCovers();
}

class RenderCovers extends RenderProxyBox {}
