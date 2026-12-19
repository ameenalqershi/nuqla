import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';

import 'row_icons.dart';

/// Finishes an exported Figma screen while it is painted: depth under flat surfaces, an icon where
/// the export left a dot, and no painted copy of the phone's own status bar.
///
/// Only painting changes. The exported widgets, their sizes, places, colours and texts stay as they are.
class ScreenFinish extends SingleChildRenderObjectWidget {
  ScreenFinish({super.key, required String role, required int screen, required super.child})
    : icons = rowIcons['$role $screen'] ?? const [];

  /// One icon for each dot, in the order the rows are drawn.
  final List<IconData> icons;

  @override
  RenderObject createRenderObject(BuildContext context) => _RenderFinish(icons);

  @override
  void updateRenderObject(BuildContext context, covariant RenderObject renderObject) =>
      (renderObject as _RenderFinish).icons = icons;
}

class _RenderFinish extends RenderProxyBox {
  _RenderFinish(this._icons);

  List<IconData> _icons;
  set icons(List<IconData> value) {
    if (identical(value, _icons)) return;
    _icons = value;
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
    final finishing = _FinishingContext(layer, offset & size, _Progress(_icons, offset));
    super.paint(finishing, offset);
    finishing.finish();
  }

  @override
  void dispose() {
    _layer.layer = null;
    super.dispose();
  }
}

class _Progress {
  _Progress(this.icons, this.origin);
  final List<IconData> icons;
  final Offset origin;
  int dots = 0;
}

class _FinishingContext extends PaintingContext {
  _FinishingContext(super.containerLayer, super.estimatedBounds, this.progress);

  final _Progress progress;

  void finish() => stopRecordingIfNeeded();

  @override
  PaintingContext createChildContext(ContainerLayer childLayer, Rect bounds) =>
      _FinishingContext(childLayer, bounds, progress);

  @override
  void paintChild(RenderObject child, Offset offset) {
    switch (child) {
      case RenderDecoratedBox(decoration: final BoxDecoration box, :final size):
        final shadow = shadowFor(box, size);
        if (shadow != null) {
          final radius = box.borderRadius!.resolve(TextDirection.rtl);
          canvas.drawRRect(radius.toRRect((offset & size).shift(shadow.offset)), shadow.toPaint());
        }
      case RenderParagraph():
        final text = child.text.toPlainText();
        if (_statusBar.contains(text) && offset.dy - progress.origin.dy < _statusBarHeight) return;
        if (text == '•' && progress.dots < progress.icons.length) {
          return _paintIcon(progress.icons[progress.dots++], child, offset);
        }
    }
    super.paintChild(child, offset);
  }

  void _paintIcon(IconData icon, RenderParagraph dot, Offset offset) {
    final glyph = TextPainter(
      textDirection: TextDirection.ltr,
      text: TextSpan(
        text: String.fromCharCode(icon.codePoint),
        style: TextStyle(
          fontFamily: icon.fontFamily,
          package: icon.fontPackage,
          fontSize: 17,
          height: 1,
          color: dot.text.style?.color ?? const Color(0xFF006F79),
        ),
      ),
    )..layout();
    glyph.paint(canvas, (offset & dot.size).center - glyph.size.center(Offset.zero));
    glyph.dispose();
  }
}

/// The designer's sample of a phone's status bar; a phone shows its own, with the true time.
const _statusBar = {'10:27', '▮▮  ◉  85%'};
const _statusBarHeight = 40.0;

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
